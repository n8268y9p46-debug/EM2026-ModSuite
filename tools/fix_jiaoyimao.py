from collections import deque
from pathlib import Path
from PIL import Image
import sys
sys.path.insert(0, r".\tools")
from realize_vanilla_logos_and_backfill import finalize_rgba

SRC = Path(r"C:/Users/CUFA01/.gemini/antigravity/brain/e2c23c6a-7ac6-4ec9-a3b3-f64ceba2bdbe/.user_uploaded/media_1795713645423_49b5b6b5.png")
OUT = Path(r".\assets\sponsors_png\custom_sponsor_jiaoyimao.png")

im = Image.open(SRC).convert("RGBA")
w, h = im.size
px = im.load()

# Check if it already has real alpha or baked light-gray/white checkerboard
has_alpha = any(px[x, 0][3] < 50 for x in range(0, w, 10))
if not has_alpha:
    # Flood-fill remove light-gray/white checkerboard from borders (sat < 18, lum > 195)
    # This preserves the white cat face INSIDE the orange outline!
    visited = [[False] * w for _ in range(h)]
    q = deque()
    for x in range(w):
        q.append((x, 0)); q.append((x, h - 1))
    for y in range(h):
        q.append((0, y)); q.append((w - 1, y))
    while q:
        x, y = q.popleft()
        if x < 0 or x >= w or y < 0 or y >= h or visited[y][x]:
            continue
        visited[y][x] = True
        r, g, b, a = px[x, y]
        mx, mn = max(r, g, b), min(r, g, b)
        if mx > 185 and (mx - mn) < 22:
            px[x, y] = (0, 0, 0, 0)
            q.append((x + 1, y)); q.append((x - 1, y))
            q.append((x, y + 1)); q.append((x, y - 1))

# Also remove enclosed checkerboard holes inside the Chinese characters (right half x > w*0.43)
for y in range(h):
    for x in range(int(w * 0.43), w):
        r, g, b, a = px[x, y]
        if a > 0:
            mx, mn = max(r, g, b), min(r, g, b)
            if mx > 180 and (mx - mn) < 22:
                px[x, y] = (0, 0, 0, 0)
            elif mx < 115 and (mx - mn) < 28:
                # Lift dark charcoal text "交易猫" to crisp white for dark UI readability!
                px[x, y] = (242, 245, 250, a)

ok = finalize_rgba(im, OUT)
print("Jiaoyimao updated:", ok, "had_native_alpha:", has_alpha)
