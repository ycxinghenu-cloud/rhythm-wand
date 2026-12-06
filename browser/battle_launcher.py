"""Local desktop lifecycle only. Does not handle phone motion or public commands."""
import asyncio
import os
from pathlib import Path
import socket
import subprocess
from uuid import uuid4
from aiohttp import ClientError, ClientSession, ClientTimeout, WSMsgType, web

ROOT=Path(__file__).resolve().parent.parent
SCENES=('GreatHall','ForbiddenForest','Chamber','BattleBridge')
SONG="Hedwig's Theme"
SONGS=(SONG,"Harry's Wondrous World","Christmas at Hogwarts")


class DesktopReturn:
    """One native game can return to the browser tab that launched it."""
    def __init__(self):
        self.key = uuid4().hex
        self.page = None
        self.message = None
        self.received = asyncio.Event()
        self.finished = False

    async def listen(self, socket):
        if self.finished:
            await socket.close(code=4001, message=b'No active return for this page')
            return
        if self.page is not None and not self.page.closed:
            await socket.close(code=4002, message=b'Original tab still connected')
            return
        self.page = socket
        try:
            if self.message is not None:
                await socket.send_json(self.message)
            async for reply in socket:
                if reply.type == WSMsgType.TEXT and reply.data == 'received' and self.message is not None:
                    self.received.set()
                    break
        finally:
            if self.page is socket:
                self.page = None

    async def deliver(self, message):
        if self.message is not None and self.message != message:
            raise web.HTTPConflict(text='游戏已请求返回其他页面。')
        if self.message is None:
            self.message = message
            if self.page is not None and not self.page.closed:
                try:
                    await self.page.send_json(message)
                except (ConnectionError, ClientError):
                    pass  # The original tab can reconnect while Unity is waiting.
        if not self.finished:
            try:
                await asyncio.wait_for(self.received.wait(), timeout=4)
            except asyncio.TimeoutError:
                pass
            self.finished = True
        return self.received.is_set()

async def stop_local_relay(port):
    runtime = Path(os.environ.get('WAND_RUNTIME_DIR') or ROOT / 'browser' / 'runtime')
    try:
        key = (runtime / 'relay-stop.key').read_text(encoding='ascii')
        async with ClientSession(timeout=ClientTimeout(total=5)) as client:
            async with client.post(f'http://127.0.0.1:{port}/runtime/stop',
                                   headers={'X-Wand-Stop-Key': key}, allow_redirects=False) as response:
                if response.status != 200:
                    raise web.HTTPServiceUnavailable(text='本机连接服务未确认退出，请重试。')
    except (OSError, ClientError, asyncio.TimeoutError) as error:
        raise web.HTTPServiceUnavailable(text='无法关闭本机连接服务，请重试。') from error


def register_battle_routes(app,local_only):
    child=None
    selected={}
    desktop_return=None
    lock=asyncio.Lock()
    instance_id = uuid4().hex
    quit_accepted = False
    def current():
        return {'running':child is not None and child.poll() is None, **selected}
    def check(request):
        local_only(request)
        if request.headers.get('Origin') not in (None,'http://'+request.host):
            raise web.HTTPForbidden(text='请在本机配对页面操作。')
    async def status(request):
        local_only(request)
        return web.json_response(dict(current(), instanceId=instance_id, desktopReturn=True,
                                      returning=bool(desktop_return and desktop_return.message)),
                                 headers={'Cache-Control':'no-store'})
    def check_desktop(request):
        check(request)
        if 'CF-Ray' in request.headers or 'X-Forwarded-For' in request.headers:
            raise web.HTTPForbidden()
    async def desktop_page(request):
        check_desktop(request)
        if request.headers.get('Origin') != 'http://' + request.host:
            raise web.HTTPForbidden()
        route = desktop_return
        socket = web.WebSocketResponse(heartbeat=25, max_msg_size=128)
        await socket.prepare(request)
        if route is None or request.match_info['key'] != route.key:
            await socket.close(code=4001, message=b'Game no longer active')
        else:
            await route.listen(socket)
        return socket
    async def return_to_page(request):
        check_desktop(request)
        route = desktop_return
        if route is None or request.headers.get('X-Wand-Return-Key') != route.key:
            raise web.HTTPGone()
        view = request.match_info['view']
        if view not in ('menu','select','results'):
            raise web.HTTPNotFound()
        message = {'view':view, 'mode':selected['mode']}
        if view == 'results':
            try:
                result = await request.json()
            except (ValueError, TypeError):
                raise web.HTTPBadRequest()
            if not isinstance(result, dict) or not isinstance(result.get('players'), list) or not 1 <= len(result['players']) <= 2:
                raise web.HTTPBadRequest()
            message['result'] = result
        if not await route.deliver(message):
            raise web.HTTPGone(text='原游戏页已关闭或未响应。')
        return web.Response(status=204)
    async def close_desktop_page(_app):
        if desktop_return and desktop_return.page is not None:
            await desktop_return.page.close(code=4001, message=b'Desktop service stopped')
    async def start(request):
        nonlocal child,selected,desktop_return
        check(request)
        try: data=await request.json()
        except (ValueError,TypeError):raise web.HTTPBadRequest(text='无效请求。')
        if not isinstance(data,dict):raise web.HTTPBadRequest(text='无效请求。')
        mode=data.get('mode','dual');scene=data.get('scene','GreatHall');song=data.get('song')
        if mode not in ('single','dual') or scene not in SCENES or song not in SONGS:
            raise web.HTTPBadRequest(text='这首曲目目前只有试听资源，尚未接入可玩谱面。')
        async with lock:
            if quit_accepted:
                raise web.HTTPConflict(text='本机游戏服务正在退出。')
            if desktop_return and desktop_return.message and current()['running']:
                try:
                    await asyncio.to_thread(child.wait, timeout=4)
                except subprocess.TimeoutExpired:
                    raise web.HTTPConflict(text='上一局窗口正在退出，请稍后重试打开游戏。')
            if current()['running']:
                same_scene = 'scene' not in data or scene == selected['scene']
                if mode != selected['mode'] or song != selected['song'] or not same_scene:
                    raise web.HTTPConflict(text='游戏仍在运行，请先关闭旧游戏窗口，再切换模式、曲目或地图。')
                return web.json_response(current())
            exe=ROOT/'Build/BrowserControl/RhythmWand.exe'
            if not exe.is_file():raise web.HTTPConflict(text='尚未生成游戏，请关闭 Unity 后运行“启动整合试玩.cmd”。')
            try:
                with socket.socket(socket.AF_INET,socket.SOCK_DGRAM) as probe:
                    if os.name=='nt':probe.setsockopt(socket.SOL_SOCKET,socket.SO_EXCLUSIVEADDRUSE,1)
                    probe.bind(('127.0.0.1',int(os.getenv('WAND_POSE_PORT','5005'))))
            except OSError:raise web.HTTPConflict(text='另一个游戏占用了动作端口 5005。请先关闭旧游戏窗口，再打开本版。')
            runtime=Path(os.environ.get('WAND_RUNTIME_DIR') or ROOT/'browser/runtime');runtime.mkdir(parents=True,exist_ok=True)
            startup=None
            if os.name=='nt':
                # The helper is hidden, but the user-facing Unity window must be visible.
                startup=subprocess.STARTUPINFO()
                startup.dwFlags|=subprocess.STARTF_USESHOWWINDOW
                startup.wShowWindow=1
            route = DesktopReturn() if request.headers.get('X-Wand-Return-Page') == '1' else None
            environment = dict(os.environ, WAND_DESKTOP_RETURN_KEY=route.key if route else '',
                               WAND_HTTP_PORT=str(request.transport.get_extra_info('sockname')[1]))
            child=subprocess.Popen([str(exe),'--rw-mode',mode,'--rw-song',song,'--rw-scene',scene,
                '-screen-fullscreen','0','-screen-width','1600','-screen-height','900','-logFile',str(runtime/'game.log')],
                cwd=ROOT,env=environment,startupinfo=startup,stdin=subprocess.DEVNULL,stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)
            old_route, desktop_return = desktop_return, route
            selected={'mode':mode,'song':song,'scene':scene}
            if old_route and old_route.page is not None:
                await old_route.page.close(code=4001, message=b'Game replaced')
            reply = current()
            if route:
                reply['returnKey'] = route.key  # Only the initiating POST receives this key.
            return web.json_response(reply, headers={'Cache-Control':'no-store'})
    # AI辅助：校验来源与实例标识，用锁处理重复退出；游戏进程结束后再通知本机中继停止。
    async def quit_game(request):
        nonlocal quit_accepted
        check(request)
        if (request.headers.get('Origin') != 'http://' + request.host or
                'CF-Ray' in request.headers or 'X-Forwarded-For' in request.headers):
            raise web.HTTPForbidden(text='请在本机游戏页面操作。')
        requested_instance = request.headers.get('X-Wand-Instance')
        if requested_instance and requested_instance != instance_id:
            # This tab belongs to a previous launch on the same local port.
            return web.json_response({'stopping': False, 'alreadyStopped': True})
        async with lock:
            if quit_accepted:
                return web.json_response({'stopping': True})
            if current()['running']:
                child.terminate()
                try:
                    await asyncio.to_thread(child.wait, timeout=5)
                except subprocess.TimeoutExpired:
                    raise web.HTTPServiceUnavailable(text='游戏窗口未能退出，请手动关闭后重试。')
            # Ask the relay listening on this socket to clean up its own room and connections.
            port = request.transport.get_extra_info('sockname')[1]
            await stop_local_relay(port)
            quit_accepted = True
            return web.json_response({'stopping': True})
    app.router.add_get('/battle/status',status)
    app.router.add_post('/battle/start',start)
    app.router.add_get('/battle/desktop/{key}',desktop_page)
    app.router.add_post('/battle/return/{view}',return_to_page)
    app.on_shutdown.append(close_desktop_page)
    app.router.add_post('/battle/quit',quit_game)
