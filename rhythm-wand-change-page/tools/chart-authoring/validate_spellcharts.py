"""Validate production chart/authoring boundaries without implementing the scoring algorithm.

Uses only the Python standard library. Run: python tools/chart-authoring/validate_spellcharts.py
"""
from collections import Counter
from pathlib import Path
import hashlib
import json
import math
from statistics import median

ROOT = Path(__file__).resolve().parents[2]
CHARTS = (
    ('hedwig', 'practice-notes.json'),
    ('harry', 'harry-wondrous-world-advanced-draft.json'),
    ('christmas', 'christmas-at-hogwarts-medium-draft.json'),
)


def require(value, message):
    if not value:
        raise ValueError(message)


def phase_at(sections, time):
    return next(((i, s['phase']) for i, s in reversed(list(enumerate(sections)))
                 if s['startTime'] <= time), (-1, 'calm'))


def validate(song, filename):
    path = ROOT / 'Unity_Project_MusicGame/Assets/StreamingAssets/Notes' / filename
    chart = json.loads(path.read_text(encoding='utf-8-sig'))
    design = json.loads((ROOT / 'docs/chart-source' / f'{song}-continuous-spell-design.json').read_text(encoding='utf-8'))
    analysis = json.loads((Path(__file__).parent / 'analysis' / f'{song}-attacks.json').read_text(encoding='utf-8'))
    notes = chart['notes']
    sections = chart['spellSections']
    require(chart.get('boss', {}).get('damagedScoreRatio') == .30, song + ': expected a 30% full-score Boss milestone')
    require(bool(notes) and bool(sections), f'{song}: empty notes/sections')
    require(sections[0]['startTime'] == 0, f'{song}: explicit opening phase required')
    require(all(s['phase'] in ('calm', 'climax') for s in sections), f'{song}: unknown phase')
    require(all(a['startTime'] < b['startTime'] for a, b in zip(sections, sections[1:])), f'{song}: phase order')
    require(all(a['hitTime'] < b['hitTime'] for a, b in zip(notes, notes[1:])), f'{song}: strict beat order')
    require(len({n['id'] for n in notes}) == len(notes), f'{song}: duplicate note IDs')
    require(chart['rules'].get('normalHitFromAppearance') is True,
            f'{song}: ordinary notes must accept first contact from appearance')
    require(chart['style']['radiusScale']==2 and all(n['radius']==.034 for n in notes),
            song+': use the main branch size at 100%')
    spread=chart['style']['positionSpread']

    measured_times = {event['time'] for event in analysis['events']}
    groups = {}
    closed_groups = set()
    previous = None
    totals = Counter()
    for note in notes:
        identity = f'{song}/{note["id"]}'
        group = note.get('phraseId')
        require(bool(group), identity + ': missing phraseId')
        if group != previous:
            if previous is not None:
                closed_groups.add(previous)
            require(group not in closed_groups, identity + ': non-contiguous phrase')
            previous = group
        groups.setdefault(group, []).append(note)
        require(note.get('action', 0) == 0, identity + ': phase override not permitted')
        require(not any(key in note for key in ('beamTier', 'difficulty', 'scoreMultiplier', 'qualityRatio')),
                identity + ': chart must not prescribe score/quality')
        require(note['kind'] in (0, 1), identity + ': unknown kind')
        require(.14 <= note['x'] <= .86 and .15 <= note['y'] <= .85, identity + ': playable viewport margin')
        require(note['appearTime'] >= 0 and .1 <= note['hitTime'] - note['appearTime'] <= 30,
                identity + ': approach timing')
        require(note['hitTime'] in measured_times, identity + ': beat changed from measured onset')
        require(note['hitTime'] + 2 + chart['style']['feedbackSeconds'] < analysis['duration'],
                identity + ': insufficient scoring/feedback tail')
        _, phase = phase_at(sections, note['hitTime'])
        if phase == 'calm' and note['kind'] == 0:
            require('spell' not in note, identity + ': calm traces must leave release type to closing Cast')
            totals['calmTrace'] += 1
        else:
            require(note.get('spell') in ('RuneBeam', 'FireZone'), identity + ': unsupported/missing release spell')
            if phase == 'climax':
                require(note['kind'] == 0, identity + ': climax must release per ordinary note')
                totals['climaxNotes'] += 1
            else:
                require(note['x'] == .5 and note['y'] == .5, identity + ': Cast must finish at screen centre')
                totals['calmCasts'] += 1
            totals[note['spell']] += 1

    design_groups = {p['id']: p for p in design['phrases']}
    require(len(design_groups) == len(design['phrases']), song + ': duplicate design phrase IDs')
    require(set(groups) == set(design_groups), song + ': design/chart phrase mismatch')
    for group, members in groups.items():
        info = design_groups[group]
        phases = {phase_at(sections, n['hitTime']) for n in members}
        require(len(phases) == 1, group + ': group crosses section boundary')
        _, phase = phases.pop()
        require(info['phase'] == phase, group + ': incorrect design phase')
        require(info['noteIds'] == [n['id'] for n in members], group + ': design note sequence mismatch')
        require(info['start'] == members[0]['hitTime'] and info['end'] == members[-1]['hitTime'],
                group + ': design timing mismatch')
        require('beamTier' not in info and 'difficulty' not in info, group + ': outdated difficulty reward metadata')
        distribution=info['distribution']
        require(distribution in ('continuous','key-poses'),group+': unknown note distribution')
        if distribution=='continuous':
            require(phase=='calm',group+': climax must use separate landing points')
            totals['continuousCalm']+=len(members)-1
        width=max(n['x'] for n in members)-min(n['x'] for n in members)
        height=max(n['y'] for n in members)-min(n['y'] for n in members)
        require(max(width,height)>=.30,group+': gesture confined to centre')
        require(abs(info['coverage']['width']-width)<.00011 and abs(info['coverage']['height']-height)<.00011,
                group+': stale movement coverage')
        require(len(info['links'])==len(members)-1,group+': missing movement links')
        for a,b,link in zip(members,members[1:],info['links']):
            distance=math.hypot((b['x']-a['x'])*16/9,b['y']-a['y'])
            dt=b['hitTime']-a['hitTime']
            require(link['fromNoteId']==a['id'] and link['toNoteId']==b['id'],group+': movement link IDs')
            require(abs(link['distance']-distance)<.000011 and abs(link['seconds']-dt)<.00011
                    and abs(link['speed']-distance/dt)<.000011,group+': stale movement measurements')
            require(link['mode']==('trace' if distribution=='continuous' else 'key-poses'),
                    group+': movement type')
        if phase == 'calm':
            require(len(members) > 1 and all(n['kind'] == 0 for n in members[:-1]) and members[-1]['kind'] == 1,
                    group + ': calm group must end with exactly one Cast')
            require(info['releaseMode'] == 'phrase-cast' and info['releaseNoteId'] == members[-1]['id']
                    and info['spell'] == members[-1]['spell'], group + ': design release mismatch')
        else:
            require(all(n['kind'] == 0 for n in members), group + ': unexpected climax Cast')
            require(info['releaseMode'] == 'per-note' and info['spellCounts'] == dict(Counter(n['spell'] for n in members)),
                    group + ': design independent spell counts mismatch')

    require(abs(totals['continuousCalm']/totals['calmTrace']-.20)<=.005,
            song+': approximately 20% of ordinary calm notes should be continuous')
    wide=[p for p in design['phrases'] if p['distribution']=='key-poses']
    require(median(max(p['coverage'].values()) for p in wide)*spread>=.55,
            song+': typical swing should cover more than half the view')
    require(len({p['gesture'] for p in wide})>=6,song+': insufficient gesture variety')

    def position(note):
        radius=note['radius']*chart['style']['radiusScale']
        x=.5+(note['x']-.5)*spread
        y=.5+(note['y']-.5)*spread
        return min(1-radius,max(radius,x)),min(1-radius,max(.155+radius,y))

    for a,b in zip(notes,notes[1:]):
        dt=b['hitTime']-a['hitTime']
        ax,ay=position(a);bx,by=position(b)
        distances=[math.hypot((bx-ax)*sx,(by-ay)*sy) for sx,sy in ((16/9,1),(1,9/8))]
        require(max(distances)/dt<=1.9,song+': excessive speed at '+b['id'])
        if all(design_groups[n['phraseId']]['distribution']=='key-poses' for n in (a,b)):
            require(min(distances)>=(a['radius']+b['radius'])*chart['style']['radiusScale'],
                    song+': overlapping landing points at '+b['id'])

    audio = ROOT / 'Unity_Project_MusicGame/Assets/Resources' / (chart['musicResource'] + '.mp3')
    require(hashlib.sha256(audio.read_bytes()).hexdigest() == analysis['sourceSha256'] == design['audioSha256'],
            song + ': audio does not match analysis/design')
    return dict(song=song, notes=len(notes), phrases=len(groups), **totals)


def main():
    reports = [validate(song, filename) for song, filename in CHARTS]
    print(json.dumps(reports, ensure_ascii=False, indent=2))
    print('PASS: grouping, phases, spells, measured beats/audio, wide varied gestures, jumps and bounded travel speed')


if __name__ == '__main__':
    main()
