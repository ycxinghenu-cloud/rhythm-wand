"""Remove the moving Doubao watermark from the supplied UI background video.

The mark alternates between the top-left and bottom-right corners.  Affected
corner regions are reconstructed from the nearest clean frames in time.  This
avoids the dark smears produced by spatial inpainting over stained glass/floor.
"""

from __future__ import annotations

import argparse
from pathlib import Path

import cv2
import numpy as np


WATERMARK_REGIONS = (
    (34, 29, 242, 94),
    (1044, 624, 1258, 698),
)


def contains_watermark(frame: np.ndarray, region: tuple[int, int, int, int]) -> bool:
    x1, y1, x2, y2 = region
    hsv = cv2.cvtColor(frame, cv2.COLOR_BGR2HSV)
    roi = hsv[y1:y2, x1:x2]
    bright_gray = ((roi[:, :, 1] < 75) & (roi[:, :, 2] > 110)).astype(np.uint8)
    return int(bright_gray.sum()) > 350


def feather_mask(height: int, width: int, feather: int = 10) -> np.ndarray:
    y, x = np.ogrid[:height, :width]
    horizontal = np.minimum(x + 1, width - x)
    vertical = np.minimum(y + 1, height - y)
    edge_distance = np.minimum(horizontal, vertical).astype(np.float32)
    return np.clip(edge_distance / feather, 0.0, 1.0)[:, :, None]


def reconstruct_regions(frames: list[np.ndarray]) -> list[np.ndarray]:
    count = len(frames)
    result = [frame.copy() for frame in frames]

    for region in WATERMARK_REGIONS:
        affected = [contains_watermark(frame, region) for frame in frames]
        if not any(affected):
            continue
        if all(affected):
            raise RuntimeError(f"No clean reference frame for region {region}")

        x1, y1, x2, y2 = region
        blend_mask = feather_mask(y2 - y1, x2 - x1)
        for index, has_mark in enumerate(affected):
            if not has_mark:
                continue

            previous = (index - 1) % count
            while affected[previous]:
                previous = (previous - 1) % count
            following = (index + 1) % count
            while affected[following]:
                following = (following + 1) % count

            previous_distance = (index - previous) % count
            following_distance = (following - index) % count
            mix = previous_distance / (previous_distance + following_distance)
            before = frames[previous][y1:y2, x1:x2].astype(np.float32)
            after = frames[following][y1:y2, x1:x2].astype(np.float32)
            replacement = before * (1.0 - mix) + after * mix
            original = result[index][y1:y2, x1:x2].astype(np.float32)
            result[index][y1:y2, x1:x2] = np.clip(
                original * (1.0 - blend_mask) + replacement * blend_mask,
                0,
                255,
            ).astype(np.uint8)

    return result


def process(source: Path, destination: Path) -> None:
    capture = cv2.VideoCapture(str(source))
    if not capture.isOpened():
        raise RuntimeError(f"Cannot open input video: {source}")

    width = int(capture.get(cv2.CAP_PROP_FRAME_WIDTH))
    height = int(capture.get(cv2.CAP_PROP_FRAME_HEIGHT))
    fps = capture.get(cv2.CAP_PROP_FPS) or 24.0
    total = int(capture.get(cv2.CAP_PROP_FRAME_COUNT))
    destination.parent.mkdir(parents=True, exist_ok=True)

    writer = cv2.VideoWriter(
        str(destination),
        cv2.VideoWriter_fourcc(*"VP80"),
        fps,
        (width, height),
    )
    if not writer.isOpened():
        capture.release()
        raise RuntimeError("VP8 video encoder is unavailable")

    frames: list[np.ndarray] = []
    while True:
        ok, frame = capture.read()
        if not ok:
            break
        frames.append(frame)

    for frame in reconstruct_regions(frames):
        writer.write(frame)

    capture.release()
    writer.release()
    print(f"Processed {len(frames)}/{total} frames -> {destination}")


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("source", type=Path)
    parser.add_argument("destination", type=Path)
    args = parser.parse_args()
    process(args.source, args.destination)


if __name__ == "__main__":
    main()
