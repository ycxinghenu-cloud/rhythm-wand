"""Loopback desktop API. Never reachable through a phone/public tunnel origin."""
import asyncio
from pathlib import Path
import secrets
import shutil
import subprocess
import tempfile
import uuid
from aiohttp import web
from update_core import check_update, prepare_update, read_json, status, UpdateError


class UpdateManager:
    def __init__(self, root):
        self.root = Path(root).resolve()
        self.token = secrets.token_urlsafe(32)
        self.task = None
        self.plan = None
        self.feed = ''
        self.state = {'state': 'idle', 'message': '点击检查更新。', 'version': '源码开发版'}
        if (self.root / 'release.json').exists():
            try:
                self.state['version'] = read_json(self.root / 'release.json')['version']
                previous = self.root / 'browser/runtime/update-status.json'
                if previous.exists():
                    self.state.update(read_json(previous))
                    self.state['version'] = read_json(self.root / 'release.json')['version']
            except (OSError, ValueError, KeyError):
                self.state.update(state='error', message='本地版本信息不完整，请重新解压试玩包。')
        else:
            self.state.update(state='source', message='当前是源码开发版；免安装试玩包提供版本更新。')

    def busy(self):
        return bool(self.task and not self.task.done()) or self.state['state'] == 'installing'

    def public_state(self):
        return {**self.state, 'token': self.token, 'busy': self.busy()}

    async def check(self):
        self.plan = None
        self.state.update(state='checking', message='正在检查更新…', availableVersion=None, bytes=0, downloaded=0)
        try:
            if not (self.root / 'release.json').exists():
                raise UpdateError('当前是源码开发版；请使用完整试玩包检查更新。')
            config = read_json(self.root / 'update-config.json')
            self.feed = config.get('manifestUrl', '').strip()
            if not self.feed:
                self.state.update(state='unconfigured', message='当前为本地试玩版，尚未配置在线更新地址。请等待项目组发布更新入口。')
                return
            self.plan = await asyncio.to_thread(check_update, self.root, self.feed)
            if not self.plan['release']:
                self.state.update(state='current', message='当前已是此更新源的最新版本。')
            else:
                release = self.plan['release']
                self.state.update(state='available', message='发现新版本，可以下载更新。', availableVersion=release['version'],
                                  notes=str(release.get('notes', ''))[:3000], bytes=self.plan['bytes'],
                                  changedFiles=len(self.plan['changed']), removedFiles=len(self.plan['removed']))
        except Exception as exc:
            self.state.update(state='error', message='检查失败：' + str(exc)[:300])

    async def install(self):
        self.state.update(state='downloading', message='正在下载有变化的文件，游戏暂时无需退出。', downloaded=0)
        try:
            stage = self.root / 'browser/runtime/updates' / uuid.uuid4().hex
            def progress(done, total):
                self.state.update(downloaded=done, bytes=total)
            job = await asyncio.to_thread(prepare_update, self.root, stage, self.plan, self.feed, progress)
            # The installer runs outside the installation so it can replace Python itself.
            helper = Path(tempfile.mkdtemp(prefix='RhythmWand-Updater-'))
            await asyncio.to_thread(shutil.copytree, self.root / 'runtime/python', helper / 'python')
            for name in ('update_worker.py', 'update_core.py', 'stop_for_update.ps1'):
                shutil.copy2(self.root / 'browser' / name, helper / name)
            status(self.root, 'installing', '更新执行器正在启动。')
            with (self.root / 'browser/runtime/update-worker.log').open('w', encoding='utf-8') as log:
                process = subprocess.Popen([str(helper / 'python/python.exe'), str(helper / 'update_worker.py'), '--job', str(job)],
                                           cwd=helper, stdout=log, stderr=subprocess.STDOUT,
                                           creationflags=getattr(subprocess, 'CREATE_NO_WINDOW', 0))
            self.state.update(state='installing', message='下载校验完成，正在退出游戏并更新。完成后将自动重启，请稍候。')
            # Normally the worker stops this relay. If it exits before that point,
            # return an error instead of leaving the dialog stuck in "installing".
            await asyncio.to_thread(process.wait)
            result = read_json(self.root / 'browser/runtime/update-status.json')
            if result.get('state') in ('error', 'rolled_back', 'restart_needed', 'complete'):
                self.state.update(result)
            else:
                self.state.update(state='error', message='更新执行器未能完成，请查看 browser/runtime/update-worker.log。原版本尚未替换。')
        except Exception as exc:
            self.state.update(state='error', message='更新未安装：' + str(exc)[:300])


def register_update_routes(app, local_only, root=None):
    manager = UpdateManager(root or Path(__file__).resolve().parent.parent)

    def authorize(request, mutation=False):
        local_only(request)
        if mutation:
            if request.headers.get('Origin') != f'{request.scheme}://{request.host}' or request.headers.get('X-Wand-Update-Token') != manager.token:
                raise web.HTTPForbidden(text='Open the desktop update dialog on this computer.')

    async def state(request):
        authorize(request)
        return web.json_response(manager.public_state(), headers={'Cache-Control': 'no-store'})

    async def check(request):
        authorize(request, True)
        if manager.busy():
            raise web.HTTPConflict(text='Update already in progress.')
        manager.task = asyncio.create_task(manager.check())
        return web.json_response({'accepted': True}, status=202)

    async def install(request):
        authorize(request, True)
        if manager.busy() or manager.state['state'] != 'available' or not manager.plan:
            raise web.HTTPConflict(text='Check for updates first.')
        manager.task = asyncio.create_task(manager.install())
        return web.json_response({'accepted': True}, status=202)

    async def cleanup(app):
        if manager.task and not manager.task.done():
            manager.task.cancel()
            await asyncio.gather(manager.task, return_exceptions=True)

    app.on_cleanup.append(cleanup)
    app.router.add_get('/updates/state', state)
    app.router.add_post('/updates/check', check)
    app.router.add_post('/updates/install', install)
