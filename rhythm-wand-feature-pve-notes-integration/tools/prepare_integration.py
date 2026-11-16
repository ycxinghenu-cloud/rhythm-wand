"""One-time, local-only assembly. Source projects remain untouched."""
from pathlib import Path
import json, shutil, hashlib

ROOT = Path(__file__).resolve().parents[1]
PARENTS = ROOT.parent
BASE = PARENTS / 'rhythm-wand-note-prototype'
PVE = PARENTS / 'rhythm-wand-feat-pve-battle-integration'
CHARTS = PARENTS / 'rhythm-wand-feature-shrinking-notes/Unity_Project_MusicGame/Assets/StreamingAssets/Notes'
def edit(relative, old, new):
    path = ROOT / relative
    text = path.read_text(encoding='utf-8-sig')
    assert old in text, (relative, old[:80])
    path.write_text(text.replace(old, new), encoding='utf-8')

assets = ROOT / 'Unity_Project_MusicGame/Assets'
desktop = ROOT / 'browser/web/desktop'
source_ui = PVE / 'rhythm-wand-new-UI/gateway/public'
for name in ['host.html','host.js','song-library.js','styles.css','menu.css','arcane.css','rhythm-wand-ui-background.webm']:
    shutil.copy2(source_ui / name, desktop / name)
shutil.copytree(source_ui/'images', desktop/'images', dirs_exist_ok=True)
for name in ['pics','music']:
    candidate=PVE/'rhythm-wand-new-UI'/name
    if candidate.exists(): shutil.copytree(candidate, desktop/name, dirs_exist_ok=True)

chart = json.loads((CHARTS/'hedwig-spellcraft-medium-draft.json').read_text(encoding='utf-8-sig'))
baseline = json.loads((assets/'StreamingAssets/Notes/practice-notes.json').read_text(encoding='utf-8-sig'))
chart['style']=baseline['style']
chart['rules']=baseline['rules']
for label in ['Perfect','Great','Window']:
    chart['rules']['cast'+label+'Seconds']=chart['rules']['normal'+label+'Seconds']
for n in chart['notes']: n['radius']=.026
(assets/'StreamingAssets/Notes/practice-notes.json').write_text(json.dumps(chart,ensure_ascii=False,indent=2),encoding='utf-8')
references=ROOT/'docs/chart-source';references.mkdir(parents=True,exist_ok=True)
for p in CHARTS.glob('hedwig-spellcraft*json'): shutil.copy2(p,references/p.name)

tag=ROOT/'Unity_Project_MusicGame/ProjectSettings/TagManager.asset'
t=tag.read_text();lines=t.splitlines();start=lines.index('  layers:')+1
for i,name in [(8,'PVE_Player1VFX'),(9,'PVE_Player2VFX')]:
    assert lines[start+i].strip()=='-',lines[start+i]
    lines[start+i]='  - '+name
tag.write_text('\n'.join(lines)+'\n')

scripts='Unity_Project_MusicGame/Assets/MusicGameMotionDemo/Scripts/'
game=scripts+'Notes/ShrinkingNoteGame.cs'
edit(game,'public sealed class ShrinkingNoteGame','public sealed partial class ShrinkingNoteGame')
edit(game,'if(state==Session.Ready || state==Session.Finished)\n                playerCount=', 'if(!integratedPresentation && (state==Session.Ready || state==Session.Finished))\n                playerCount=')
edit(game,'if(!configured||ShowDiagnostics) return;', 'if(!configured||ShowDiagnostics) return;\n            if(integratedPresentation) {DrawIntegratedGui();return;}')
edit(game,'pos.y/cameras[p].pixelHeight','(pos.y-cameras[p].pixelRect.y)/cameras[p].pixelHeight')
edit(game,'if(k.cKey.wasPressedThisFrame) MarkCalibrated(0);','if(k.cKey.wasPressedThisFrame) {if(integratedPresentation) Calibrate(0);else MarkCalibrated(0);}')
edit(game,'if(k.vKey.wasPressedThisFrame) MarkCalibrated(1);','if(k.vKey.wasPressedThisFrame) {if(integratedPresentation) Calibrate(1);else MarkCalibrated(1);}')
edit(game,'if(note.kind==NoteKind.Normal && note.hitTime+good+', 'if(note.hitTime+good+')
edit(game,'''            if(!timingOverride) return;
            target.rules.normalPerfectSeconds=judgementWindows.x;
            target.rules.normalGreatSeconds=judgementWindows.y;
            target.rules.normalWindowSeconds=judgementWindows.z;''','''            if(timingOverride) {
                target.rules.normalPerfectSeconds=judgementWindows.x;
                target.rules.normalGreatSeconds=judgementWindows.y;
                target.rules.normalWindowSeconds=judgementWindows.z;
            }
            target.rules.castPerfectSeconds=target.rules.normalPerfectSeconds;
            target.rules.castGreatSeconds=target.rules.normalGreatSeconds;
            target.rules.castWindowSeconds=target.rules.normalWindowSeconds;''')
edit(game,'float x=p*800+n.x*800,y=(1-n.y)*900;', 'var viewport=cameras[p].rect;\n                float x=(viewport.x+n.x*viewport.width)*1600,y=(1-viewport.y-n.y*viewport.height)*900;')
edit(scripts+'BrowserWandController.cs','        private void Awake()', '''        // Integration defaults to the main project's acceleration/spring movement,
        // without the prototype's additional pitch-driven grip displacement.
        public void UseMainProjectTranslation() { tiltReach=Vector2.zero; }

        private void Awake()''')

edit('browser/build.ps1','MusicGame.MotionDemo.Editor.BrowserControlChecks.Build','MusicGame.MotionDemo.Editor.PveNotesBuild.Build')
manifest={}
for folder in [BASE,PVE,CHARTS.parents[3],PARENTS/'rhythm-wand']:
    # Protected source inputs, not Unity's generated caches.
    entries={}
    for sub in ['browser','Unity_Project_MusicGame/Assets','Unity_Project_MusicGame/ProjectSettings','PVE_Scene_Prototype/Assets','rhythm-wand-new-UI/gateway/public']:
        for f in (folder/sub).rglob('*'):
            if not f.is_file() or any(x in f.parts for x in ['vendor','runtime','bin','__pycache__']): continue
            entries[str(f.relative_to(folder))]=hashlib.sha256(f.read_bytes()).hexdigest()
    manifest[str(folder)]=entries
(ROOT/'docs/source-hashes.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2),encoding='utf-8')
print('Assembled chart:',len(chart['notes']),'Cast:',sum(n['kind']==1 for n in chart['notes']))
