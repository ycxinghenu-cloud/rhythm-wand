"""Build a local Windows playable folder/ZIP and signed incremental update feed.

Never uploads, commits, or contacts GitHub. Uses an existing successful Unity build.
"""
import argparse
import base64
import importlib.metadata
import json
from pathlib import Path
import shutil
import subprocess
import sys
import zipfile

REPO = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(REPO / 'browser'))
sys.path.insert(0, str(REPO / 'browser/vendor'))
from update_core import PRODUCT, PLATFORM, sha256, validate_manifest, version_tuple, write_json

SERVICE_FILES = ['relay.py', 'lan_rtc.py', 'desktop_routes.py', 'network.ps1', 'start.ps1', 'stop.ps1',
                 'allow-hotspot.ps1', 'requirements.txt', 'update_core.py', 'update_worker.py',
                 'update_service.py', 'stop_for_update.ps1', 'check-updates.ps1']
LAUNCH_FILES = ['启动网页试玩.cmd', '停止网页连接.cmd', '允许局域网连接（管理员）.cmd', '检查更新.cmd']


def copy_tree(source, target, exclude=()):
    source, target = Path(source), Path(target)
    for path in source.rglob('*'):
        relative = path.relative_to(source)
        if any(x in exclude or x.endswith('_DoNotShip') for x in relative.parts):
            continue
        if path.is_file() and path.suffix not in ('.pyc', '.pdb'):
            destination = target / relative
            destination.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(path, destination)


def load_key(path):
    from cryptography.hazmat.primitives import serialization
    from cryptography.hazmat.primitives.asymmetric.ed25519 import Ed25519PrivateKey
    path = Path(path)
    if path.exists():
        key = serialization.load_pem_private_key(path.read_bytes(), password=None)
        if not isinstance(key, Ed25519PrivateKey):
            raise ValueError('Expected the existing Ed25519 release signing key.')
    else:
        key = Ed25519PrivateKey.generate()
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(key.private_bytes(serialization.Encoding.PEM, serialization.PrivateFormat.PKCS8, serialization.NoEncryption()))
    return key


def inventory(folder, version, public_key, notes=''):
    files = []
    for path in sorted(Path(folder).rglob('*')):
        if not path.is_file():
            continue
        relative = path.relative_to(folder).as_posix()
        if relative in ('release.json', 'update-config.json') or relative.startswith('browser/runtime/') or '__pycache__' in path.parts:
            continue
        files.append({'path': relative, 'size': path.stat().st_size, 'sha256': sha256(path)})
    return validate_manifest({'schema': 1, 'product': PRODUCT, 'platform': PLATFORM, 'version': version,
                              'publicKey': public_key, 'notes': notes, 'files': files})


def create_feed(folder, feed, key, release):
    feed = Path(feed)
    (feed / 'objects').mkdir(parents=True, exist_ok=True)
    for item in release['files']:
        target = feed / 'objects' / item['sha256']
        if not target.exists():
            shutil.copy2(Path(folder) / item['path'], target)
    payload = json.dumps(release, ensure_ascii=False, sort_keys=True, separators=(',', ':')).encode('utf-8')
    write_json(feed / 'latest.json', {'payload': base64.b64encode(payload).decode(),
                                    'signature': base64.b64encode(key.sign(payload)).decode()})


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', required=True, type=Path, help='New release folder; must not already exist')
    parser.add_argument('--python-home', required=True, type=Path, help='Extracted official Python 3.12 Windows x64 embeddable package')
    parser.add_argument('--version', default='1.0.0')
    parser.add_argument('--key', required=True, type=Path, help='Private signing key OUTSIDE the distributable folder')
    parser.add_argument('--feed', required=True, type=Path, help='Local-only static update feed directory')
    parser.add_argument('--manifest-url', default='', help='Leave empty until publishing to an accessible HTTPS host')
    parser.add_argument('--notes', default='电脑魔法界面、原手机控制页、内置运行环境及检查更新。')
    args = parser.parse_args()
    version_tuple(args.version)
    output = args.output.resolve()
    if output.exists():
        raise SystemExit('Output already exists; choose a new version/folder to preserve the existing package.')
    if args.key.resolve().is_relative_to(output) or args.feed.resolve().is_relative_to(output):
        raise SystemExit('Signing key and update feed must stay OUTSIDE the playable folder.')
    python_home = args.python_home.resolve()
    for name in ('python.exe', 'python312.dll', 'python312.zip', 'python312._pth', 'LICENSE.txt'):
        if not (python_home / name).is_file():
            raise SystemExit('Use the official Windows embeddable Python package: missing ' + name)
    py = python_home / 'python.exe'
    probe = subprocess.check_output([str(py), '-I', '-c', 'import sys,struct; print(sys.version_info[:2]); print(struct.calcsize("P")*8)'], text=True)
    if '(3, 12)' not in probe or '64' not in probe:
        raise SystemExit('This package requires a Python 3.12 x64 source runtime.')
    game = REPO / 'Build/BrowserControl'
    for name in ('RhythmWand.exe', 'UnityPlayer.dll', 'RhythmWand_Data'):
        if not (game / name).exists():
            raise SystemExit('Build Unity once with browser/build.ps1 before packaging: missing ' + name)
    subprocess.run([str(py), '-c', 'import sys; sys.path.insert(0,sys.argv[1]); import aiohttp,aiortc,aioice,qrcode,PIL', str(REPO / 'browser/vendor')], check=True)
    key = load_key(args.key)
    from cryptography.hazmat.primitives import serialization
    public_key = base64.b64encode(key.public_key().public_bytes(serialization.Encoding.Raw, serialization.PublicFormat.Raw)).decode()
    output.mkdir(parents=True)
    copy_tree(game, output / 'Build/BrowserControl')
    for name in SERVICE_FILES:
        target = output / 'browser' / name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(REPO / 'browser' / name, target)
    copy_tree(REPO / 'browser/web', output / 'browser/web', {'__pycache__'})
    copy_tree(REPO / 'browser/bin', output / 'browser/bin', {'__pycache__'})
    copy_tree(REPO / 'browser/vendor', output / 'browser/vendor', {'__pycache__', 'bin'})
    for name in LAUNCH_FILES:
        shutil.copy2(REPO / name, output / name)
    runtime = output / 'runtime/python'
    runtime.mkdir(parents=True)
    # Never copy a developer's configured Lib or site-packages into a release.
    for path in python_home.iterdir():
        if path.is_file() and (path.suffix.lower() in ('.exe', '.dll', '.pyd', '.zip') or path.name == 'LICENSE.txt'):
            shutil.copy2(path, runtime / path.name)
    # Isolated module paths: never import packages from the recipient's Python/Anaconda.
    (runtime / 'python312._pth').write_text('python312.zip\n.\n../../browser\n../../browser/vendor\n', encoding='ascii')
    instructions = '''律动魔杖 Windows 64 位试玩版

无需安装 Unity、Python 或另外下载连接依赖。请先完整解压到可写目录，不要在压缩包内直接运行。
1. 电脑与手机连接同一 Wi-Fi 或热点，网络能访问互联网并允许设备互通。
2. 双击“启动网页试玩.cmd”，等待电脑网页菜单与游戏窗口打开。
3. 点击“双人模式”，P1 / P2 分别扫码；iPhone 使用 Safari，安卓优先 Chrome。
4. 手机点击“启用传感器并连接”，允许权限，握稳后点“重新校准”。保持网页在前台。
5. 回到电脑 Unity 游戏窗口试玩。结束时关闭游戏，再双击“停止网页连接.cmd”。

电脑菜单：http://127.0.0.1:8766/ （只供电脑打开，手机扫描生成的 HTTPS 二维码。）
首次防火墙提示请允许当前局域网；如被阻止，可右键“允许局域网连接（管理员）.cmd”以管理员身份运行。
临时 HTTPS 隧道仍需联网；依赖已内置不等于游戏可完全离线扫码。
同一电脑不要同时启动多个版本；切换热点后停止并重新启动，手机扫新码。

更新：点击电脑网页右上角“检查更新”，或双击“检查更新.cmd”。
检查只读取版本信息；你确认“下载并更新”后才下载有变化的文件，校验通过后退出游戏并自动重启。
更新失败会保留或恢复原版本；个人配置 update-config.json、运行记录及非发行清单文件不被覆盖。
当前只在本地制作，未发布在线更新源；未配置时会明确显示“尚未配置在线更新地址”，不会假称最新版。
更新后手机需要重新扫码。此前已下载的旧包不会因为 main 分支更新而自动改变，须发布新版更新源。

保留原有玩法和手机页面。电脑曲库目前用于试听与选择展示，尚未与 Unity 谱面联动。
本版本面向 Windows 10/11 x64；其他系统未验证。日志在 browser/runtime，第三方许可证随包提供。
'''
    (output / '使用说明.txt').write_text(instructions, encoding='utf-8-sig')
    packages = sorted((d.metadata.get('Name', 'unknown'), d.version) for d in importlib.metadata.distributions(path=[str(REPO / 'browser/vendor')]))
    notice = 'Rhythm Wand bundled components\n\nPython: runtime/python/LICENSE.txt\ncloudflared: browser/bin/cloudflared-LICENSE.txt\nPython dependencies: respective browser/vendor/*.dist-info licenses and metadata.\nUnity runtime: the game build produced by the project Unity Editor; no Editor included.\nProject UI/music/images are retained unchanged from the supplied project.\n\nDependencies:\n' + '\n'.join(f'{name}=={version}' for name, version in packages) + '\n'
    (output / 'THIRD-PARTY-NOTICES.txt').write_text(notice, encoding='utf-8')
    write_json(output / 'update-config.json', {'manifestUrl': args.manifest_url})
    release = inventory(output, args.version, public_key, args.notes)
    write_json(output / 'release.json', release)
    # Prove this exact self-contained runtime can import all native modules without site-packages.
    subprocess.run([str(runtime / 'python.exe'), '-c', 'import sys,struct; import aiohttp,aiortc,aioice,qrcode,PIL,av,cryptography; print("BUNDLED RUNTIME PASS",sys.version.split()[0],struct.calcsize("P")*8)'], check=True, cwd=output)
    create_feed(output, args.feed, key, release)
    archive = output.parent / (output.name + '.zip')
    if archive.exists():
        raise SystemExit('ZIP already exists; choose a new output.')
    with zipfile.ZipFile(archive, 'w', zipfile.ZIP_DEFLATED, compresslevel=6) as target:
        for path in sorted(output.rglob('*')):
            if path.is_file() and '__pycache__' not in path.parts and not path.relative_to(output).as_posix().startswith('browser/runtime/'):
                target.write(path, Path(output.name) / path.relative_to(output))
    (archive.parent / (archive.name + '.sha256')).write_text(sha256(archive) + '  ' + archive.name + '\n', encoding='utf-8')
    print(json.dumps({'folder': str(output), 'zip': str(archive), 'version': args.version,
                      'files': len(release['files']), 'sizeMB': round(archive.stat().st_size / 1048576, 1)}, ensure_ascii=False))


if __name__ == '__main__':
    main()
