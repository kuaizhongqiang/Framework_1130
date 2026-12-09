#!/usr/bin/env python3
"""Normalise PNG textures for the white-model pipeline.

Rules (plan §5.1.5 / §5.1.2):
  - cap the longest edge (never upscale)
  - drop alpha when it is fully opaque
  - re-encode PNG with optimisation; no colour management, no EXIF/ICC

This script never invents a texture: it only rewrites the files it is pointed at, so the
same bytes exist on both sides (baked/ and web/public/) before check-sync runs.

Usage:
  python tools/model/textures.py --dir Assets/Art/Models/baked/Textures \
                                 --dir web/public/models/Textures --max 1024
"""
import argparse
import os

from PIL import Image


def normalise(path: str, max_edge: int) -> tuple[int, int, str]:
    before = os.path.getsize(path)
    image = Image.open(path)
    changed = []

    if image.mode == "RGBA" and image.getchannel("A").getextrema() == (255, 255):
        image = image.convert("RGB")
        changed.append("alpha->rgb")

    if max(image.size) > max_edge:
        scale = max_edge / max(image.size)
        size = (max(1, round(image.width * scale)), max(1, round(image.height * scale)))
        image = image.resize(size, Image.LANCZOS)
        changed.append(f"resize->{size[0]}x{size[1]}")

    image.save(path, format="PNG", optimize=True, compress_level=9)
    after = os.path.getsize(path)
    if after < before:
        changed.append(f"{before // 1024}->{after // 1024}KB")
    return before, after, ",".join(changed) or "unchanged"


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--dir", action="append", required=True, help="texture directory (repeatable)")
    parser.add_argument("--max", type=int, default=1024, help="longest edge cap (default 1024)")
    args = parser.parse_args()

    total_before = 0
    total_after = 0
    count = 0

    for directory in args.dir:
        if not os.path.isdir(directory):
            print(f"[FAIL] 目录不存在：{directory}")
            return 2
        for name in sorted(os.listdir(directory)):
            if not name.lower().endswith(".png"):
                continue
            before, after, note = normalise(os.path.join(directory, name), args.max)
            total_before += before
            total_after += after
            count += 1
            print(f"  - {name}: {note}")

    if count == 0:
        print("[FAIL] 没有找到 PNG，不得假绿")
        return 2

    print(f"[OK] {count} 张：{total_before // 1024}KB -> {total_after // 1024}KB（上限 {args.max}）")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
