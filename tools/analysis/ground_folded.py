#!/usr/bin/env python3
"""Pairs every garment body of 0.70 (34xxxxx) with the folded garment that 0.70 draws for it on the ground (400xxxx).

A folded garment's model names the cloth texture of the body it belongs to (object 4001805 uses 3402069b00), so the pair is read,
not guessed. Prints the "Folded" table of data/game/ground-items.json: numbers only, no file of the game is copied.

    python tools/analysis/ground_folded.py "<voyage folder>"
"""
import json
import os
import re
import sys

TEXTURE = re.compile(rb"[\w\\/\-]+\.(?:tga|bmp|dds)", re.I)
# the folded garment's box: every one of them is the same little parcel, 0.28 x 0.09 x 0.34 m; the ids they stand in
RANGES = ((4000691, 4000900), (4001800, 4001940), (4002010, 4002130), (4002200, 4002300), (4002360, 4002375))


def folded(voyage):
    objects = os.path.join(voyage, "resource", "ini", "objects")
    models = os.path.join(voyage, "resource", "MODELS")
    found = {}
    for name in sorted(os.listdir(objects)):
        stem, ext = os.path.splitext(name)
        if ext.lower() != ".ini" or not stem.isdigit() or not any(a <= int(stem) <= b for a, b in RANGES):
            continue
        with open(os.path.join(objects, name), "rb") as f:
            model = re.search(rb"^MODEL\s*=\s*(\S+)", f.read(), re.M | re.I)
        if not model:
            continue
        path = os.path.join(models, model.group(1).decode("latin1").replace("\\", os.sep))
        path = next((path + e for e in (".gm", ".GM") if os.path.exists(path + e)), None)
        if path is None:
            continue
        with open(path, "rb") as f:
            textures = {t.decode("latin1") for t in TEXTURE.findall(f.read())}
        bodies = {m.group(1) for t in textures for m in [re.search(r"(34\d{5})(?:b\d\d)?\.", t)] if m}
        if len(bodies) == 1:  # a heap of several garments is a shop's display, not one article
            found.setdefault(int(bodies.pop()), int(stem))
    return found


if __name__ == "__main__":
    print(json.dumps({str(k): v for k, v in sorted(folded(sys.argv[1]).items())}, indent=2))
