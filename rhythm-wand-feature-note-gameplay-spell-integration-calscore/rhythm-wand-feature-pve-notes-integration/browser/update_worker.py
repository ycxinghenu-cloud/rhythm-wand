"""Detached installer: copied outside the game before replacing its Python runtime."""
import argparse
from pathlib import Path
import subprocess
import sys
import time

sys.path.insert(0, str(Path(__file__).resolve().parent))
from update_core import apply_update, read_json, recover_pending, status, validate_job


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--job')
    parser.add_argument('--recover')
    parser.add_argument('--no-restart', action='store_true')
    parser.add_argument('--no-stop', action='store_true')
    args = parser.parse_args()
    if args.recover:
        recover_pending(args.recover)
        return
    job = read_json(args.job)
    root = Path(job['root']).resolve()
    should_restart = False
    flags = getattr(subprocess, 'CREATE_NO_WINDOW', 0)
    powershell = str(Path(__import__('os').environ.get('SystemRoot', r'C:\Windows')) / 'System32/WindowsPowerShell/v1.0/powershell.exe')
    try:
        root, _ = validate_job(job)
        if not args.no_stop:
            should_restart = True
            # Let the HTTP response/desktop dialog finish before stopping the old relay.
            time.sleep(1.5)
            subprocess.run([powershell, '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File',
                            str(Path(__file__).with_name('stop_for_update.ps1')), '-GameRoot', str(root)],
                           check=True, creationflags=flags, timeout=35)
        apply_update(job)
    except Exception as exc:
        status(root, 'error', '更新失败：' + str(exc) + '。请查看更新日志；未完成的事务会在下次启动时尝试恢复。')
        raise
    finally:
        # Restart the original version too after a failed transaction.
        if should_restart and not args.no_restart and (root / '启动网页试玩.cmd').exists():
            with (root / 'browser/runtime/update-restart.log').open('w', encoding='utf-8') as log:
                result = subprocess.run([powershell, '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File',
                                         str(root / 'browser/start.ps1'), '-NoBrowser'],
                                        cwd=root, stdout=log, stderr=subprocess.STDOUT, creationflags=flags, timeout=100)
            if result.returncode:
                status(root, 'restart_needed', '文件更新已结束，但连接服务未能重启。请双击“启动网页试玩.cmd”。')


if __name__ == '__main__':
    main()
