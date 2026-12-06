"""Local, per-installation settlement history."""
import hashlib
import json
import os
from pathlib import Path

from aiohttp import web

HISTORY_PATH = Path(os.environ.get('WAND_RUNTIME_DIR') or Path(__file__).resolve().parent / 'runtime') / 'result-history.json'


def register_history_routes(app, local_only):
    def check_origin(request):
        local_only(request)
        if request.headers.get('Origin') != 'http://' + request.host:
            raise web.HTTPForbidden(text='请在本机游戏页面操作。')

    def load():
        if not HISTORY_PATH.exists():
            return []
        with HISTORY_PATH.open(encoding='utf-8') as file:
            records = json.load(file)
        if not isinstance(records, list):
            raise ValueError('战绩文件格式无效')
        return records

    async def get_history(request):
        local_only(request)
        if request.method == 'HEAD':
            return web.Response(headers={'Cache-Control': 'no-store'})
        try:
            return web.json_response(load(), headers={'Cache-Control': 'no-store'})
        except (OSError, ValueError) as error:
            raise web.HTTPInternalServerError(text='读取战绩失败：' + str(error))

    # AI辅助：协助核对重试写入的去重处理，以单局标识识别已保存成绩。
    async def save_history(request):
        check_origin(request)
        try:
            result = await request.json()
        except (ValueError, TypeError):
            raise web.HTTPBadRequest(text='无效战绩。')
        if (not isinstance(result, dict) or not isinstance(result.get('songId') or result.get('title'), str)
                or not isinstance(result.get('players'), list) or not 1 <= len(result['players']) <= 2
                or any(not isinstance(player, dict) or 'score' not in player for player in result['players'])):
            raise web.HTTPBadRequest(text='无效战绩。')
        try:
            records = load()
            identity = result.get('resultId')
            if not isinstance(identity, str) or not identity:
                identity = 'legacy-' + hashlib.sha256(
                    json.dumps(result, sort_keys=True, ensure_ascii=False).encode('utf-8')).hexdigest()
            if not any(record.get('historyId') == identity for record in records):
                records.append({'historyId': identity, 'result': result})
                HISTORY_PATH.parent.mkdir(parents=True, exist_ok=True)
                # AI辅助：先写临时文件并同步到磁盘，完整写入后再替换原战绩文件。
                temp = HISTORY_PATH.with_suffix('.tmp')
                with temp.open('w', encoding='utf-8') as file:
                    json.dump(records, file, ensure_ascii=False)
                    file.flush()
                    os.fsync(file.fileno())
                temp.replace(HISTORY_PATH)
            return web.json_response({'saved': True})
        except (OSError, ValueError, AttributeError) as error:
            raise web.HTTPInternalServerError(text='保存战绩失败：' + str(error))

    app.router.add_get('/history', get_history)
    app.router.add_post('/history', save_history)
