"""Actual-player UDP regression; this does not test a real phone or network.
Fresh player: -posePort 15056 -ackPort 15057 -circleChallenge
Usage: python Tools/test_ring_live.py PLAYER_LOG [pass|reverse|early|timeout]
"""
import json, math, re, socket, sys, time, uuid
from pathlib import Path

log=Path(sys.argv[1])
case=sys.argv[2] if len(sys.argv)>2 else 'pass'
assert case in ('pass','reverse','early','timeout')
sock=socket.socket(socket.AF_INET,socket.SOCK_DGRAM)
sock.bind(('127.0.0.1',15057));sock.settimeout(.1)
session=str(uuid.uuid4());seq=0

def text():
    return log.read_text(encoding='utf-8',errors='replace') if log.exists() else ''

def send(alpha=0,beta=0,accel=(0,0,0)):
    global seq
    seq+=1
    sock.sendto(json.dumps(dict(session=session,seq=seq,calibration=0,
        alpha=alpha,beta=beta,gamma=0,motion=True,
        ax=accel[0],ay=accel[1],az=accel[2])).encode(),('127.0.0.1',15056))
    deadline=time.monotonic()+.2
    while time.monotonic()<deadline:
        try:
            a=json.loads(sock.recvfrom(4096)[0])
            if a.get('session')==session and a.get('seq')==seq:return a
        except (socket.timeout,ConnectionResetError):return None
    return None

def hold(seconds,accel=(0,0,0)):
    acks=[];until=time.monotonic()+seconds
    while time.monotonic()<until:
        a=send(accel=accel)
        if a:acks.append(a)
        time.sleep(.012)
    return acks

def events(name):
    return [float(t) for t in re.findall(rf'{name} time=([\d.]+)',text())]

try:
    deadline=time.monotonic()+30
    while not (baseline:=send()):
        assert time.monotonic()<deadline,'Player unavailable'
        time.sleep(.03)
    while 'RING_BEGIN' not in text():
        hold(.1)
        assert time.monotonic()<deadline,'Ring did not begin'
    if case!='early':
        up=hold(.45,(0,.6,0))
        assert max(a['py']-baseline['py'] for a in up)>.055,'Small upward motion reduced again'
        hold(.5)
        forward=hold(.4,(0,0,-6))
        assert max(a['pz']-baseline['pz'] for a in forward)>.1,'Forward translation removed'
        hold(.6)
        assert not events('RING_PASS'),'Pure translation completed a circle'
    if case!='timeout':
        sign=1 if case=='reverse' else -1
        for swept in range(0,181,6 if case=='early' else 3):
            alpha=sign*swept
            ack=send(alpha)
            assert ack, 'No pose ACK during physical circle'
            expected=(0,0,math.sin(math.radians(alpha)/2),math.cos(math.radians(alpha)/2))
            actual=tuple(ack[k] for k in ('x','y','z','w'))
            dot=abs(sum(a*b for a,b in zip(actual,expected)))
            assert dot>.9999, f'Normal phone rotation changed during ring: {alpha}, {actual}'
            if swept<180:
                assert not events('RING_PASS'),'Less than 180 degrees passed'
            time.sleep(.006 if case=='early' else .018)
        hold(.1)
        assert len(events('RING_PASS'))==1,'Physical half circle did not pass exactly once'
        passed_degrees=float(re.search(r'RING_PASS time=[\d.]+ degrees=([\d.]+)',text())[1])
        assert abs(passed_degrees-180)<.1,'Physical half-circle threshold changed'
        assert 'score=500' in text(),'Ring score was not 500'
    deadline=time.monotonic()+17
    while not events('ORBS_RESUME'):
        hold(.1)
        assert time.monotonic()<deadline,'Encounter never returned to orbs'
    hold(.8)
    began,ended=events('RING_BEGIN')[0],events('RING_END')[0]
    resumed=events('ORBS_RESUME')[0]
    assert 'orbs=0 depth=23.58 window=5 required=180' in text(),'Ring did not start alone/far with new rules'
    if case=='timeout':
        assert re.search(r'RING_ARRIVED time=[\d.]+ depth=0.25',text()),'Uncompleted ring never reached near plane'
        assert 3.98<=events('RING_ARRIVED')[0]-began<4.15,'Approach did not last four seconds'
        assert 4.98<=ended-began<5.15,'Gesture window was not five seconds'
        assert not events('RING_PASS'),'Stationary phone passed a ring'
        assert 'passed=False' in text()
        assert abs(resumed-ended)<.04,'Timed-out ring still waits before continuing'
        assert events('ORB_SPAWN') and abs(events('ORB_SPAWN')[0]-ended)<.04,'No new orb immediately after timeout'
        assert all(t>=ended for t in events('ORB_SPAWN')),'Orbs overlapped an active ring'
        assert not events('RING_SUCCESS_VISUAL'),'Timeout incorrectly showed success feedback'
    else:
        assert len(events('RING_PASS'))==1,'Ring scored again while stationary'
        assert 'passed=True' in text()
        passed=events('RING_PASS')[0]
        assert abs(ended-passed)<.04 and abs(resumed-passed)<.04,'Successful ring still waits before continuing'
        assert events('ORB_SPAWN') and abs(events('ORB_SPAWN')[0]-passed)<.04,'No new orb immediately after success'
        assert all(t>=passed for t in events('ORB_SPAWN')),'Orbs overlapped an active ring'
        feedback=re.findall(r'RING_SUCCESS_VISUAL time=([\d.]+) enabled=(\w+) color=([0-9A-F]+) orbColor=([0-9A-F]+)',text())
        assert len(feedback)==1,'Success color feedback was not shown exactly once'
        started,enabled,color,orb_color=feedback[0]
        assert abs(float(started)-passed)<.04 and enabled=='True','Success ring was hidden or delayed'
        assert color==orb_color and color.startswith('40FF'),'Success ring did not use the cyan-blue orb color'
        finished=events('RING_SUCCESS_VISUAL_END')
        assert len(finished)==1 and .64<=finished[0]-passed<.85,'Blue feedback was invisible, too short or never cleared'
        assert events('ORB_SPAWN')[0]<finished[0],'Success feedback blocked the next orb'
        assert re.search(r'RING_SUCCESS_VISUAL_END time=[\d.]+ enabled=False orbs=[1-9]',text()),'Blue ring did not clear while orbs were in flight'
        if case=='early':
            assert ended-began<3,'Early success still waits for the ring to arrive'
    assert 'Exception:' not in text(),'Player exception; inspect log'
    print(f'RING_LIVE_PASS [{case}]: physical rotation, XYZ movement, 180-degree judgement, immediate success / five-second timeout, nonblocking blue success feedback')
finally:
    sock.close()
