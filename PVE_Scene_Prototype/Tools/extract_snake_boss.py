"""Deterministic video blue-screen extraction. Requires ffmpeg, numpy, Pillow, scipy."""
import argparse
import json
from pathlib import Path
import subprocess

import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage

ROOT = Path(__file__).resolve().parents[1]
FPS = 15
SOURCES = {
    "snake": ("Boss Snake.mp4", "Snake", 540, 960, 0.08, 0.28),
    "troll": ("巨怪.mp4", "Troll", 540, 960, 0.08, 0.28),
    # Keep the 3:4 source aspect and the cool tones of the dark, torn cloak.
    "dementor": ("摄魂怪.mp4", "Dementor", 540, 720, 0.20, 0.45),
}


def key_frame(rgb, blue_start=0.08, blue_end=0.28):
    color = rgb.astype(np.float32)
    red, green, blue = color.transpose(2, 0, 1)
    dominance = (blue - np.maximum(red, green)) / np.maximum(blue, 1)
    transition = np.clip((dominance - blue_start) / (blue_end - blue_start), 0, 1)
    alpha = 1 - transition * transition * (3 - 2 * transition)
    # Keep the Boss and discard disconnected text, floor remnants and codec noise.
    labels, count = ndimage.label(alpha > 0.4, structure=np.ones((3, 3)))
    if count == 0:
        raise RuntimeError("No Boss foreground found")
    sizes = np.bincount(labels.ravel())
    sizes[0] = 0
    subject = ndimage.binary_dilation(labels == sizes.argmax(), iterations=2)
    alpha *= subject
    # Suppress residual blue spill along the antialiased outline.
    color[:, :, 2] = np.minimum(blue, np.maximum(red, green) * 1.03)
    color[alpha < 0.005] = 0
    return Image.fromarray(np.dstack((color.clip(0, 255).astype(np.uint8),
                                     (alpha * 255).round().astype(np.uint8))))


def read_frame(stream, size):
    chunks = bytearray()
    while len(chunks) < size:
        chunk = stream.read(size - len(chunks))
        if not chunk:
            break
        chunks.extend(chunk)
    if chunks and len(chunks) != size:
        raise RuntimeError("Truncated decoded video frame")
    return chunks


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--boss", choices=tuple(SOURCES), default="snake")
    args = parser.parse_args()
    filename, prefix, width, height, blue_start, blue_end = SOURCES[args.boss]
    source = ROOT.parent / filename
    output = ROOT / f"Assets/PVEEnvironment/BossPreview/{prefix}/Frames"
    review = ROOT / f"Logs/{prefix}Processing"
    output.mkdir(parents=True, exist_ok=True)
    review.mkdir(parents=True, exist_ok=True)
    command = ["ffmpeg", "-v", "error", "-i", str(source), "-an", "-vf",
               f"fps={FPS},scale={width}:{height}:flags=lanczos", "-f", "rawvideo",
               "-pix_fmt", "rgb24", "pipe:1"]
    process = subprocess.Popen(command, stdout=subprocess.PIPE)
    count = 0
    samples = []
    coverage = []
    while data := read_frame(process.stdout, width * height * 3):
        rgb = np.frombuffer(data, np.uint8).reshape(height, width, 3)
        image = key_frame(rgb, blue_start, blue_end)
        image.save(output / f"{prefix}_{count:03d}.png")
        alpha = np.asarray(image)[:, :, 3]
        coverage.append(float((alpha > 128).mean()))
        if count % 30 == 0:
            samples.append(image.copy())
        count += 1
    if process.wait() != 0 or count == 0:
        raise RuntimeError("ffmpeg decode failed")
    # A checkerboard contact sheet makes holes, blue residue and isolated text visible.
    preview_height = round(270 * height / width)
    sheet = Image.new("RGB", (270 * len(samples), preview_height))
    for index, sample in enumerate(samples):
        background = Image.new("RGBA", (width, height), (65, 65, 65, 255))
        draw = ImageDraw.Draw(background)
        for y in range(0, height, 32):
            for x in range(0, width, 32):
                if (x // 32 + y // 32) % 2 == 0:
                    draw.rectangle((x, y, x + 31, y + 31), fill=(110, 110, 110, 255))
        background.alpha_composite(sample)
        sheet.paste(background.convert("RGB").resize((270, preview_height)), (270 * index, 0))
    sheet.save(review / "keyed_contact.png")
    report = dict(source=source.name, frames=count, fps=FPS, width=width, height=height,
                  duration=count / FPS, foreground_coverage_min=min(coverage),
                  foreground_coverage_max=max(coverage))
    (review / "extraction.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    print(json.dumps(report))


if __name__ == "__main__":
    main()
