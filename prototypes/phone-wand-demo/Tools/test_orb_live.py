"""Synthetic local UDP smoke test. Close phone input before running.

Run the player with -logFile pointing at the path supplied here. Start this test
immediately after launching a fresh player. This does not measure phone latency.
"""
import json
import socket
import sys
import time
import uuid
from pathlib import Path

log = Path(sys.argv[1])
pose_port = int(sys.argv[2]) if len(sys.argv)>2 else 5056
deadline = time.monotonic() + 30
while not log.exists() or 'UnloadTime:' not in log.read_text(encoding='utf-8', errors='replace'):
    if time.monotonic() > deadline:
        raise RuntimeError('Player did not finish loading')
    time.sleep(.1)
sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
session = str(uuid.uuid4())
start = time.monotonic()
seq = 0
while (elapsed := time.monotonic() - start) < 16:
    # Start vertical and motionless. Near the first orb, tilt toward +world Z.
    # Then keep still: later incoming balls must never award passive points.
    beta = -min(12, max(0, (elapsed - 1.1) * 20))
    packet = dict(session=session, seq=seq, calibration=0, alpha=0, beta=beta, gamma=0)
    sock.sendto(json.dumps(packet).encode(), ('127.0.0.1', pose_port))
    seq += 1
    time.sleep(1 / 60)
sock.close()
text = log.read_text(encoding='utf-8', errors='replace')
assert text.count('ORB_HIT score=100 hits=1') == 1, 'Expected exactly one first-orb score'
assert 'ORB_HIT score=200' not in text, 'Static sword must not earn more points'
assert 'ORB_MISS score=100 misses=1' in text, 'Later orb should miss without a new slash'
assert 'Exception:' not in text, 'Player exception; inspect log'
print('PASS: actual player awarded 100 once, later static sword missed; no player exception')
