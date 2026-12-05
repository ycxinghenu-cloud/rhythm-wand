"""Local desktop lifecycle only. Does not handle phone motion or public commands."""
import asyncio
import os
from pathlib import Path
import socket
import subprocess
from aiohttp import ClientError, ClientSession, ClientTimeout, web

ROOT=Path(__file__).resolve().parent.parent
SCENES=('GreatHall','ForbiddenForest','Chamber','BattleBridge')
SONG="Hedwig's Theme"
SONGS=(SONG,"Harry's Wondrous World","Christmas at Hogwarts","Hedwig's Theme - Wide Swing Trial")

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
    lock=asyncio.Lock()
    def current():
        return {'running':child is not None and child.poll() is None, **selected}
    def check(request):
        local_only(request)
        if request.headers.get('Origin') not in (None,'http://'+request.host):
            raise web.HTTPForbidden(text='请在本机配对页面操作。')
    async def status(request):
        local_only(request)
        return web.json_response(current(),headers={'Cache-Control':'no-store'})
    async def start(request):
        nonlocal child,selected
        check(request)
        try: data=await request.json()
        except (ValueError,TypeError):raise web.HTTPBadRequest(text='无效请求。')
        if not isinstance(data,dict):raise web.HTTPBadRequest(text='无效请求。')
        mode=data.get('mode','dual');scene=data.get('scene','GreatHall');song=data.get('song')
        if mode not in ('single','dual') or scene not in SCENES or song not in SONGS:
            raise web.HTTPBadRequest(text='这首曲目目前只有试听资源，尚未接入可玩谱面。')
        async with lock:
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
            runtime=ROOT/'browser/runtime';runtime.mkdir(exist_ok=True)
            startup=None
            if os.name=='nt':
                # The helper is hidden, but the user-facing Unity window must be visible.
                startup=subprocess.STARTUPINFO()
                startup.dwFlags|=subprocess.STARTF_USESHOWWINDOW
                startup.wShowWindow=1
            child=subprocess.Popen([str(exe),'--rw-mode',mode,'--rw-song',song,'--rw-scene',scene,
                '-screen-fullscreen','0','-screen-width','1600','-screen-height','900','-logFile',str(runtime/'game.log')],
                cwd=ROOT,startupinfo=startup,stdin=subprocess.DEVNULL,stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)
            selected={'mode':mode,'song':song,'scene':scene}
            return web.json_response(current())
    async def quit_game(request):
        check(request)
        if (request.headers.get('Origin') != 'http://' + request.host or
                'CF-Ray' in request.headers or 'X-Forwarded-For' in request.headers):
            raise web.HTTPForbidden(text='请在本机游戏页面操作。')
        async with lock:
            if current()['running']:
                child.terminate()
                try:
                    await asyncio.to_thread(child.wait, timeout=5)
                except subprocess.TimeoutExpired:
                    raise web.HTTPServiceUnavailable(text='游戏窗口未能退出，请手动关闭后重试。')
            # Ask the relay listening on this socket to clean up its own room and connections.
            port = request.transport.get_extra_info('sockname')[1]
            await stop_local_relay(port)
            return web.json_response({'stopping': True})
    app.router.add_get('/battle/status',status)
    app.router.add_post('/battle/start',start)
    app.router.add_post('/battle/quit',quit_game)
