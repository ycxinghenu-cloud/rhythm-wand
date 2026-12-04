"""Build the Cloud Run source archive from the room service and phone UI."""

import argparse
from pathlib import Path
from tempfile import NamedTemporaryFile
from zipfile import ZIP_DEFLATED, ZipFile


BROWSER = Path(__file__).resolve().parents[1]
FILES = (
    ("hosted/Dockerfile", "Dockerfile"),
    ("hosted/requirements.txt", "requirements.txt"),
    ("hosted/server.py", "hosted/server.py"),
    ("web/phone.html", "web/phone.html"),
    ("web/orientation.mjs", "web/orientation.mjs"),
    ("web/phone-assets/logo.webp", "web/phone-assets/logo.webp"),
    ("web/phone-assets/mode-buttons.webp", "web/phone-assets/mode-buttons.webp"),
    ("web/phone-assets/mode-buttons-hover.webp", "web/phone-assets/mode-buttons-hover.webp"),
)


def build(output):
    if output.suffix.lower() != ".zip":
        raise ValueError("Provide a .zip output path")
    output.parent.mkdir(parents=True, exist_ok=True)
    with NamedTemporaryFile(dir=output.parent, prefix=output.stem + "-", suffix=".tmp", delete=False) as tmp:
        archive = Path(tmp.name)
    try:
        with ZipFile(archive, "w", compression=ZIP_DEFLATED) as bundle:
            for source, name in FILES:
                bundle.write(BROWSER / source, name)
        with ZipFile(archive) as bundle:
            bad = bundle.testzip()
            if bad:
                raise ValueError(f"Corrupt archive entry: {bad}")
        archive.replace(output)
    finally:
        archive.unlink(missing_ok=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path, help="path to the Cloud Run source ZIP")
    args = parser.parse_args()
    build(args.output)
    print(args.output.resolve())
