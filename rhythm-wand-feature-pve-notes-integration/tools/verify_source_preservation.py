"""Read-only verification of source inputs, authored chart and preserved core logic."""
from pathlib import Path
import hashlib
import json

ROOT = Path(__file__).resolve().parents[1]
SCRIPTS = Path('Unity_Project_MusicGame/Assets/MusicGameMotionDemo/Scripts')

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def main():
    snapshot = json.loads((ROOT/'docs/source-hashes.json').read_text(encoding='utf-8'))
    summary = []
    errors = []
    for name, entries in snapshot.items():
        source = Path(name)
        for relative, digest in entries.items():
            candidate = source/relative
            if not candidate.is_file() or sha(candidate) != digest:
                errors.append(str(candidate))
        summary.append({'source': source.name, 'protectedFiles': len(entries)})

    authored = json.loads((ROOT/'docs/chart-source/hedwig-spellcraft-medium-draft.json').read_text(encoding='utf-8-sig'))
    path = Path('Unity_Project_MusicGame/Assets/StreamingAssets/Notes/practice-notes.json')
    imported = json.loads((ROOT/path).read_text(encoding='utf-8-sig'))
    protected_fields = ('id', 'appearTime', 'hitTime', 'x', 'y', 'kind')
    assert len(authored['notes']) == len(imported['notes']) == 351
    for original, current in zip(authored['notes'], imported['notes']):
        for key in protected_fields:
            assert original[key] == current[key], (current['id'], key)
    assert sum(note['kind'] == 1 for note in imported['notes']) == 23
    for relative in ('BrowserPoseMapper.cs', 'Notes/NoteTimeline.cs'):
        assert sha(ROOT/SCRIPTS/relative) == sha(ROOT.parent/'rhythm-wand-note-prototype'/SCRIPTS/relative), relative
    assert sha(ROOT/path) == sha(ROOT/'Build/BrowserControl/RhythmWand_Data/StreamingAssets/Notes/practice-notes.json')
    assert not errors, 'Source files changed: '+repr(errors)
    print(json.dumps({'sources':summary, 'notes':351, 'castNotes':23,
                      'authoredTimesAndCoordinates':'unchanged',
                      'prototypeMapperAndJudge':'unchanged',
                      'builtChart':'matches source', 'result':'PASS'}, ensure_ascii=False, indent=2))

if __name__ == '__main__':
    main()
