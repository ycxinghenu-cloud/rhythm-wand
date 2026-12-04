import unittest

from aiohttp import WSMsgType, WSServerHandshakeError
from aiohttp.test_utils import AioHTTPTestCase

from server import PUBLIC_ORIGIN, create_app


class HostedPairingTests(AioHTTPTestCase):
    async def get_application(self):
        return create_app()

    async def host(self):
        host = await self.client.ws_connect("/host")
        room = await host.receive_json(timeout=3)
        self.assertEqual(room["type"], "room")
        return host, room

    async def phone(self, room, player="P1", client="device-a", token=None):
        phone = await self.client.ws_connect(
            "/ws", params={"room": room["room"], "player": player, "client": client},
            origin=PUBLIC_ORIGIN)
        await phone.send_json({"type": "join", "token": token if token is not None else room["tokens"][player]})
        return phone

    async def attach(self, host, room, player="P1", client="device-a"):
        phone = await self.phone(room, player, client)
        self.assertEqual(await phone.receive_json(timeout=3), {"type": "joined"})
        join = await host.receive_json(timeout=3)
        self.assertEqual((join["type"], join["player"], join["client"]), ("join", player, client))
        return phone, join["peer"]

    async def assert_closed(self, socket, code):
        response = await socket.receive(timeout=3)
        self.assertEqual((response.type, response.data), (WSMsgType.CLOSE, code))

    async def test_health_assets_and_private_routes(self):
        response = await self.client.get("/healthz")
        self.assertEqual(await response.json(), {"service": "rhythm-wand-pairing", "protocol": 1})
        for path, mime in (("/", "text/html"), ("/phone", "text/html"), ("/orientation.mjs", "text/javascript"),
                           ("/phone-assets/logo.webp", "image/webp"), ("/phone-assets/mode-buttons.webp", "image/webp"),
                           ("/phone-assets/mode-buttons-hover.webp", "image/webp")):
            response = await self.client.get(path)
            self.assertEqual(response.status, 200)
            self.assertEqual(response.content_type, mime)
            self.assertGreater(len(await response.read()), 100)
        for path in ("/info", "/qr.png", "/battle/start", "/phone-assets/relay.py"):
            response = await self.client.get(path)
            self.assertEqual(response.status, 404)

    async def test_both_seats_and_cross_room_isolation(self):
        host, room = await self.host()
        other_host, other_room = await self.host()
        first, first_id = await self.attach(host, room)
        second, second_id = await self.attach(host, room, "P2", "device-b")
        other, other_id = await self.attach(other_host, other_room)
        for seat, token in (("P2", room["tokens"]["P1"]), ("P1", other_room["tokens"]["P1"])):
            invalid = await self.phone(room, seat, token=token)
            await self.assert_closed(invalid, 4401)
        offer = {"type": "offer", "sdp": "v=0\r\ns=rw\r\n"}
        await first.send_json(offer)
        self.assertEqual(await host.receive_json(timeout=3), {"type": "signal", "peer": first_id, "data": offer})
        await second.send_json({"type": "ice-candidate", "candidate": None})
        self.assertEqual((await host.receive_json(timeout=3))["peer"], second_id)
        await host.send_json({"type": "close", "peer": other_id})
        await other.send_json({"type": "ping", "sent": 12})
        self.assertEqual((await other_host.receive_json(timeout=3))["peer"], other_id)
        answer = {"type": "answer", "sdp": "v=0\r\ns=rw\r\n", "lanAddress": "192.168.1.1"}
        await host.send_json({"type": "signal", "peer": first_id, "data": answer})
        self.assertEqual(await first.receive_json(timeout=3), answer)

    async def test_replacing_own_socket_and_releasing_room(self):
        host, room = await self.host()
        first, first_id = await self.attach(host, room)
        occupied = await self.phone(room, client="device-b")
        await self.assert_closed(occupied, 4409)
        new = await self.phone(room)
        await self.assert_closed(first, 1000)
        self.assertEqual(await host.receive_json(timeout=3), {"type": "leave", "peer": first_id})
        self.assertEqual(await new.receive_json(timeout=3), {"type": "joined"})
        second_id = (await host.receive_json(timeout=3))["peer"]
        self.assertNotEqual(first_id, second_id)
        await host.send_json({"type": "close", "peer": first_id})
        await new.send_json({"type": "ping", "sent": 2})
        self.assertEqual((await host.receive_json(timeout=3))["peer"], second_id)
        await host.close()
        await self.assert_closed(new, 1013)
        expired = await self.phone(room)
        await self.assert_closed(expired, 4404)

    async def test_reject_cross_origin_url_tokens_and_pose_messages(self):
        host, room = await self.host()
        for path, origin, status in (("/host", PUBLIC_ORIGIN, 403), ("/ws", "https://other.example", 403),
                                     ("/ws?client=a&player=P1&token=leak", PUBLIC_ORIGIN, 400)):
            with self.assertRaises(WSServerHandshakeError) as caught:
                await self.client.ws_connect(path, origin=origin)
            self.assertEqual(caught.exception.status, status)
        phone, peer = await self.attach(host, room)
        await phone.send_json({"type": "browser-motion", "alpha": 1})
        await self.assert_closed(phone, 1008)
        self.assertEqual(await host.receive_json(timeout=3), {"type": "leave", "peer": peer})


if __name__ == "__main__":
    unittest.main()
