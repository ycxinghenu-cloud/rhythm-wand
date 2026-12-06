"""Extract local audio attacks for chart authoring (NumPy + FFmpeg, no uploads).

Attack times identify signal transients, not a guaranteed perceptual beat grid.
Review musical sections and playtest the authored chart before release.
"""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import numpy as np

ROOT=Path(__file__).resolve().parents[2]

def executable(name):
    found=shutil.which(name)
    if found:return found
    fallback=Path('D:/tools/ffmpeg/bin')/(name+'.exe')
    if fallback.is_file():return str(fallback)
    raise FileNotFoundError('Install FFmpeg or add '+name+' to PATH')

def analyze(source,song):
    duration=float(json.loads(subprocess.check_output([executable('ffprobe'),'-v','error',
        '-show_entries','format=duration','-of','json',str(source)]))['format']['duration'])
    rate=22050;size=1024;hop=220
    raw=subprocess.check_output([executable('ffmpeg'),'-v','error','-i',str(source),'-f','f32le',
        '-ac','1','-ar',str(rate),'pipe:1'])
    samples=np.frombuffer(raw,dtype='<f4')
    frames=np.lib.stride_tricks.sliding_window_view(samples,size)[::hop]
    window=np.hanning(size)
    magnitude=np.abs(np.fft.rfft(frames*window,axis=1))
    frequencies=np.fft.rfftfreq(size,1/rate)
    log=np.log1p(magnitude*20)
    difference=np.maximum(0,np.diff(log,axis=0,prepend=log[:1]))
    mask=(frequencies>=80)&(frequencies<=9000)
    flux=difference[:,mask].mean(axis=1)
    rms=np.sqrt((frames*frames).mean(axis=1))
    baseline=np.median(np.lib.stride_tricks.sliding_window_view(np.pad(flux,(50,50),mode='edge'),101),axis=1)
    onset=np.maximum(0,flux-baseline*.8)
    global_scale=max(float(np.quantile(onset,.95)),1e-8)
    absolute=onset/global_scale
    normal=np.zeros_like(onset)
    radius=250
    for i in range(0,len(onset),50):
        scale=max(float(np.quantile(onset[max(0,i-radius):i+radius+50],.92)),global_scale*.07)
        normal[i:i+50]=onset[i:i+50]/scale
    times=(np.arange(len(frames))*hop+size/2)/rate
    peaks=np.flatnonzero((normal[1:-1]>normal[:-2])&(normal[1:-1]>=normal[2:]))+1
    peaks=[int(i) for i in peaks if normal[i]>=.25 and rms[i]>float(rms.max())*.01]
    selected=[]
    for i in sorted(peaks,key=lambda i:normal[i],reverse=True):
        if all(abs(i-j)*hop/rate>=.10 for j in selected):selected.append(i)
    events=[dict(time=round(max(0,float(times[i])-.018),4),strength=round(float(normal[i]),3),
                 absolute=round(float(absolute[i]),3)) for i in sorted(selected)]
    result=dict(sourceSha256=hashlib.sha256(source.read_bytes()).hexdigest(),duration=duration,
        method='Local 22050Hz spectral-flux attacks, 1024-sample Hann window, 220-sample hop, local loudness normalization; playtest draft',
        events=events)
    output=Path(__file__).parent/'analysis'/f'{song}-attacks.json'
    output.parent.mkdir(exist_ok=True)
    output.write_text(json.dumps(result,ensure_ascii=False,separators=(',',':'))+'\n',encoding='utf-8')
    work=ROOT/'local-backups'/f'{song}-authoring';work.mkdir(parents=True,exist_ok=True)
    np.savez_compressed(work/'analysis.npz',times=times,rms=rms,onset=onset,normalized=normal)
    sections=[]
    for start in range(0,int(duration),5):
        region=(times>=start)&(times<start+5);v=rms[region]
        envelope=onset[(times>=max(0,start-3))&(times<min(duration,start+8))]
        env=envelope-envelope.mean()
        auto=np.correlate(env,env,mode='full')[len(env)-1:]
        pulse=[]
        lo=int(.25*rate/hop);hi=min(len(auto)-2,int(.9*rate/hop))
        candidates=[i for i in range(lo,hi) if auto[i]>auto[i-1] and auto[i]>=auto[i+1]]
        for i in sorted(candidates,key=lambda i:auto[i],reverse=True)[:3]:
            pulse.append([round(i*hop/rate,3),round(float(auto[i]/max(auto[0],1e-12)),3)])
        sections.append(dict(start=start,rms=round(float(v.mean()),5),peak=round(float(np.quantile(v,.95)),5),
            strongAttacks=sum(start<=e['time']<start+5 and e['strength']>=1 for e in events),pulse=pulse))
    (work/'sections.json').write_text(json.dumps(sections,indent=2)+'\n',encoding='utf-8')
    print(json.dumps(dict(duration=duration,attacks=len(events),audioSha256=result['sourceSha256'],sections=sections),indent=2))

if __name__=='__main__':
    parser=argparse.ArgumentParser();parser.add_argument('source',type=Path);parser.add_argument('--song',required=True)
    args=parser.parse_args();analyze(args.source,args.song)
