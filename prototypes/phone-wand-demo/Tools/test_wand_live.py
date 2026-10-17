"""Synthetic UDP integration test against one running player, without the relay.
Launch it with -posePort 15056 -ackPort 15057 to isolate it from normal input.
Does not measure phone sensor precision or end-to-end latency.
"""
import argparse
import json
import math
import socket
import time
import uuid

parser=argparse.ArgumentParser()
parser.add_argument('--pose-port',type=int,default=15056)
parser.add_argument('--ack-port',type=int,default=15057)
args=parser.parse_args()
sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
sock.bind(('127.0.0.1', args.ack_port))
sock.settimeout(.15)
session = str(uuid.uuid4())
seq = 0
calibration = 0
baseline = None

def run(seconds, alpha=0, beta=0, gamma=0, accel=None):
    global seq
    output = []
    start = time.monotonic()
    while (elapsed := time.monotonic()-start) < seconds:
        seq += 1
        a = alpha(elapsed) if callable(alpha) else alpha
        packet = dict(session=session, seq=seq, calibration=calibration,
                      alpha=a, beta=beta, gamma=gamma, motion=accel is not None,
                      ax=accel[0] if accel else 0, ay=accel[1] if accel else 0,
                      az=accel[2] if accel else 0)
        sock.sendto(json.dumps(packet).encode(), ('127.0.0.1', args.pose_port))
        deadline = time.monotonic()+.1
        while time.monotonic()<deadline:
            try:
                raw, _ = sock.recvfrom(2048)
            except socket.timeout:
                break
            ack = json.loads(raw)
            if ack.get('session') == session and ack.get('seq') == seq:
                output.append(ack)
                break
        time.sleep(1/60)
    assert output, 'No matching Unity ACK. Start one player, stop relay/editor Play.'
    for item in output:
        assert all(math.isfinite(item[k]) for k in ('px','py','pz','x','y','z','w'))
        radius=sum(((item[k]-baseline[k])/limit)**2 for k,limit in zip(('px','py','pz'),(.75,.75,.65)))
        assert radius < 1.005, ('Outside movement envelope', item)
    return output

def distance(ack):
    return math.sqrt(sum((ack[k]-baseline[k])**2 for k in ('px','py','pz')))

try:
    deadline=time.monotonic()+30
    while True:
        sock.sendto(json.dumps(dict(session=session,seq=0,calibration=0,alpha=0,beta=0,gamma=0)).encode(),('127.0.0.1',args.pose_port))
        try:
            ack=json.loads(sock.recvfrom(2048)[0])
            if ack.get('session')==session:break
        except (socket.timeout,ConnectionResetError):
            pass
        assert time.monotonic()<deadline,'Player did not become ready within 30 seconds'
        time.sleep(.1)
    baseline={k:ack[k] for k in ('px','py','pz')}
    rest = run(1, accel=(.03,.03,.03))[-1]
    assert distance(rest)<.005 and not rest['swinging'], rest
    for axis, accel, sign in [('px',(6,0,0),1),('px',(-6,0,0),-1),
                              ('py',(0,6,0),1),('pz',(0,0,-6),1)]:
        moving = run(.5, accel=accel)
        displacement = max(sign*(a[axis]-baseline[axis]) for a in moving)
        assert displacement>.1, (axis, displacement)
        assert any(a['swinging'] for a in moving)
        settled = run(1.7, accel=(0,0,0))[-1]
        assert distance(settled)<.015 and not settled['swinging'], settled
    print('PASS: actual player rest, left/right/up/forward translation, bounds and return', flush=True)
    for sign in (-1,1):
        small=run(.4,accel=(0,.6*sign,0))
        assert max(sign*(a['py']-baseline['py']) for a in small)>.055, 'Small up/down movement invisible'
        assert max(abs(a['px']-baseline['px'])+abs(a['pz']-baseline['pz']) for a in small)<.01, 'Vertical motion cross-axis leakage'
        run(2,accel=(0,0,0))
    print('PASS: small upward/downward inputs move the actual wand without lateral leakage',flush=True)
    rotation = run(.4, alpha=lambda t: -min(50,t*125))
    assert max(a['px']-baseline['px'] for a in rotation)>.08, rotation[-1]
    held=run(1.7,alpha=-50)[-1]
    assert distance(held)<.02 and not held['swinging'], held
    expected=math.sin(math.radians(-25))
    assert abs(held['z']-expected)<.02 and abs(held['w']-math.cos(math.radians(25)))<.02
    print('PASS: orientation follows while rotation-only swing returns independently', flush=True)
    calibration += 1
    calibrated=run(.2,alpha=-50)[-1]
    assert distance(calibrated)<.005 and abs(calibrated['w'])>.999 and not calibrated['swinging']
    run(.4,alpha=-50,accel=(10,0,0))
    time.sleep(2)
    resumed=run(.15,alpha=-50)[0]
    assert distance(resumed)<.02 and not resumed['swinging'], resumed
    session=str(uuid.uuid4())
    reconnected=run(.2,alpha=80,beta=40)[-1]
    assert distance(reconnected)<.005 and abs(reconnected['w'])>.999 and not reconnected['swinging']
    print('PASS: calibration, stale input, disconnect return and new session reset', flush=True)
finally:
    sock.close()
