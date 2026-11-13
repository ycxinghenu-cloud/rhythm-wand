"""Key damaged videos and align each complete animation to its normal silhouette."""
import argparse
import json
import subprocess
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage
from extract_snake_boss import ROOT, FPS, key_frame, read_frame

SOURCES = {
    "TomRiddle": ("战损汤姆里德尔.mp4", 540, 960),
    "Troll": ("战损巨怪.mp4", 540, 960),
    "Snake": ("战损蛇.mp4", 540, 720),
}


def key_tom_frame(rgb):
    """Separate bright saturated blue backing from Tom's dark blue cloak."""
    color = rgb.astype(np.float32)
    red, green, blue = color.transpose(2, 0, 1)
    excess = blue - np.maximum(red, green)
    dominance = excess / np.maximum(blue, 1)
    # Relative blue alone removes the navy cloth. Require substantial absolute
    # blue excess too; dark folds remain opaque even when they are blue tinted.
    strength = np.minimum(np.clip((dominance - 0.22) / 0.26, 0, 1),
                          np.clip((excess - 15) / 25, 0, 1))
    alpha = 1 - strength * strength * (3 - 2 * strength)
    labels, count = ndimage.label(alpha > 0.4, structure=np.ones((3, 3)))
    if count == 0:
        raise RuntimeError("No Tom Riddle foreground found")
    sizes = np.bincount(labels.ravel())
    sizes[0] = 0
    alpha *= ndimage.binary_dilation(labels == sizes.argmax(), iterations=2)
    # Despill only keyed edge pixels, preserving the original opaque cloth.
    neutral_blue = np.minimum(blue, np.maximum(red, green) * 1.03)
    color[:, :, 2] = blue * (1 - strength) + neutral_blue * strength
    color[alpha < 0.005] = 0
    return Image.fromarray(np.dstack((color.clip(0, 255).astype(np.uint8),
                                     (alpha * 255).round().astype(np.uint8))))


def bounds(images):
    boxes = []
    for im in images:
        y, x = np.where(np.asarray(im)[:, :, 3] > 32)
        boxes.append((int(x.min()), int(y.min()), int(x.max()) + 1, int(y.max()) + 1))
    return (min(b[0] for b in boxes), min(b[1] for b in boxes),
            max(b[2] for b in boxes), max(b[3] for b in boxes))


def process(name, source_name, width, height):
    root = ROOT / f"Assets/PVEEnvironment/BossPreview/{name}"
    reference = [Image.open(p).convert("RGBA") for p in sorted((root / "Frames").glob("*.png"))]
    ref_box = bounds(reference)
    ref_width, ref_height = reference[0].size
    reference.clear()
    source = ROOT.parent / "战损视频" / source_name
    command = ["ffmpeg", "-v", "error", "-i", str(source), "-an", "-vf",
               f"fps={FPS},scale={width}:{height}:flags=lanczos", "-f", "rawvideo",
               "-pix_fmt", "rgb24", "pipe:1"]
    proc = subprocess.Popen(command, stdout=subprocess.PIPE)
    frames = []
    while raw := read_frame(proc.stdout, width * height * 3):
        rgb = np.frombuffer(raw, np.uint8).reshape(height, width, 3)
        frames.append(key_tom_frame(rgb) if name == "TomRiddle" else key_frame(rgb, 0.10, 0.32))
    if proc.wait() != 0 or not frames:
        raise RuntimeError(f"Decode failed: {source}")
    source_box = bounds(frames)
    scale = (ref_box[3] - ref_box[1]) / (source_box[3] - source_box[1])
    offset_x = (ref_box[0] + ref_box[2] - ref_width) / 2
    subject_width = (source_box[2] - source_box[0]) * scale
    # Enlarge only the transparent canvas when a sweeping tail needs more room.
    out_width = max(ref_width, int(np.ceil((subject_width + 2 * abs(offset_x) + 8) / 4)) * 4)
    x = round(out_width / 2 + offset_x - (source_box[0] + source_box[2]) / 2 * scale)
    y = round(ref_box[3] - source_box[3] * scale)
    output = root / "DamagedFrames"
    output.mkdir(parents=True, exist_ok=True)
    preview_width = round(320 * out_width / ref_height)
    samples = list(range(0, len(frames), 30))
    sheet = Image.new("RGB", (preview_width * len(samples), 320))
    for index, im in enumerate(frames):
        resized = im.convert("RGBa").resize((round(width * scale), round(height * scale)), Image.Resampling.LANCZOS).convert("RGBA")
        canvas = Image.new("RGBA", (out_width, ref_height))
        canvas.alpha_composite(resized, (x, y))
        canvas.save(output / f"{name}_Damaged_{index:03d}.png")
        if index in samples:
            background = Image.new("RGBA", canvas.size, (65, 65, 65, 255))
            draw = ImageDraw.Draw(background)
            for cy in range(0, ref_height, 32):
                for cx in range(0, out_width, 32):
                    if (cx // 32 + cy // 32) % 2 == 0:
                        draw.rectangle((cx, cy, cx + 31, cy + 31), fill=(110, 110, 110, 255))
            background.alpha_composite(canvas)
            sheet.paste(background.convert("RGB").resize((preview_width, 320)), (preview_width * samples.index(index), 0))
    review = ROOT / "Logs/DamagedProcessing"
    review.mkdir(parents=True, exist_ok=True)
    sheet.save(review / f"{name}_damaged_contact.png")
    report = dict(boss=name, source=source_name, frames=len(frames), fps=FPS,
                  output_size=[out_width, ref_height], normal_bounds=ref_box,
                  source_bounds=source_box, scale=scale, offset=[x, y])
    (review / f"{name}_alignment.json").write_text(json.dumps(report, indent=2, ensure_ascii=False), encoding="utf-8")
    print(json.dumps(report, ensure_ascii=True), flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--boss", choices=tuple(SOURCES), help="Process only this Boss")
    args = parser.parse_args()
    for name, settings in SOURCES.items():
        if args.boss is None or name == args.boss:
            process(name, *settings)
