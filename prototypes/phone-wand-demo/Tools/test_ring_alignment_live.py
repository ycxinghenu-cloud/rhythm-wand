"""Regression against the built player, using synthetic UDP sensor input.

Start a fresh player with -posePort 15056 -ackPort 15057 -logFile PLAYER_LOG.
Use the normal mixed encounter (no -circleChallenge / -orbsOnly).
Usage: python Tools/test_ring_alignment_live.py PLAYER_LOG
This does not measure real-phone tracking or network latency.
"""
import json
import math
from pathlib import Path
import re
import socket
import sys
import time
import uuid

log = Path(sys.argv[1])
sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
sock.bind(('127.0.0.1', 15057))
sock.settimeout(.1)
session = str(uuid.uuid4())
seq = 0
entry = (35, 30, 15)
accel = (2, 1, -1)


def text():
    return log.read_text(encoding='utf-8', errors='replace') if log.exists() else ''


def send(pose, acceleration=accel):
    global seq
    seq += 1
    sock.sendto(json.dumps(dict(session=session, seq=seq, calibration=0,
        alpha=pose[0], beta=pose[1], gamma=pose[2], motion=True,
        ax=acceleration[0], ay=acceleration[1], az=acceleration[2])).encode(),
        ('127.0.0.1', 15056))
    deadline = time.monotonic() + .25
    while time.monotonic() < deadline:
        try:
            ack = json.loads(sock.recvfrom(4096)[0])
            if ack.get('session') == session and ack.get('seq') == seq:
                return ack
        except (socket.timeout, ConnectionResetError):
            return None
    return None


def hold(seconds, pose=entry, acceleration=accel):
    acks = []
    until = time.monotonic() + seconds
    while time.monotonic() < until:
        ack = send(pose, acceleration)
        if ack:
            acks.append(ack)
        time.sleep(.012)
    assert acks, 'Player stopped acknowledging poses'
    return acks


def mul(a, b):
    x, y, z, w = a
    X, Y, Z, W = b
    return (w*X+x*W+y*Z-z*Y, w*Y-x*Z+y*W+z*X,
            w*Z+x*Y-y*X+z*W, w*W-x*X-y*Y-z*Z)


def axis(degrees, index):
    q = [0., 0., 0., math.cos(math.radians(degrees)/2)]
    q[index] = math.sin(math.radians(degrees)/2)
    return tuple(q)


def physical(pose):
    return mul(mul(axis(pose[0], 2), axis(-pose[1], 0)), axis(-pose[2], 1))


def rotation(ack):
    return tuple(ack[k] for k in ('x', 'y', 'z', 'w'))


def separation(a, b):
    dot = abs(sum(x*y for x, y in zip(a, b)))
    dot /= math.sqrt(sum(x*x for x in a) * sum(x*x for x in b))
    return math.degrees(2*math.acos(min(1., dot)))


def position(ack):
    return tuple(ack[k] for k in ('px', 'py', 'pz'))


try:
    deadline = time.monotonic() + 30
    while not send((0, 0, 0), (0, 0, 0)):
        assert time.monotonic() < deadline, 'Player unavailable'
        time.sleep(.03)
    hold(.1, (0, 0, 0), (0, 0, 0))
    # Enter naturally, while already rotated AND translated. A hard reset of
    # either calibration or movement becomes observable at the phase boundary.
    deadline = time.monotonic() + 24
    before = None
    while 'RING_BEGIN' not in text():
        before = hold(.06)[-1]
        assert time.monotonic() < deadline, 'Ring did not begin'
    held = hold(.45)
    jump = max(separation(physical(entry), rotation(a)) for a in held)
    assert jump < 1, f'Ring entry moved a stationary wand by {jump:.2f} degrees'
    drift = max(math.dist(position(before), position(a)) for a in held)
    assert drift < .025, f'Entry reset translation: {drift:.4f}'
    assert 'RING_PASS' not in text(), 'Entry alignment manufactured circle progress'
    print(f'PASS: stationary entry, rotation error {jump:.3f} deg; position change {drift:.4f}', flush=True)

    # Crucially the FIRST real movement must affect the wand. Holding identical
    # packets after it must not turn this into a no-op until a second gesture.
    first = (35, 22, 15)
    responses = []
    for pose in (first, (25, 22, 15), (25, 22, -12), entry):
        expected = physical(pose)
        ack = hold(.24, pose)[-1]
        error = separation(expected, rotation(ack))
        assert error < 1, f'Normal 3D rotation changed during the ring at {pose}: {error:.2f} deg'
        responses.append(rotation(ack))
    first_turn = separation(responses[0], physical(entry))
    assert first_turn > 3, f'First movement was swallowed: {first_turn:.2f} deg'
    assert separation(responses[0], responses[1]) > 3, 'Next phone turn was swallowed'
    # The normal calibrated rest remains identical in every encounter.
    neutral = hold(.2, (0, 0, 0))[-1]
    assert separation(rotation(neutral), physical((0, 0, 0))) < 1, 'Neutral pose is not the normal calibrated rest'
    after_neutral = hold(.24, first)[-1]
    assert separation(rotation(after_neutral), responses[0]) < 1, 'Neutral froze the next movement'
    print(f'PASS: first movement rotates {first_turn:.2f} deg; next turn, return and re-engagement follow', flush=True)

    # Physical rotation must remain identical through success and the next orb.
    hold(.2, (0, 0, 0))
    tracked = []
    for swept in range(0, 226, 3):
        pose = (-swept, 0, 0)
        ack = send(pose)
        if ack:
            tracked.append(separation(physical(pose), rotation(ack)))
        time.sleep(.018)
    assert tracked and max(tracked) < 1, f'Wand no longer follows physical circular input: {max(tracked, default=-1):.2f} deg'
    assert text().count('RING_PASS') == 1, 'Circle did not pass exactly once'
    deadline = time.monotonic() + 12
    while 'RING_END' not in text():
        hold(.1)
        assert time.monotonic() < deadline, 'Ring never ended'
    after = hold(.3)[-1]
    assert separation(rotation(after), physical(entry)) < 1, 'Normal physical tracking changed after ring'
    passed = float(re.search(r'RING_PASS time=([\d.]+)', text())[1])
    resumed = float(re.search(r'ORBS_RESUME time=([\d.]+)', text())[1])
    assert abs(resumed-passed) < .04, 'Success still has a waiting phase'
    assert 'Exception:' not in text(), 'Runtime exception; inspect log'
    print(f'RING_ALIGNMENT_LIVE_PASS: same 3D control before/during/after ring (max error {max(tracked):.2f} deg), one pass, immediate continuation', flush=True)
finally:
    sock.close()
