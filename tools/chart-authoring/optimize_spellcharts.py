"""Build the authored, attack-aligned drafts. Requires NumPy and Pillow for the preview.

All times are measured attacks from the exact local audio (SHA-256 checked).
Run from any directory: python tools/chart-authoring/optimize_spellcharts.py
The musical section and gesture decisions below are authored, not a tempo detector.
"""
from pathlib import Path
from collections import Counter
import argparse, hashlib, json, math, uuid
import numpy as np
STROKE_PATTERNS = [
    ('hw-calm-01', '横扫接斜挑', [(0.18, 0.35), (0.39, 0.49), (0.62, 0.67), (0.82, 0.58), (0.5, 0.5)]),
    ('hw-calm-02', '右下起势、左上掠挥', [(0.76, 0.31), (0.6, 0.45), (0.37, 0.65), (0.19, 0.71), (0.34, 0.58), (0.5, 0.5)]),
    ('hw-high-01', '跨屏斜挑、长扫', [(0.16, 0.3), (0.27, 0.34), (0.39, 0.44), (0.52, 0.55), (0.63, 0.65), (0.74, 0.69), (0.84, 0.61)]),
    ('hw-high-02', '长扫转快速横斩', [(0.79, 0.34), (0.66, 0.27), (0.51, 0.3), (0.36, 0.44), (0.25, 0.6), (0.18, 0.7), (0.39, 0.67), (0.7, 0.39)]),
    ('hw-high-03', '上挑接跨区甩击', [(0.81, 0.27), (0.61, 0.34), (0.4, 0.51), (0.17, 0.7), (0.42, 0.66), (0.67, 0.43)]),
    ('hw-high-04', '低位横扫、向上折返', [(0.83, 0.29), (0.69, 0.34), (0.55, 0.47), (0.39, 0.65), (0.28, 0.71), (0.16, 0.61), (0.36, 0.34)]),
    ('hw-high-05', '斜挑收势', [(0.16, 0.27), (0.34, 0.46), (0.56, 0.67), (0.78, 0.57), (0.64, 0.3)]),
]

ROOT=Path(__file__).resolve().parents[2]
NOTES=ROOT/'Unity_Project_MusicGame/Assets/StreamingAssets/Notes'
WORK=ROOT/'local-backups/dense-chart-optimization'
SHAPES=['sweep','ribbon','chevron','arc','zigzag','hook','stair','wave']
LABELS={'sweep':'斜向长扫','ribbon':'S形穿行','chevron':'V形折返','arc':'开放大弧',
        'zigzag':'跨区折线','hook':'钩形收势','stair':'阶梯斜切','wave':'波浪横扫'}
MOTION={
 'hedwig':dict(cadence=.85,minimum=.19,climaxMinimum=.18,step=.087,jump=.31,speed=1.45),
 'harry':dict(cadence=.86,minimum=.15,climaxMinimum=.15,step=.096,jump=.35,speed=1.65),
 'christmas':dict(cadence=.88,minimum=.215,climaxMinimum=.19,step=.083,jump=.28,speed=1.25),
}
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
   attackThreshold=1.0,
   shapeOffset=1,shapeSequence=['sweep','arc','ribbon','chevron','wave','hook','stair','ribbon'],
   fireCastPhrases=[4,11,21,25],notePrefix='ch')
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
    minimum=MOTION[song]['climaxMinimum' if climax else 'minimum']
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

def gesture(shape,chosen,index,song,climax,previous):
    """Open, wide strokes, sampled by distance with accent-aligned skipped spans.

    Work in single-player short-side units. Only the calm Cast must be central;
    climax phrases can finish away from centre and lead into the next stroke.
    """
    controls={
      'sweep':[(-1,-.65),(-.4,-.2),(.25,.25),(1,.65)],
      'ribbon':[(-1,-.65),(-.55,-.85),(-.1,-.25),(.1,.25),(.55,.85),(1,.65)],
      'chevron':[(-1,.7),(-.25,-.8),(1,.6)],
      'arc':[(-1,-.65),(-.7,.35),(0,.85),(.7,.35),(1,-.65)],
      'zigzag':[(-1,.75),(.75,.6),(-.75,-.55),(1,-.75)],
      'hook':[(-1,-.7),(-.2,-.6),(.85,.1),(.7,.8),(.05,.65)],
      'stair':[(-1,-.7),(-.55,-.1),(.1,-.1),(.45,.65),(1,.7)],
      'wave':[(-1,0),(-.65,.75),(-.05,0),(.6,-.75),(1,.1)],
    }
    profile=MOTION[song];count=len(chosen)
    times=np.array([event['time'] for event in chosen]);gaps=np.diff(times)
    step=profile['step']+(.007 if climax else 0)
    weights=step*np.clip((gaps/.32)**.32,.85,1.25)
    # Leave space before the closing click, and never chain two abrupt jumps.
    jump_count=max(1,count//7) if climax else (0 if index%3==0 else max(1,count//14))
    if song=='christmas' and not climax and index%2:jump_count=0
    candidates=[i for i in range(2,count-3) if .21<=gaps[i]<=.60]
    jumps=[]
    for target in np.linspace(2,count-4,jump_count+2)[1:-1]:
        options=[i for i in candidates if all(abs(i-other)>=4 for other in jumps)]
        if not options:continue
        edge=max(options,key=lambda i:min(chosen[i+1]['strength'],3)-.5*abs(i-target))
        jumps.append(edge)
        weights[edge]=min(profile['jump']*(1.08 if climax else 1),gaps[edge]*profile['speed']*.9)
    stroke=np.asarray(controls[shape],float)*[16/9*.28,.255]
    stroke_length=np.linalg.norm(np.diff(smooth_polyline(stroke),axis=0),axis=1).sum()
    # More notes buy additional travelling strokes, not more dots packed into
    # the same little shape. Alternate direction/height for a wide zigging route.
    repeats=max(1,min(4,round(weights.sum()/stroke_length)))
    strokes=[]
    for repeat in range(repeats):
        part=stroke.copy() if repeat%2==0 else stroke[::-1].copy()
        part[:,1]*=1 if repeat%2==0 else -1
        strokes.extend(part)
    base=np.asarray(strokes)
    angle=((index%5)-2)*math.pi/18
    rotation=np.array([[math.cos(angle),-math.sin(angle)],[math.sin(angle),math.cos(angle)]])
    base=base@rotation.T
    if index%2:base[:,0]*=-1
    if index%4>=2:base[:,1]*=-1
    if not climax:base=np.vstack([base,[0,0]])
    dense=smooth_polyline(base)
    length=np.r_[0,np.cumsum(np.linalg.norm(np.diff(dense,axis=0),axis=1))]
    # Grow sparse phrases enough to leave the centre, without making dense ones
    # overshoot the playable view. Never shrink a whole phrase to a tiny loop.
    scale=weights.sum()/length[-1]
    coverage=max(np.ptp(dense[:,0])/(16/9),np.ptp(dense[:,1]))
    scale=max(scale,(.38 if count<9 else .44)/coverage)
    dense*=scale
    fit=max(np.max(np.abs(dense[:,0]))/(16/9*.32),np.max(np.abs(dense[:,1]))/.30,1)
    dense/=fit
    length=np.r_[0,np.cumsum(np.linalg.norm(np.diff(dense,axis=0),axis=1))]
    distances=np.r_[0,np.cumsum(weights)]/weights.sum()*length[-1]
    points=np.c_[np.interp(distances,length,dense[:,0]),np.interp(distances,length,dense[:,1])]
    if not climax:points[-1]=0
    if previous is not None:
        old=(np.array([previous['x'],previous['y']])-.5)*[16/9,1]
        dt=times[0]-previous['hitTime'];delta=points[0]-old
        allowed=min(.55,dt*profile['speed']*.8)
        if np.linalg.norm(delta)>allowed:
            # Ease the beginning of the new stroke, not just its first target.
            shift=old+delta*allowed/np.linalg.norm(delta)-points[0]
            for i in range(min(4,count-1)):
                points[i]+=shift*(1-i/min(4,count-1))
    # Both viewport shapes must support the stroke. Limit centre-to-centre speed,
    # including the final return, and keep the final Cast exactly at the centre.
    for _ in range(5):
        for i in range(count-2,-1,-1):
            delta=points[i]-points[i+1];distance=np.linalg.norm(delta)
            limit=gaps[i]*profile['speed']
            if distance>limit:points[i]=points[i+1]+delta*limit/distance
    # A skipped span must not land on a sharp turnaround followed immediately
    # by another fast beat. Cut that corner along its timed chord instead.
    for _ in range(2):
        for i in range(1,count-1):
            u=points[i]-points[i-1];v=points[i+1]-points[i]
            du=np.linalg.norm(u);dv=np.linalg.norm(v)
            cosine=float(u@v)/max(du*dv,1e-9)
            if max(du,dv)>=.20 and cosine<-.5 and min(gaps[i-1:i+1])<.30:
                fraction=gaps[i-1]/(gaps[i-1]+gaps[i])
                points[i]=points[i-1]+(points[i+1]-points[i-1])*fraction
    points=points/[16/9,1]+.5
    points=np.round(points,5)
    links=[]
    for i in range(count-1):
        distance=float(np.linalg.norm((points[i+1]-points[i])*[16/9,1]))
        links.append(dict(index=i,mode='jump' if distance>=.20 else 'trace',
                          distance=round(distance,5),seconds=round(float(gaps[i]),4),
                          speed=round(distance/float(gaps[i]),5)))
    return points,links


def sparse_notes(notes, strengths, spacing):
    """Keep phrase endpoints and spell accents. Fit remaining notes to the music."""
    required = [note for i, note in enumerate(notes)
                if i in (0, len(notes)-1) or note.get('spell') == 'FireZone']
    selected = list(required)
    # Once settling on the endpoints, fill each large gap near its middle.
    # This avoids a greedy pass accidentally leaving most notes at one end.
    for left, right in zip(required, required[1:]):
        start, end = left['hitTime'], right['hitTime']
        candidates = [note for note in notes if start < note['hitTime'] < end]
        slots = int((end-start)/spacing)
        for target in np.linspace(start, end, slots+1)[1:-1]:
            available = [note for note in candidates if all(
                abs(note['hitTime']-other['hitTime']) >= spacing*.82 for other in selected)]
            if available:
                best = min(available, key=lambda n: abs(n['hitTime']-target)
                           - .045*min(strengths[n['hitTime']], 3))
                selected.append(best)
    # Every calm spell still has at least one ordinary note before the Cast.
    return sorted(selected, key=lambda note: note['hitTime'])


def continuous_phrases(calm, quota=.20):
    """Choose whole phrases with a note-count quota across the calm material."""
    # Keyed by retained dense ordinary notes / added ordinary notes. Break ties
    # using evenly spaced phrase preferences so chains are spread through a song.
    picks = {(0, 0): (0., ())}
    sparse_total = sum(len(sparse)-1 for _, _, sparse in calm)
    for index, (phrase, full, sparse) in enumerate(calm):
        count = len(full)-1
        extra = len(full)-len(sparse)
        preference = math.cos(2*math.pi*((index+.5)/4.5))
        for (dense, added), (value, ids) in list(picks.items()):
            key = dense+count, added+extra
            new_value = value+preference
            if key not in picks or new_value > picks[key][0]:
                picks[key] = new_value, (*ids, phrase['id'])
    best = min(picks, key=lambda key: (abs(key[0]/(sparse_total+key[1])-quota), -picks[key][0]))
    return set(picks[best][1])


def wide_positions(notes, preferred, continuous, spread, radius, seed, pace):
    """Select separated landing points near trial poses, with time for each swing."""
    rng = np.random.default_rng(seed)
    field = np.stack(np.meshgrid(np.linspace(.16,.84,23), np.linspace(.25,.73,17)), axis=-1).reshape(-1,2)
    aspect = np.array([16/9,1])
    split = np.array([1,9/8])
    costs = np.zeros(1)
    previous = np.array([preferred[0]])
    incoming = np.zeros((1,2))
    layers = []
    for i, (note, goal) in enumerate(zip(notes, preferred)):
        is_trace = continuous[i]
        if note['kind'] == 1:
            points = np.array([[.5,.5]])
        elif is_trace:
            points = np.array([goal])
        else:
            points = np.vstack([field+rng.uniform(-.011,.011,field.shape), goal])
        point_cost = 5*np.linalg.norm((points-goal)*aspect, axis=1)**2
        if i == 0:
            next_cost = point_cost
            parent = np.zeros(len(points),dtype=int)
        else:
            dt = note['hitTime']-notes[i-1]['hitTime']
            displacement = (points[None,:,:]-previous[:,None,:])*spread
            velocity = displacement*aspect/dt
            speed = np.linalg.norm(velocity,axis=2)
            split_distance = np.linalg.norm(displacement*split,axis=2)
            allowed = speed <= 1.86
            if not (is_trace or continuous[i-1]):
                # Non-overlap at main's 100% size in both standard views.
                allowed &= np.minimum(split_distance,speed*dt) >= 2*radius+.008
            if is_trace or continuous[i-1]:
                motion_cost = .15*speed**2
            else:
                desired = min(pace, .89/dt)
                motion_cost = .48*(speed-desired)**2
            # A large jump rarely feels good when immediately followed by a
            # sharp reverse. Let the positions open up again after a rest.
            if i >= 2 and dt < .52 and notes[i-1]['hitTime']-notes[i-2]['hitTime'] < .44:
                cosine = np.einsum('pk,pqk->pq',incoming,velocity)/np.maximum(
                    np.linalg.norm(incoming,axis=1)[:,None]*speed,1e-8)
                motion_cost += .8*np.maximum(-cosine-.25,0)*np.minimum(speed,1)
            values = np.where(allowed,costs[:,None]+point_cost+motion_cost,np.inf)
            parent = np.argmin(values,axis=0)
            next_cost = values[parent,np.arange(len(points))]
        if not np.isfinite(next_cost).any():
            raise ValueError(f"No reachable separated landing point for {note['id']} at {note['hitTime']}")
        kept = np.argsort(next_cost,kind='stable')[:64]
        kept = kept[np.isfinite(next_cost[kept])]
        layers.append((points[kept],parent[kept]))
        if i:
            incoming = velocity[parent[kept],kept]
        else:
            incoming = np.zeros((len(kept),2))
        previous,costs = points[kept],next_cost[kept]

    index = 0
    result = []
    for points, parents in reversed(layers):
        result.append(points[index])
        index = parents[index]
    return np.round(result[::-1],5)


def arrange_wide_swings(song, chart, phrases, sections, events):
    strengths = {event['time']:event['strength'] for event in events}
    spacing, pace, seed = {
        'hedwig':(.40,.84,51), 'harry':(.36,.98,52), 'christmas':(.44,.76,53)
    }[song]
    by_id = {note['id']:note for note in chart['notes']}
    arrangements = []
    for phrase in phrases:
        full = [by_id[identity] for identity in phrase['noteIds']]
        sparse = sparse_notes(full,strengths,spacing)
        arrangements.append((phrase,full,sparse))
    calm = [item for item in arrangements if item[0]['phase']=='calm']
    chains = continuous_phrases(calm)

    notes, preferred, trace_flags = [], [], []
    rng = np.random.default_rng(seed)
    for index, (phrase, full, sparse) in enumerate(arrangements):
        trace = phrase['id'] in chains
        selected = full if trace else sparse
        pattern, label, poses = STROKE_PATTERNS[index % len(STROKE_PATTERNS)]
        if trace:
            goals = [(note['x'],note['y']) for note in selected]
        else:
            ordinary = len(selected)-(phrase['phase']=='calm')
            controls = np.array(poses)
            if pattern.startswith('hw-calm'):
                controls = controls[:-1]  # The Cast is added at the real phrase end.
            # Sample the broad motion patterns at the sparser musical accents.
            # Repeat as a mirrored return stroke for longer phrases.
            strokes = [controls, controls[::-1]*[1,-1]+[0,1]]
            blocks = max(1,round(ordinary/6))
            cells = np.array_split(np.arange(ordinary),blocks)
            goals = []
            for j, cell in enumerate(cells):
                path = strokes[j % 2].copy()
                if index%2: path[:,0] = 1-path[:,0]
                if index%4 in (1,2): path[:,1] = 1-path[:,1]
                path += rng.uniform(-.045,.045,(1,2))
                times = [selected[k]['hitTime'] for k in cell]
                progress = np.linspace(0,1,len(cell)) if len(cell)==1 else (
                    (np.asarray(times)-times[0])/(times[-1]-times[0]))
                goal = np.column_stack([np.interp(progress,np.linspace(0,1,len(path)),col)
                                        for col in path.T])
                goals.extend(np.clip(goal,[.15,.235],[.85,.755]))
            if ordinary < len(selected):
                goals.append([.5,.5])
            phrase.update(gesture=pattern,gestureLabel=label)
        phrase.update(distribution='continuous' if trace else 'key-poses',
                      noteIds=[note['id'] for note in selected],
                      start=selected[0]['hitTime'],end=selected[-1]['hitTime'])
        notes.extend(selected)
        preferred.extend(goals)
        trace_flags.extend([trace]*len(selected))

    spread=chart['style']['positionSpread']
    positions=wide_positions(notes,preferred,trace_flags,spread,.034*chart['style']['radiusScale'],seed,pace)
    for note, (x,y) in zip(notes,positions):
        note.update(x=float(x),y=float(y),appearTime=round(max(0,note['hitTime']-.6),4))
    chart['notes']=notes
    for phrase in phrases:
        members=[by_id[identity] for identity in phrase['noteIds']]
        points=np.array([(n['x'],n['y']) for n in members])
        phrase['coverage']=dict(width=round(float(np.ptp(points[:,0])),4),
                                height=round(float(np.ptp(points[:,1])),4))
        phrase['links']=[]
        for a,b in zip(members,members[1:]):
            distance=math.hypot((b['x']-a['x'])*16/9,b['y']-a['y'])
            gap=b['hitTime']-a['hitTime']
            phrase['links'].append(dict(fromNoteId=a['id'],toNoteId=b['id'],
                mode='trace' if phrase['distribution']=='continuous' else 'key-poses',
                distance=round(distance,5),seconds=round(gap,4),speed=round(distance/gap,5)))
    for section in sections:
        section['count']=sum(len(p['noteIds']) for p in phrases if p['section']==section['title'])

def build(song,config):
    data=json.loads((Path(__file__).parent/'analysis'/f'{song}-attacks.json').read_text(encoding='utf-8'))
    audio=ROOT/f'Unity_Project_MusicGame/Assets/Resources/NoteMusic/{config["resource"]}.mp3'
    assert hashlib.sha256(audio.read_bytes()).hexdigest()==data['sourceSha256'],'Different audio recording: '+song
    color=lambda r,g,b:dict(r=r,g=g,b=b,a=1)
    chart=dict(title=config['title'],musicResource='NoteMusic/'+config['resource'],
        style=dict(targetColor=color(.95,.77,.38),approachColor=color(.67,.49,1),hitColor=color(.29,.91,1),
                   missColor=color(.78,.32,.43),castColor=color(.95,.55,.91),radiusScale=2.0,positionSpread=1.10,
                   approachScale=1.825,lineWidth=1.1,feedbackSeconds=.35,showRunes=True),
        rules=dict(normalPerfectSeconds=.15,normalGreatSeconds=.25,normalWindowSeconds=.45,
                   castPerfectSeconds=.15,castGreatSeconds=.25,castWindowSeconds=.45,normalHitFromAppearance=True),
        spellSections=[dict(startTime=t,phase=p) for t,p in config['phases']],
        boss=dict(damagedScoreRatio=.30),notes=[])
    phrases=[];sections=[];serial=0
    for begin,end,label,climax,repeats,interval in config['sections']:
        edges=np.linspace(begin,end,repeats+1);first=len(chart['notes'])
        for part in range(repeats):
            serial+=1;start=float(edges[part]);finish=float(edges[part+1]-(.42 if part<repeats-1 else 0))
            if chart['notes']:start=max(start,chart['notes'][-1]['hitTime']+MOTION[song]['climaxMinimum' if climax else 'minimum'])
            count=max(10,round((finish-start)/(interval*MOTION[song]['cadence']))+1)
            chosen=select_attacks(data['events'],start,finish,count,climax,song)
            shapes=config.get('shapeSequence',SHAPES)
            offset=config.get('shapeOffset',-1 if song=='hedwig' else 1)
            shape=shapes[(serial+offset)%len(shapes)]
            # Sparse phrases use a broad direct stroke; long streams have room
            # for more bends. No closed circles or spirals are used this pass.
            if len(chosen)<10:shape='sweep'
            elif len(chosen)<15 and shape=='zigzag':shape='chevron'
            positions,links=gesture(shape,chosen,serial,song,climax,chart['notes'][-1] if chart['notes'] else None)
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
                start=chosen[0]['time'],end=chosen[-1]['time'],noteIds=ids,
                coverage=dict(width=round(float(np.ptp(positions[:,0])),4),height=round(float(np.ptp(positions[:,1])),4)),
                links=[dict(fromNoteId=ids[link['index']],toNoteId=ids[link['index']+1],
                            **{k:v for k,v in link.items() if k!='index'}) for link in links]))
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
    arrange_wide_swings(song,chart,phrases,sections,data['events'])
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
    links=[link['distance'] for phrase in design['phrases'] for link in phrase['links']]
    calm_ordinary=len(notes)-climax-sum(n['kind']==1 for n in notes)
    calm_continuous=sum(len(p['noteIds'])-1 for p in design['phrases'] if p['distribution']=='continuous')
    return dict(notes=len(notes),cast=sum(n['kind']==1 for n in notes),climax=climax,
        minInterval=float(diff.min()),medianInterval=float(np.median(diff)),
        averagePerSecond=len(notes)/design['duration'],calmContinuous=calm_continuous,calmOrdinary=calm_ordinary,
        totalLinks=len(links),medianStep=float(np.median(links)),maxStep=max(links),
        gestureCounts=dict(Counter(p['gesture'] for p in design['phrases'])),
        medianCoverage=float(np.median([max(p['coverage'].values()) for p in design['phrases']])),
        movementByPhase={phase:dict(
            landingPointMedianSpeed=round(1.10*float(np.median([link['speed'] for p in design['phrases']
                if p['phase']==phase and p['distribution']=='key-poses' for link in p['links']])),4))
            for phase in ('calm','climax')},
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
        d.text((26,64),f'{stats["notes"]} 个音符 | {stats["cast"]} 中央点按 | {stats["climax"]} 高潮独立落点 | 平静段连续 {stats["calmContinuous"]}/{stats["calmOrdinary"]}',font=small,fill='#bacadb')
        d.text((26,90),'浅蓝：挥动落点；橙色：火区；粉菱形：中央按键。线条标记顺序，半径对应游戏 100% 大小。',font=small,fill='#bacadb')
        for index,p in enumerate(design['phrases']):
            x=26+(index%5)*295;y=143+(index//5)*190
            d.rectangle((x,y,x+280,y+176),outline='#4d455b')
            phase='逐拍' if p['phase']=='climax' else '蓄势→点按'
            d.text((x+7,y+5),f'{p["start"]:.1f}–{p["end"]:.1f}s  {phase}',font=small,fill='#f4d6a2')
            label=p.get('gestureLabel',LABELS.get(p['gesture'],p['gesture']))
            label+=' · 连续' if p['distribution']=='continuous' else ' · 独立落点'
            d.text((x+7,y+25),label,font=small,fill='#bacadb')
            ns=[n for n in chart['notes'] if n['id'] in p['noteIds']]
            radius=.034*chart['style']['radiusScale']
            spread=chart['style']['positionSpread']
            pts=[(x+12+(.5+(n['x']-.5)*spread)*250,
                  y+49+(1-max(.155+radius,.5+(n['y']-.5)*spread))*135) for n in ns]
            d.line(pts,fill='#58708b',width=1)
            radius*=135
            for n,(px,py) in zip(ns,pts):
                c='#ff8d3d' if n.get('spell')=='FireZone' else '#b4e8ff'
                if n['kind']==1:d.polygon([(px,py-radius),(px+radius,py),(px,py+radius),(px-radius,py)],outline='#f28ce8',width=2)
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
