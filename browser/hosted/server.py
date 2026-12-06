"""Public HTTPS phone assets and room-scoped WebRTC signaling for Rhythm Wand."""

import argparse
import asyncio
import hmac
import json
import math
import os
import re
import secrets
import time
from collections import deque
from dataclasses import dataclass, field
from pathlib import Path

from aiohttp import WSMsgType, web


WEB = Path(__file__).resolve().parents[1] / "web"
PUBLIC_ORIGIN = "https://play.rhythmwand.dev"
PHONE_ASSETS = {
    "/": ("phone.html", "text/html"),
    "/phone": ("phone.html", "text/html"),
    "/orientation.mjs": ("orientation.mjs", "text/javascript"),
    **{f"/phone-assets/{name}": (f"phone-assets/{name}", "image/webp")
       for name in ("logo.webp", "mode-buttons.webp", "mode-buttons-hover.webp")},
}
CLIENT_ID = re.compile(r"[A-Za-z0-9_-]{1,80}")
MAX_FRAME = 96 * 1024


@dataclass
class Phone:
    player: str
    client: str
    socket: web.WebSocketResponse
    peer: str = field(default_factory=lambda: secrets.token_urlsafe(16))


@dataclass
class Room:
    host: web.WebSocketResponse
    tokens: dict = field(default_factory=lambda: {p: secrets.token_urlsafe(32) for p in ("P1", "P2")})
    phones: dict = field(default_factory=dict)


class RateLimit:
    def __init__(self, count, seconds):
        self.count = count
        self.seconds = seconds
        self.timestamps = deque()

    def allow(self):
        now = time.monotonic()
        while self.timestamps and self.timestamps[0] <= now - self.seconds:
            self.timestamps.popleft()
        if len(self.timestamps) >= self.count:
            return False
        self.timestamps.append(now)
        return True


def parse_message(message):
    if message.type != WSMsgType.TEXT:
        return {}
    try:
        data = json.loads(message.data)
    except (ValueError, RecursionError):
        return {}
    return data if isinstance(data, dict) else {}


def signaling(data, from_phone):
    """Extract only the signaling fields understood by the existing LAN relay."""
    if not isinstance(data, dict):
        return None
    kind = data.get("type")
    if kind == ("offer" if from_phone else "answer"):
        sdp = data.get("sdp")
        if isinstance(sdp, str) and len(sdp) <= 60_000 and sdp.startswith("v=0"):
            result = {"type": kind, "sdp": sdp}
            if not from_phone and isinstance(data.get("lanAddress"), str):
                result["lanAddress"] = data["lanAddress"][:64]
            return result
    elif kind == ("ping" if from_phone else "pong"):
        sent = data.get("sent")
        if type(sent) in (int, float) and 0 <= sent < 2**53 and math.isfinite(sent):
            return {"type": kind, "sent": sent}
    elif from_phone and kind == "ice-candidate" and "candidate" in data:
        item = data["candidate"]
        if item is None:
            return {"type": kind, "candidate": None}
        if isinstance(item, dict) and isinstance(item.get("candidate"), str) and len(item["candidate"]) <= 2048:
            result = {"candidate": item["candidate"]}
            for key in ("sdpMid", "usernameFragment"):
                if isinstance(item.get(key), str):
                    result[key] = item[key][:256]
            if type(item.get("sdpMLineIndex")) is int and 0 <= item["sdpMLineIndex"] <= 65535:
                result["sdpMLineIndex"] = item["sdpMLineIndex"]
            return {"type": kind, "candidate": result}
    elif from_phone and kind == "rtc-diagnostic":
        result = {"type": kind}
        for key in ("connection", "ice", "gathering", "channel"):
            if isinstance(data.get(key), str):
                result[key] = data[key][:32]
        if type(data.get("candidateCount")) is int:
            result["candidateCount"] = max(0, min(data["candidateCount"], 1024))
        return result
    elif not from_phone and kind in ("lan-changed", "rtc-unavailable"):
        return {"type": kind}
    return None


# AI辅助：协助接入固定HTTPS入口，由房间服务区分各电脑及其P1、P2席位并转发协商消息。
class PairingService:
    def __init__(self, origin):
        self.origin = origin
        self.rooms = {}
        self.pending = 0
        self.pending_sockets = set()
        self.creations = RateLimit(256, 60)

    async def host(self, request):
        if "Origin" in request.headers:
            raise web.HTTPForbidden()
        if len(self.rooms) >= 128 or not self.creations.allow():
            raise web.HTTPServiceUnavailable(headers={"Retry-After": "30"})
        ws = web.WebSocketResponse(max_msg_size=MAX_FRAME, heartbeat=20, timeout=2, compress=False)
        room = Room(ws)
        room_id = secrets.token_urlsafe(12)
        self.rooms[room_id] = room
        try:
            await ws.prepare(request)
            await ws.send_json({"type": "room", "room": room_id, "tokens": room.tokens})
            rate = RateLimit(360, 10)
            async for message in ws:
                data = parse_message(message)
                if not rate.allow() or data.get("type") not in ("close", "signal"):
                    await ws.close(code=1008)
                    break
                phone = next((p for p in room.phones.values() if p.peer == data.get("peer")), None)
                if phone is None or phone.socket.closed:
                    continue  # A delayed answer may refer to a previous occupant.
                if data["type"] == "close":
                    await phone.socket.close(code=1013)
                else:
                    signal = signaling(data.get("data"), from_phone=False)
                    if signal is None:
                        await ws.close(code=1008)
                        break
                    try:
                        await phone.socket.send_json(signal)
                    except ConnectionError:
                        continue
        finally:
            self.rooms.pop(room_id, None)
            await asyncio.gather(*(p.socket.close(code=1013) for p in list(room.phones.values())),
                                 return_exceptions=True)
        return ws

    async def phone(self, request):
        if request.headers.get("Origin") != self.origin:
            raise web.HTTPForbidden()
        player = request.query.get("player", "")
        client = request.query.get("client", "")
        if player not in ("P1", "P2") or not CLIENT_ID.fullmatch(client) or "token" in request.query:
            raise web.HTTPBadRequest()
        if self.pending >= 128:
            raise web.HTTPServiceUnavailable(headers={"Retry-After": "5"})
        ws = web.WebSocketResponse(max_msg_size=MAX_FRAME, heartbeat=20, timeout=2, compress=False)
        self.pending += 1
        try:
            await ws.prepare(request)
            self.pending_sockets.add(ws)
            try:
                join = parse_message(await asyncio.wait_for(ws.receive(), timeout=5))
            except asyncio.TimeoutError:
                join = {}
        finally:
            self.pending_sockets.discard(ws)
            self.pending -= 1
        room = self.rooms.get(request.query.get("room", ""))
        if not room or room.host.closed:
            await ws.close(code=4404)
            return ws
        token = join.get("token")
        if (join.get("type") != "join" or not isinstance(token, str) or
                not token.isascii() or not hmac.compare_digest(token, room.tokens[player])):
            await ws.close(code=4401)
            return ws
        old = room.phones.get(player)
        if old and not old.socket.closed and old.client != client:
            await ws.close(code=4409)
            return ws
        phone = Phone(player, client, ws)
        room.phones[player] = phone
        try:
            if old:
                await room.host.send_json({"type": "leave", "peer": old.peer})
                await old.socket.close(code=1000)
            if room.phones.get(player) is not phone:
                return ws
            await room.host.send_json({"type": "join", "peer": phone.peer, "player": player, "client": client})
            await ws.send_json({"type": "joined"})
            rate = RateLimit(180, 10)
            async for message in ws:
                if room.phones.get(player) is not phone:
                    break
                signal = signaling(parse_message(message), from_phone=True)
                if not signal or not rate.allow():
                    await ws.close(code=1008)
                    break
                await room.host.send_json({"type": "signal", "peer": phone.peer, "data": signal})
        except ConnectionError:
            await ws.close(code=1013)
        finally:
            if room.phones.get(player) is phone:
                room.phones.pop(player)
                if not room.host.closed:
                    try:
                        await room.host.send_json({"type": "leave", "peer": phone.peer})
                    except ConnectionError:
                        pass
        return ws

    async def shutdown(self, app):
        sockets = list(self.pending_sockets)
        for room in list(self.rooms.values()):
            sockets.append(room.host)
            sockets.extend(phone.socket for phone in room.phones.values())
        await asyncio.gather(*(ws.close(code=1001) for ws in sockets), return_exceptions=True)


async def health(request):
    return web.json_response({"service": "rhythm-wand-pairing", "protocol": 1}, headers={"Cache-Control": "no-store"})


async def static_phone(request):
    filename, mime = PHONE_ASSETS[request.path]
    response = web.FileResponse(WEB / filename, headers={
        "Cache-Control": "no-cache", "Referrer-Policy": "no-referrer", "X-Content-Type-Options": "nosniff",
    })
    response.content_type = mime
    return response


def create_app(public_origin=PUBLIC_ORIGIN):
    service = PairingService(public_origin.rstrip("/"))
    app = web.Application(client_max_size=MAX_FRAME)
    app.router.add_get("/healthz", health)
    app.router.add_get("/host", service.host)
    app.router.add_get("/ws", service.phone)
    for path in PHONE_ASSETS:
        app.router.add_get(path, static_phone)
    app.on_shutdown.append(service.shutdown)
    return app


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--bind", default="127.0.0.1")
    parser.add_argument("--port", type=int, default=int(os.getenv("PORT", "8788")))
    parser.add_argument("--public-origin", default=PUBLIC_ORIGIN)
    args = parser.parse_args()
    web.run_app(create_app(args.public_origin), host=args.bind, port=args.port, access_log=None)
