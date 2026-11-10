"""Versioned file updates. HTTPS feed, pinned signature and transaction rollback.

The installer/rollback path only uses the bundled Python standard library.
Network checking additionally uses the cryptography wheel already needed by WebRTC.
"""
import base64
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import re
import shutil
import ssl
import urllib.parse
import urllib.request

PRODUCT = 'rhythm-wand'
PLATFORM = 'windows-x64'
MAX_MANIFEST = 8 * 1024 * 1024
TOP_FILES = {'启动网页试玩.cmd', '停止网页连接.cmd', '允许局域网连接（管理员）.cmd',
             '检查更新.cmd', '使用说明.txt', 'THIRD-PARTY-NOTICES.txt'}


class UpdateError(Exception):
    pass


def read_json(path):
    return json.loads(Path(path).read_text(encoding='utf-8-sig'))


def write_json(path, value):
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    temporary = path.with_name(path.name + '.tmp')
    temporary.write_text(json.dumps(value, ensure_ascii=False, indent=2), encoding='utf-8')
    os.replace(temporary, path)


def sha256(path):
    digest = hashlib.sha256()
    with Path(path).open('rb') as source:
        for block in iter(lambda: source.read(1024 * 1024), b''):
            digest.update(block)
    return digest.hexdigest()


def version_tuple(version):
    if not isinstance(version, str) or not re.fullmatch(r'\d{1,6}\.\d{1,6}\.\d{1,6}', version):
        raise UpdateError('版本号必须是三段数字，例如 1.0.1。')
    return tuple(map(int, version.split('.')))


def validate_path(name):
    if not isinstance(name, str) or len(name) > 220 or '\\' in name or ':' in name:
        raise UpdateError('更新文件路径无效。')
    p = PurePosixPath(name)
    if not name or p.is_absolute() or p.as_posix() != name or any(x in ('', '.', '..') for x in p.parts):
        raise UpdateError('更新文件不能越过游戏目录。')
    for part in p.parts:
        if part[-1:] in (' ', '.') or re.search(r'[<>"|?*\x00-\x1f]', part):
            raise UpdateError('更新文件名无效。')
        if re.fullmatch(r'(?i)(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(?:\..*)?', part):
            raise UpdateError('更新文件名不能是系统设备名。')
    if name in TOP_FILES:
        return name
    if name.startswith(('Build/BrowserControl/', 'runtime/python/')):
        return name
    if name.startswith('browser/') and len(p.parts) >= 2 and p.parts[1].lower() not in ('runtime', '__pycache__'):
        return name
    raise UpdateError('更新只能修改游戏程序和连接组件，不能修改个人配置。')


def safe_target(root, name, managed=True):
    if managed:
        validate_path(name)
    root = Path(root).resolve()
    path = root / name
    if not path.resolve().is_relative_to(root):
        raise UpdateError('文件路径越过游戏目录。')
    # Reject Windows junctions/reparse points as well as symbolic links.
    current = root
    for part in Path(name).parts:
        current = current / part
        if current.exists() and (current.is_symlink() or getattr(current.lstat(), 'st_file_attributes', 0) & 0x400):
            raise UpdateError('更新目标包含链接或重定向目录。')
    return path


def validate_manifest(manifest):
    if not isinstance(manifest, dict) or manifest.get('schema') != 1 or manifest.get('product') != PRODUCT or manifest.get('platform') != PLATFORM:
        raise UpdateError('这份更新不适用于当前游戏或系统。')
    version_tuple(manifest.get('version'))
    files = manifest.get('files')
    if not isinstance(files, list) or not files or len(files) > 12000:
        raise UpdateError('更新文件清单无效。')
    names = set()
    for item in files:
        if not isinstance(item, dict):
            raise UpdateError('更新文件清单无效。')
        name = validate_path(item.get('path'))
        if name.casefold() in names:
            raise UpdateError('更新文件名重复。')
        names.add(name.casefold())
        if not re.fullmatch('[0-9a-f]{64}', str(item.get('sha256', ''))):
            raise UpdateError('更新校验值无效。')
        if type(item.get('size')) is not int or not 0 <= item['size'] <= 4 * 1024**3:
            raise UpdateError('更新文件大小无效。')
    # File/directory collisions must be rejected before replacing any files.
    for name in names:
        if any(parent.as_posix() in names for parent in PurePosixPath(name).parents if str(parent) != '.'):
            raise UpdateError('更新文件与目录重名。')
    return manifest


def validate_url(url):
    parsed = urllib.parse.urlsplit(url)
    if parsed.username or parsed.password or parsed.fragment:
        raise UpdateError('更新网址格式无效。')
    if parsed.scheme == 'https' and parsed.hostname:
        return url
    if parsed.scheme == 'http' and parsed.hostname in ('127.0.0.1', 'localhost', '::1'):
        return url
    raise UpdateError('在线更新必须使用 HTTPS；本地测试只允许本机 HTTP。')


class SafeRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        validate_url(newurl)
        if req.full_url.startswith('https:') and not newurl.startswith('https:'):
            raise UpdateError('更新下载不能降级为 HTTP。')
        return super().redirect_request(req, fp, code, msg, headers, newurl)


def open_url(url):
    validate_url(url)
    opener = urllib.request.build_opener(SafeRedirect(), urllib.request.HTTPSHandler(context=ssl.create_default_context()))
    return opener.open(urllib.request.Request(url, headers={'User-Agent': 'RhythmWand-Updater/1'}), timeout=25)


def check_update(root, feed_url):
    root = Path(root)
    current = validate_manifest(read_json(root / 'release.json'))
    with open_url(feed_url) as response:
        raw = response.read(MAX_MANIFEST + 1)
    if len(raw) > MAX_MANIFEST:
        raise UpdateError('更新说明过大。')
    try:
        envelope = json.loads(raw)
        payload = base64.b64decode(envelope['payload'], validate=True)
        signature = base64.b64decode(envelope['signature'], validate=True)
        from cryptography.hazmat.primitives.asymmetric.ed25519 import Ed25519PublicKey
        public_key = Ed25519PublicKey.from_public_bytes(base64.b64decode(current['publicKey'], validate=True))
        public_key.verify(signature, payload)
        release = validate_manifest(json.loads(payload))
    except UpdateError:
        raise
    except Exception as exc:
        raise UpdateError('更新签名验证失败，已拒绝安装。') from exc
    if release.get('publicKey') != current.get('publicKey'):
        raise UpdateError('更新发布者与已安装版本不一致。')
    # Ignore equal/older versions. Never downgrade from a stale mirror.
    if version_tuple(release['version']) <= version_tuple(current['version']):
        return {'current': current, 'release': None, 'changed': [], 'removed': [], 'bytes': 0}
    old = {x['path']: x for x in current['files']}
    new = {x['path']: x for x in release['files']}
    old_names = {x['path'].casefold(): x['path'] for x in current['files']}
    if any(name.casefold() in old_names and name != old_names[name.casefold()] for name in new):
        raise UpdateError('更新不能只改变文件名大小写，请使用不同名称。')
    changed = []
    for name, item in new.items():
        target = safe_target(root, name)
        if not target.is_file() or target.stat().st_size != item['size'] or sha256(target) != item['sha256']:
            changed.append(item)
    removed = sorted(set(old) - set(new))
    return {'current': current, 'release': release, 'changed': changed, 'removed': removed,
            'bytes': sum(x['size'] for x in changed)}


def prepare_update(root, stage, plan, feed_url, progress=lambda *args: None):
    root, stage = Path(root).resolve(), Path(stage).resolve()
    if not stage.is_relative_to(root / 'browser/runtime/updates'):
        raise UpdateError('更新暂存目录无效。')
    stage.mkdir(parents=True, exist_ok=False)
    if shutil.disk_usage(root).free < plan['bytes'] * 2 + 150 * 1024**2:
        raise UpdateError('磁盘空间不足，请至少留出更新大小两倍及 150 MB 的空闲空间。')
    completed = 0
    for item in plan['changed']:
        target = safe_target(stage / 'files', item['path'])
        target.parent.mkdir(parents=True, exist_ok=True)
        # Content-addressed, fixed path; the remote manifest cannot request arbitrary URLs.
        url = urllib.parse.urljoin(feed_url, 'objects/' + item['sha256'])
        size = 0
        digest = hashlib.sha256()
        with open_url(url) as response, target.open('wb') as output:
            while True:
                block = response.read(256 * 1024)
                if not block:
                    break
                size += len(block)
                if size > item['size']:
                    raise UpdateError('下载大小与更新清单不符，原游戏未被修改。')
                digest.update(block)
                output.write(block)
                progress(completed + size, plan['bytes'])
        if size != item['size'] or digest.hexdigest() != item['sha256']:
            raise UpdateError('更新文件校验失败，原游戏未被修改。')
        completed += size
    job = {'root': str(root), 'stage': str(stage), 'fromVersion': plan['current']['version'],
           'release': plan['release'], 'changed': [x['path'] for x in plan['changed']], 'removed': plan['removed']}
    write_json(stage / 'job.json', job)
    return stage / 'job.json'


def validate_job(job):
    root, stage = Path(job['root']).resolve(), Path(job['stage']).resolve()
    if not (root / 'release.json').is_file() or not stage.is_relative_to(root / 'browser/runtime/updates'):
        raise UpdateError('安装目录或暂存目录无效。')
    current = validate_manifest(read_json(root / 'release.json'))
    release = validate_manifest(job['release'])
    if current['version'] != job['fromVersion'] or version_tuple(release['version']) <= version_tuple(current['version']):
        raise UpdateError('安装期间版本已变化，请重新检查更新。')
    if current['publicKey'] != release['publicKey']:
        raise UpdateError('安装发布者不一致。')
    new = {x['path']: x for x in release['files']}
    expected_removed = set(x['path'] for x in current['files']) - set(new)
    if set(job['removed']) != expected_removed or len(job['changed']) != len(set(job['changed'])) or not set(job['changed']).issubset(new):
        raise UpdateError('安装清单不一致。')
    for name in job['changed']:
        target = safe_target(stage / 'files', name)
        item = new[name]
        if not target.is_file() or target.stat().st_size != item['size'] or sha256(target) != item['sha256']:
            raise UpdateError('暂存更新已损坏，原游戏未被修改。')
    # Check unchanged files too: do not silently finish a half-valid installation.
    for name, item in new.items():
        if name not in job['changed']:
            target = safe_target(root, name)
            if not target.is_file() or sha256(target) != item['sha256']:
                raise UpdateError('游戏文件在下载期间发生变化，请重新检查更新。')
    for name in job['changed'] + job['removed']:
        safe_target(root, name)
    return root, stage


def status(root, state, message, **extra):
    write_json(Path(root) / 'browser/runtime/update-status.json', {'state': state, 'message': message, **extra})


def recover_pending(root):
    root = Path(root).resolve()
    journal_path = root / 'browser/runtime/update-journal.json'
    if not journal_path.exists():
        return False
    journal = read_json(journal_path)
    stage = Path(journal['stage']).resolve()
    if not stage.is_relative_to(root / 'browser/runtime/updates'):
        raise UpdateError('恢复目录不在游戏更新暂存区。')
    for entry in reversed(journal['entries']):
        name = entry['path']
        target = safe_target(root, name, managed=name != 'release.json')
        backup = safe_target(stage / 'backup', name, managed=name != 'release.json')
        if entry['existed']:
            if not backup.is_file():
                raise UpdateError('更新备份不完整，请保留 browser/runtime/updates 并联系开发者。')
            target.parent.mkdir(parents=True, exist_ok=True)
            temp = target.with_name(target.name + '.rw-restore')
            shutil.copy2(backup, temp)
            os.replace(temp, target)
        elif target.is_file():
            target.unlink()
    journal_path.unlink()
    status(root, 'rolled_back', '上次更新未完成，已恢复原版本，可以重新试玩。')
    return True


def apply_update(job, fail_after=None):
    root, stage = validate_job(job)
    journal_path = root / 'browser/runtime/update-journal.json'
    if journal_path.exists():
        raise UpdateError('存在未恢复的更新，请先重新启动游戏。')
    entries = []
    # Snapshot only managed files that change; user configuration/save files are untouched.
    for name in job['changed'] + job['removed'] + ['release.json']:
        target = safe_target(root, name, managed=name != 'release.json')
        backup = safe_target(stage / 'backup', name, managed=name != 'release.json')
        existed = target.is_file()
        if existed:
            backup.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(target, backup)
        entries.append({'path': name, 'existed': existed})
    write_json(journal_path, {'stage': str(stage), 'entries': entries})
    try:
        for index, name in enumerate(job['changed']):
            target = safe_target(root, name)
            source = safe_target(stage / 'files', name)
            target.parent.mkdir(parents=True, exist_ok=True)
            temp = target.with_name(target.name + '.rw-new')
            shutil.copy2(source, temp)
            os.replace(temp, target)
            if fail_after is not None and index + 1 >= fail_after:
                raise OSError('Injected replacement failure')
        for name in job['removed']:
            target = safe_target(root, name)
            if target.is_file():
                target.unlink()
        write_json(root / 'release.json', job['release'])
        journal_path.unlink()
        status(root, 'complete', '更新完成，正在重新启动游戏。', version=job['release']['version'])
    except Exception:
        recover_pending(root)
        raise
