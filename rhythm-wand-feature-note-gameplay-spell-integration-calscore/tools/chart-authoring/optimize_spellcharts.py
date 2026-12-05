"""Build the authored, attack-aligned drafts. Requires NumPy and Pillow for the preview.

All times are measured attacks from the exact local audio (SHA-256 checked).
Run from any directory: python tools/chart-authoring/optimize_spellcharts.py
The musical section and gesture decisions below are authored, not a tempo detector.
"""
from pathlib import Path
from collections import Counter
import argparse, hashlib, json, math, uuid
import numpy as np

ROOT=Path(__file__).resolve().parents[2]
NOTES=ROOT/'Unity_Project_MusicGame/Assets/StreamingAssets/Notes'
WORK=ROOT/'local-backups/dense-chart-optimization'
SHAPES=['arc','ribbon','circle','eight','spiral']
LABELS={'arc':'弧线掠挥','ribbon':'S形折返','circle':'单圈回环','eight':'八字交织','spiral':'螺旋收束'}
SONGS={
 'hedwig':dict(file='practice-notes.json',title='海德薇主题曲 · 连环施法（中阶优化）',resource='hedwig-theme',
   sections=[
    (1.78,35.80,'主题启咒',False,4,.48), (36.85,79.10,'飞行练习',False,6,.39),
    (79.10,95.97,'第一高潮',True,3,.31), (96.17,118.90,'主题回应',False,4,.42),
    (121.27,149.56,'低回蓄势',False,4,.51), (150.31,192.50,'管弦齐奏',True,6,.31),
    (192.50,217.50,'旋律交锋',True,4,.34), (217.50,242.83,'环向连击',True,4,.32),
    (243.24,264.00,'加速交锋',True,4,.30), (264.00,287.08,'最终齐奏',True,4,.28),
    (288.10,298.60,'终章封印',False,2,.33)],
   phases=[(0,'calm'),(79.10,'climax'),(96.17,'calm'),(150.31,'climax'),(288.10,'calm')]),
 'harry':dict(file='harry-wondrous-world-advanced-draft.json',title='哈利的奇妙世界 · 流光咒舞（进阶优化）',resource='harry-wondrous-world',
   sections=[
    (1.70,19.25,'开场回环',False,3,.29), (19.77,54.50,'主题连咒',False,5,.265),
    (55.60,94.00,'旋律展开',False,6,.27), (94.60,124.65,'第一高潮',True,4,.22),
    (126.40,134.30,'间奏收势',False,1,.40), (135,156.80,'加密再现',False,3,.24),
    (157.40,178.18,'终高潮',True,3,.215), (180.40,193.39,'尾声回环',False,2,.30)],
   phases=[(0,'calm'),(94.35,'climax'),(125,'calm'),(157.20,'climax'),(179,'calm')]),
 'christmas':dict(file='christmas-at-hogwarts-medium-draft.json',title='霍格沃茨的圣诞节 · 烛光咒环（中阶草稿）',resource='christmas-at-hogwarts',
   sections=[
    (1.18,21.82,'节庆起舞',False,4,.43),
    (24.60,55.70,'烛光旋律',False,5,.58),
    (56.00,77.00,'轻声回环',False,3,.48),
    (77.50,93.00,'旋律渐起',False,3,.46),
    (93.70,106.30,'第一次齐奏',True,2,.29),
    (107.40,112.90,'短暂收势',False,1,.43),
    (113.15,119.38,'节庆强音',True,1,.275),
    (120.05,139.00,'余韵回落',False,3,.48),
    (140.00,159.00,'冬夜飘带',False,3,.62),
    (160.00,172.30,'烛光收束',False,2,.60)],
   phases=[(0,'calm'),(93.70,'climax'),(106.50,'calm'),(113.15,'climax'),(119.50,'calm')],
   minimumGap=.25,climaxMinimumGap=.215,attackThreshold=1.0,
   shapeOffset=1,shapeSequence=['arc','circle','ribbon','circle','arc','ribbon','eight','arc','circle','spiral'],
   fireCastPhrases=[4,11,21,25],notePrefix='ch',minimumGestureScale=.2)
}

def meta(file):
    target=Path(str(file)+'.meta')
    if not target.exists():target.write_text('fileFormatVersion: 2\nguid: '+uuid.uuid4().hex+'\n',encoding='utf-8')

def rhythm(start,end,count,mode):
    # Groups of audible subdivisions and longer beats leave occasional breathing space.
    weights=np.array([(1,1,2,1,1,1,2)[i%7] for i in range(count-1)],float)
    if not mode:weights[-1]=2.3
    return start+np.r_[0,np.cumsum(weights)]/weights.sum()*(end-start)

def select_attacks(events,start,end,count,climax,song):
    config=SONGS[song]
    minimum=config.get('climaxMinimumGap' if climax else 'minimumGap',.175 if song=='harry' else .22)
    threshold=config.get('attackThreshold',.78 if song=='harry' else 1.12 if end<36 else .88)
    attacks=[e for e in events if start<=e['time']<=end and e['strength']>=threshold]
    if len(attacks)<4:raise ValueError(f'Insufficient clear attacks in {song}: {start:.2f}..{end:.2f}')
    # Never invent subdivisions inside a sustained melody tone to meet a note quota.
    # Keep clear boundary accents, then select strong attacks with a playable minimum gap.
    chosen=[attacks[0],attacks[-1]]
    targets=rhythm(start,end,count,climax)
    def score(event):
        nearest=float(np.min(np.abs(targets-event['time'])))
        return min(2.8,event['strength'])-.1*nearest
    for event in sorted(attacks[1:-1],key=score,reverse=True):
        if len(chosen)>=count:break
        if all(abs(event['time']-other['time'])>=minimum for other in chosen):chosen.append(event)
    chosen.sort(key=lambda event:event['time'])
    if not climax and chosen[-1]['time']-chosen[-2]['time']<.28:chosen.pop(-2)
    return chosen

def smooth_polyline(points):
    p=np.asarray(points,float);out=[]
    extended=np.vstack([p[0],p,p[-1]])
    for i in range(1,len(extended)-2):
        p0,p1,p2,p3=extended[i-1:i+3]
        t=np.linspace(0,1,140,endpoint=False)[:,None]
        out.extend(.5*((2*p1)+(-p0+p2)*t+(2*p0-5*p1+4*p2-p3)*t*t+(-p0+3*p1-3*p2+p3)*t*t*t))
    return np.vstack([out,p[-1]])

def gesture(shape,count,index,song):
    u=np.linspace(0,1,2500)
    if shape=='arc':points=smooth_polyline([(0,0),(-.06,-.035),(-.115,.025),(-.07,.095),(0,0)])
    elif shape=='ribbon':points=smooth_polyline([(0,0),(-.07,-.1),(-.115,-.025),(.075,.025),(.09,.11),(.02,.12),(0,0)])
    elif shape=='circle':
        a=-math.pi/2+u*2*math.pi;points=np.c_[.08*np.cos(a),.105+.105*np.sin(a)]
    elif shape=='eight':points=np.c_[.075*np.sin(2*math.pi*u),.09*np.sin(4*math.pi*u)]
    else:
        r=.11*np.sin(math.pi*u);a=u*4*math.pi;points=np.c_[r*.7*np.cos(a),r*np.sin(a)]
    # Equidistant target centres yield overlapping links rather than lone corners.
    length=np.r_[0,np.cumsum(np.linalg.norm(np.diff(points,axis=0)*[16/9,1],axis=1))]
    points=np.c_[np.interp(np.linspace(0,length[-1],count),length,points[:,0]),
                 np.interp(np.linspace(0,length[-1],count),length,points[:,1])]
    wanted=(count-1)*(.048 if song=='hedwig' else .045)
    scale=np.clip(wanted/length[-1],SONGS[song].get('minimumGestureScale',.65),1.65)
    points*=scale
    # Vary handedness/direction in physical viewport coordinates, retaining a central finish.
    angle=(index%5-2)*math.pi/10
    physical=points*[16/9,1]
    rotation=np.array([[math.cos(angle),-math.sin(angle)],[math.sin(angle),math.cos(angle)]])
    points=(physical@rotation.T)/[16/9,1]
    if index%2:points[:,0]*=-1
    max_ratio=max(np.max(np.abs(points[:,0]))/.245,np.max(np.abs(points[:,1]))/.235,1)
    points=points/max_ratio+[.5,.5]
    points[0]=points[-1]=[.5,.5]
    return np.round(points,5)

def build(song,config):
    data=json.loads((Path(__file__).parent/'analysis'/f'{song}-attacks.json').read_text(encoding='utf-8'))
    audio=ROOT/f'Unity_Project_MusicGame/Assets/Resources/NoteMusic/{config["resource"]}.mp3'
    assert hashlib.sha256(audio.read_bytes()).hexdigest()==data['sourceSha256'],'Different audio recording: '+song
    color=lambda r,g,b:dict(r=r,g=g,b=b,a=1)
    chart=dict(title=config['title'],musicResource='NoteMusic/'+config['resource'],
        style=dict(targetColor=color(.79,.93,1),approachColor=color(.61,.52,1),hitColor=color(.29,.91,1),
                   missColor=color(.8,.3,.4),castColor=color(1,.85,.12),approachScale=1.7,lineWidth=1.4,feedbackSeconds=.28,showRunes=False),
        rules=dict(normalPerfectSeconds=.15,normalGreatSeconds=.25,normalWindowSeconds=.45,
                   castPerfectSeconds=.15,castGreatSeconds=.25,castWindowSeconds=.45,orderedHits=True,earlyHitLimitSeconds=.065),
        spellSections=[dict(startTime=t,phase=p) for t,p in config['phases']],notes=[])
    phrases=[];sections=[];serial=0
    for begin,end,label,climax,repeats,interval in config['sections']:
        edges=np.linspace(begin,end,repeats+1);first=len(chart['notes'])
        for part in range(repeats):
            serial+=1;start=float(edges[part]);finish=float(edges[part+1]-(.42 if part<repeats-1 else 0))
            if chart['notes']:start=max(start,chart['notes'][-1]['hitTime']+config.get('minimumGap',.175 if song=='harry' else .22))
            count=max(10,round((finish-start)/interval)+1)
            chosen=select_attacks(data['events'],start,finish,count,climax,song)
            shapes=config.get('shapeSequence',SHAPES)
            offset=config.get('shapeOffset',-1 if song=='hedwig' else 1)
            shape=shapes[(serial+offset)%len(shapes)]
            # Quiet Christmas phrases have fewer audible attacks. Use a short
            # arc rather than compressing a complex loop into a few corners.
            if song=='christmas' and len(chosen)<8:shape='arc'
            if begin>=288 and song=='hedwig':shape='spiral'
            positions=gesture(shape,len(chosen),serial,song)
            group=f'{song}-p{serial:02}'
            ids=[]
            for i,(attack,(x,y)) in enumerate(zip(chosen,positions)):
                cast=not climax and i==len(chosen)-1
                note=dict(id=f'{config.get("notePrefix",song[:2])}-{len(chart["notes"])+1:04}',appearTime=round(max(0,attack['time']-1.6),4),
                    hitTime=attack['time'],x=float(x),y=float(y),radius=.034,kind=int(cast),
                    phraseId=group)
                # Calm traces describe motion only. The closing Cast owns the
                # phrase's spell; climax targets each own an independent spell.
                if cast or climax:note['spell']='RuneBeam'
                chart['notes'].append(note);ids.append(note['id'])
            fire_phrase=serial in config['fireCastPhrases'] if 'fireCastPhrases' in config else (serial%4==0 or (song=='hedwig' and begin>=288 and part==repeats-1))
            if not climax and fire_phrase:
                chart['notes'][-1]['spell']='FireZone'
            phrases.append(dict(id=group,section=label,phase='climax' if climax else 'calm',gesture=shape,
                start=chosen[0]['time'],end=chosen[-1]['time'],noteIds=ids))
        sections.append(dict(title=label,start=begin,end=end,phase='climax' if climax else 'calm',count=len(chart['notes'])-first))
    # Fire zones last several seconds. Use them at strong accents, with enough time to read the next trajectory.
    last_fire=-100
    phases=config['phases']
    for note in chart['notes']:
        phase=next((p for t,p in reversed(phases) if t<=note['hitTime']),'calm')
        if note.get('spell')=='FireZone':last_fire=note['hitTime'];continue
        if phase!='climax' or note['hitTime']-last_fire<7.0:continue
        # The strongest measured accent in the next short musical cell wins.
        nearby=[e for e in data['events'] if note['hitTime']<=e['time']<note['hitTime']+1.15]
        strength=next(e['strength'] for e in data['events'] if e['time']==note['hitTime'])
        if nearby and strength>=1.12 and strength>=max(e['strength'] for e in nearby)*.92:
            note['spell']='FireZone';last_fire=note['hitTime']
    by_id={note['id']:note for note in chart['notes']}
    for phrase in phrases:
        members=[by_id[note_id] for note_id in phrase['noteIds']]
        if phrase['phase']=='calm':
            phrase.update(releaseMode='phrase-cast',releaseNoteId=members[-1]['id'],spell=members[-1]['spell'])
        else:
            phrase.update(releaseMode='per-note',spellCounts=dict(Counter(note['spell'] for note in members)))
    out=NOTES/config['file'];out.write_text(json.dumps(chart,ensure_ascii=False,indent=2)+'\n',encoding='utf-8');meta(out)
    design=dict(song=song,audioSha256=data['sourceSha256'],duration=data['duration'],sections=sections,phrases=phrases)
    destination=ROOT/'docs/chart-source'/f'{song}-continuous-spell-design.json';destination.parent.mkdir(parents=True,exist_ok=True)
    destination.write_text(json.dumps(design,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    return chart,design

def statistics(chart,design):
    notes=chart['notes'];diff=np.diff([n['hitTime'] for n in notes]);climax=0
    for n in notes:
        phase=next((s['phase'] for s in reversed(chart['spellSections']) if s['startTime']<=n['hitTime']),'calm')
        if phase=='climax':
            assert n['kind']==0
            climax+=1
        if n['kind']==1:assert(n['x'],n['y'])==(.5,.5)
        assert n.get('spell','RuneBeam') in ['RuneBeam','FireZone']
        assert 'beamTier' not in n
        if phase=='calm' and n['kind']==0:assert 'spell' not in n
        assert n['hitTime']+2+.28<design['duration']
    links=[]
    for a,b in zip(notes,notes[1:]):
        if a['phraseId']==b['phraseId']:
            links.append(math.hypot((a['x']-b['x'])*16/9,a['y']-b['y']))
    return dict(notes=len(notes),cast=sum(n['kind']==1 for n in notes),climax=climax,
        minInterval=float(diff.min()),medianInterval=float(np.median(diff)),
        averagePerSecond=len(notes)/design['duration'],overlappingLinks=sum(d<.068 for d in links),
        totalLinks=len(links),medianStep=float(np.median(links)),maxStep=max(links),
        castsBySpell=dict(Counter(n['spell'] for n in notes if n['kind']==1)),
        climaxBySpell=dict(Counter(n['spell'] for n in notes if next(s['phase'] for s in reversed(chart['spellSections']) if s['startTime']<=n['hitTime'])=='climax')))

def preview(all_charts):
    from PIL import Image,ImageDraw,ImageFont
    font_path='C:/Windows/Fonts/msyh.ttc'
    title=ImageFont.truetype(font_path,26);small=ImageFont.truetype(font_path,14)
    for song,(chart,design) in all_charts.items():
        height=180+math.ceil(len(design['phrases'])/5)*190
        im=Image.new('RGB',(1500,height),'#0e1323');d=ImageDraw.Draw(im)
        d.text((26,20),chart['title'],font=title,fill='#f6db99')
        stats=statistics(chart,design)
        d.text((26,64),f'{stats["notes"]} Note | {stats["cast"]} 中央点按 | {stats["climax"]} 高潮逐拍施法 | 重叠连接 {stats["overlappingLinks"]}/{stats["totalLinks"]}',font=small,fill='#bacadb')
        d.text((26,90),'浅蓝：轨迹 / 光束目标；橙点：火区；黄菱形：中央按键。光束质量由实际表现结算，谱面不指定。',font=small,fill='#bacadb')
        for index,p in enumerate(design['phrases']):
            x=26+(index%5)*295;y=143+(index//5)*190
            d.rectangle((x,y,x+280,y+176),outline='#4d455b')
            phase='逐拍' if p['phase']=='climax' else '蓄势→点按'
            d.text((x+7,y+5),f'{p["start"]:.1f}–{p["end"]:.1f}s  {phase}',font=small,fill='#f4d6a2')
            label=LABELS[p['gesture']]+(' · 火区收尾' if p.get('spell')=='FireZone' else '')
            d.text((x+7,y+25),label,font=small,fill='#bacadb')
            ns=[n for n in chart['notes'] if n['id'] in p['noteIds']]
            pts=[(x+12+n['x']*250,y+51+(1-n['y'])*154) for n in ns]
            d.line(pts,fill='#58708b',width=1)
            radius=.034*154
            for n,(px,py) in zip(ns,pts):
                c='#ff8d3d' if n.get('spell')=='FireZone' else '#b4e8ff'
                if n['kind']==1:d.polygon([(px,py-radius),(px+radius,py),(px,py+radius),(px-radius,py)],outline='#ffdf32',width=2)
                else:d.ellipse((px-radius,py-radius,px+radius,py+radius),outline=c)
        im.save(WORK/f'{song}-optimized-overview.png')

def main():
    parser=argparse.ArgumentParser();parser.add_argument('--song',choices=list(SONGS))
    args=parser.parse_args()
    WORK.mkdir(parents=True,exist_ok=True)
    charts={song:build(song,config) for song,config in SONGS.items() if args.song is None or song==args.song}
    results={song:statistics(*pair) for song,pair in charts.items()}
    (WORK/'statistics.json').write_text(json.dumps(results,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    print(json.dumps(results,ensure_ascii=False,indent=2))
    preview(charts)

if __name__=='__main__':main()
