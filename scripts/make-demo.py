#!/usr/bin/env python3
"""Turns the frames of `Notch --screenshots FOLDER demo` into docs/demo.webp. Needs Pillow.

Usage: make-demo.py FOLDER
"""

import sys
from pathlib import Path

from PIL import Image

FRAME_MS = 33

frames = sorted((Path(sys.argv[1]) / "frames").glob("*.png"))
if not frames:
    sys.exit("No frames found. Run Notch --screenshots FOLDER demo first.")

images = [Image.open(f).convert("RGB") for f in frames]
target = Path(__file__).resolve().parent.parent / "docs" / "demo.webp"
images[0].save(target, save_all=True, append_images=images[1:], duration=FRAME_MS, loop=0, quality=80, method=4)
print(f"{target}: {len(images)} frames, {target.stat().st_size / 1e6:.1f} MB")
