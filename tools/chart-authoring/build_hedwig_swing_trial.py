"""Author a standalone 28.3s swing trial; leave all full charts untouched.

Uses the checked-in exact Hedwig audio and measured attack timestamps. Requires
FFmpeg, NumPy and Pillow (NumPy is required by the shared audio helper).
"""
from copy import deepcopy
import hashlib
import json
import math
from pathlib import Path
from statistics import median
import subprocess
import uuid

from analyze_audio import executable

ROOT=Path(__file__).resolve().parents[2]
START=70.5
END=98.8
RESOURCE='hedwig-wide-swing-trial'
CHART='hedwig-wide-swing-trial.json'
# These are individual authored poses, not samples of a fitted closed curve.
# Times remain measured musical attacks in the original recording.
PHRASES=[
 ('hw-calm-01','横扫接斜挑','calm','RuneBeam',[
  (73.129,.18,.35),(73.588,.39,.49),(74.1766,.62,.67),
  (74.456,.82,.58),(74.8352,.5,.5)]),
 ('hw-calm-02','右下起势、左上掠挥','calm','FireZone',[
  (75.4537,.76,.31),(76.0624,.60,.45),(76.3816,.37,.65),
  (77.0302,.19,.71),(77.4293,.34,.58),(78.2274,.5,.5)]),
 ('hw-high-01','跨屏斜挑、长扫','climax',None,[
  (79.1054,.16,.30),(79.5844,.27,.34),(79.9735,.39,.44),(80.3526,.52,.55),
  (80.6918,.63,.65),(81.1508,.74,.69),(81.4401,.84,.61)]),
 ('hw-high-02','长扫转快速横斩','climax',None,[
  (82.6973,.79,.34),(83.256,.66,.27),(83.7948,.51,.30),(84.1739,.36,.44),
  (84.593,.25,.60),(84.8125,.18,.70),(85.2515,.39,.67),(85.88,.70,.39)]),
 ('hw-high-03','上挑接跨区甩击','climax',None,[
  (86.4986,.81,.27),(86.8977,.61,.34),(87.4166,.40,.51),
  (87.9254,.17,.70),(88.564,.42,.66),(88.8732,.67,.43)]),
 ('hw-high-04','低位横扫、向上折返','climax',None,[
  (89.5218,.83,.29),(89.8909,.69,.34),(90.3599,.55,.47),(90.9386,.39,.65),
  (91.2678,.28,.71),(91.7467,.16,.61),(92.1558,.36,.34)]),
 ('hw-high-05','斜挑收势','climax',None,[
  (93.0537,.16,.27),(93.4728,.34,.46),(94.0515,.56,.67),
  (95.588,.78,.57),(95.9671,.64,.30)]),
]


def meta(path,audio=False):
    target=Path(str(path)+'.meta')
    if target.exists():return
    guid=uuid.uuid4().hex
    if audio:
        source=(ROOT/'Unity_Project_MusicGame/Assets/Resources/NoteMusic/hedwig-theme.mp3.meta').read_text()
        old=source.split('guid: ')[1].split()[0]
        target.write_text(source.replace(old,guid).replace('normalize: 1','normalize: 0'),encoding='utf-8')
    else:target.write_text('fileFormatVersion: 2\nguid: '+guid+'\n',encoding='utf-8')


def main():
    notes_root=ROOT/'Unity_Project_MusicGame/Assets/StreamingAssets/Notes'
    baseline=json.loads((notes_root/'practice-notes.json').read_text(encoding='utf-8'))
    source=ROOT/'Unity_Project_MusicGame/Assets/Resources/NoteMusic/hedwig-theme.mp3'
    measured=json.loads((Path(__file__).parent/'analysis/hedwig-attacks.json').read_text())
    assert hashlib.sha256(source.read_bytes()).hexdigest()==measured['sourceSha256']
    attacks={e['time'] for e in measured['events']}
    chart=deepcopy(baseline)
    # Keep the comparison chart's original positions, timing and milestone.
    chart['style']['positionSpread']=1.
    chart['rules'].pop('normalHitFromAppearance',None)
    chart['rules'].update(orderedHits=True,earlyHitLimitSeconds=.065)
    chart['boss']['damagedScoreRatio']=.7
    chart.update(title='海德薇 · 大幅挥动测试（28秒）',musicResource='NoteMusic/'+RESOURCE,
                 spellSections=[dict(startTime=0,phase='calm'),dict(startTime=8.6,phase='climax'),
                                dict(startTime=25.67,phase='calm')],notes=[])
    design=dict(song='hedwig-wide-swing',audioSourceSha256=measured['sourceSha256'],
                sourceStart=START,sourceEnd=END,duration=END-START,phrases=[])
    fire_accents={82.6973,90.3599}
    for identity,label,phase,spell,poses in PHRASES:
        ids=[]
        for i,(time,x,y) in enumerate(poses):
            assert time in attacks
            cast=phase=='calm' and i==len(poses)-1
            hit=round(time-START,4)
            note=dict(id='hw-'+str(len(chart['notes'])+1).zfill(3),phraseId=identity,
                      appearTime=round(max(0,hit-1.2),4),hitTime=hit,x=x,y=y,
                      radius=.034,kind=int(cast))
            if cast:note['spell']=spell
            elif phase=='climax':note['spell']='FireZone' if time in fire_accents else 'RuneBeam'
            chart['notes'].append(note);ids.append(note['id'])
        design['phrases'].append(dict(id=identity,label=label,phase=phase,noteIds=ids,
                                     start=round(poses[0][0]-START,4),end=round(poses[-1][0]-START,4)))
    output=notes_root/CHART
    output.write_text(json.dumps(chart,ensure_ascii=False,indent=2)+'\n',encoding='utf-8');meta(output)
    audio=source.parent/(RESOURCE+'.ogg')
    # Crop decoded samples, then encode once. Short fades avoid abrupt cut edges.
    subprocess.run([executable('ffmpeg'),'-v','error','-y','-i',str(source),'-af',
        f'atrim=start={START}:end={END},asetpts=PTS-STARTPTS,afade=t=in:d=0.06,afade=t=out:st={END-START-.45}:d=0.45',
        '-c:a','libvorbis','-q:a','6',str(audio)],check=True)
    meta(audio,True)
    # Reuse the same short asset for browser preview without a second encode.
    (ROOT/'browser/web/desktop/music'/audio.name).write_bytes(audio.read_bytes())
    design['audioSha256']=hashlib.sha256(audio.read_bytes()).hexdigest()
    def speed(a,b):
        return math.hypot((a['x']-b['x'])*16/9,a['y']-b['y'])/(b['hitTime']-a['hitTime'])
    old=[speed(a,b) for a,b in zip(baseline['notes'],baseline['notes'][1:])
         if START<=a['hitTime']<b['hitTime']<=END and a['phraseId']==b['phraseId']]
    new=[speed(a,b) for a,b in zip(chart['notes'],chart['notes'][1:])]
    design['statistics']=dict(notes=len(chart['notes']),casts=sum(n['kind']==1 for n in chart['notes']),
        climax=sum(len(p[4]) for p in PHRASES if p[2]=='climax'),
        medianCentreSpeed=median(new),baselineExcerptMedianSpeed=median(old),speedRatio=median(new)/median(old),
        maxCentreSpeed=max(new),uniquePositions=len({(n['x'],n['y']) for n in chart['notes']}))
    destination=ROOT/'docs/chart-source/hedwig-wide-swing-trial.design.json'
    destination.write_text(json.dumps(design,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    print(json.dumps(design['statistics'],indent=2))
    make_preview(chart,design)


def make_preview(chart,design):
    from PIL import Image,ImageDraw,ImageFont
    image=Image.new('RGB',(1440,960),'#101726');draw=ImageDraw.Draw(image)
    font=ImageFont.truetype('C:/Windows/Fonts/msyh.ttc',22)
    small=ImageFont.truetype('C:/Windows/Fonts/msyh.ttc',15)
    draw.text((24,15),chart['title']+' · 关键落点，不限制中间挥动路线',font=font,fill='#f8dea1')
    stats=design['statistics']
    draw.text((24,51),f"{stats['notes']} Note / {stats['casts']} 中央点按 / {stats['climax']} 高潮目标；原曲 1:10.5–1:38.8",font=small,fill='#b6cadd')
    for i,p in enumerate(design['phrases']):
        x=20+(i%3)*475;y=94+(i//3)*282
        draw.rectangle((x,y,x+455,y+263),outline='#48566a')
        draw.text((x+10,y+8),f"{p['start']:.1f}–{p['end']:.1f}s  {p['label']}",font=small,fill='#efc88b')
        draw.text((x+10,y+31),'中央点按收尾' if p['phase']=='calm' else '逐 Note 施法',font=small,fill='#b6cadd')
        ns=[n for n in chart['notes'] if n['id'] in p['noteIds']]
        points=[(x+15+n['x']*425,y+58+(1-n['y'])*195) for n in ns]
        draw.line(points,fill='#53677d',width=2)
        for k,(n,(px,py)) in enumerate(zip(ns,points)):
            color='#ffb5e6' if n['kind'] else '#ff914f' if n.get('spell')=='FireZone' else '#b5e6ff'
            r=n['radius']*chart['style'].get('radiusScale',1)*195
            draw.ellipse((px-r,py-r,px+r,py+r),outline=color,width=2)
            draw.text((px-4,py-9),str(k+1),font=small,fill=color)
    work=ROOT/'local-backups/hedwig-wide-swing';work.mkdir(parents=True,exist_ok=True)
    image.save(work/'overview.png')


if __name__=='__main__':main()
