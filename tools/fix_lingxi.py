from pathlib import Path
from PIL import Image
import math, sys
sys.path.insert(0, r".\tools")
from realize_vanilla_logos_and_backfill import finalize_rgba

SRC = Path(r"C:/Users/CUFA01/.gemini/antigravity/brain/e2c23c6a-7ac6-4ec9-a3b3-f64ceba2bdbe/.user_uploaded/media_1795713416296_e41e0c01.png")
OUT = Path(r".\assets\sponsors_png\custom_sponsor_lingxi.png")

im = Image.open(SRC).convert("RGBA")
w, h = im.size
px = im.load()

# Sample dark navy background from 4 corners
corners = [px[2, 2], px[w - 3, 2], px[2, h - 3], px[w - 3, h - 3]]
bg_r = sum(c[0] for c in corners) / 4.0
bg_g = sum(c[1] for c in corners) / 4.0
bg_b = sum(c[2] for c in corners) / 4.0

# Smooth color-distance alpha matting against the navy background (handles all enclosed holes cleanly!)
for y in range(h):
    for x in range(w):
        r, g, b, _ = px[x, y]
        dist = math.sqrt((r - bg_r) ** 2 + (g - bg_g) ** 2 + (b - bg_b) ** 2)
        if dist < 26:
            px[x, y] = (0, 0, 0, 0)
        elif dist < 78:
            a = (dist - 26.0) / 52.0
            # Un-premultiply slightly to avoid dark fringe
            nr = min(255, max(0, int((r - (1 - a) * bg_r) / max(a, 0.2))))
            ng = min(255, max(0, int((g - (1 - a) * bg_g) / max(a, 0.2))))
            nb = min(255, max(0, int((b - (1 - a) * bg_b) / max(a, 0.2))))
            px[x, y] = (nr, ng, nb, int(a * 255))
        else:
            px[x, y] = (r, g, b, 255)

ok = finalize_rgba(im, OUT)
print("Lingxi updated:", ok)
