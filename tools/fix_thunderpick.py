import io, os, re, subprocess, urllib.parse, sys
from pathlib import Path
from PIL import Image
sys.path.insert(0, r".\tools")
from realize_vanilla_logos_and_backfill import finalize_rgba, render_svg_resvg
from fetch_remaining_117_logos import fetch_polite

ROOT = Path(r".")
OUT = ROOT / "assets" / "sponsors_png" / "207.png"
EDGE = r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
if not os.path.exists(EDGE):
    EDGE = r"C:\Program Files\Microsoft\Edge\Application\msedge.exe"

ok = False
# 1. Try grabbing the crisp SVG/PNG logo directly from thunderpick.io's geo-block page!
try:
    dom = subprocess.check_output(
        [EDGE, "--headless=new", "--disable-gpu", "--dump-dom", "https://thunderpick.io/"],
        stderr=subprocess.DEVNULL,
        timeout=18,
    ).decode("utf-8", errors="ignore")
    for m in re.finditer(r"<svg\b[^>]*>.*?</svg>", dom, re.I | re.S):
        s = m.group(0)
        if 400 < len(s) < 60000 and ("thunder" in s.lower() or "viewbox" in s[:200].lower()):
            if render_svg_resvg(s, OUT):
                print("Thunderpick => geo-page inline SVG!")
                ok = True
                break
    if not ok:
        for m in re.finditer(r'<img\b[^>]*src=["\']([^"\']+)["\'][^>]*>', dom, re.I):
            u = urllib.parse.urljoin("https://thunderpick.io/", m.group(1))
            if "logo" in m.group(0).lower() or "thunder" in u.lower():
                fb, ct = fetch_polite(u, timeout=10, retries=0)
                if fb and (fb.lstrip().startswith(b"<svg") or u.lower().endswith(".svg")):
                    if render_svg_resvg(fb.decode("utf-8", errors="ignore"), OUT):
                        print("Thunderpick =>", u)
                        ok = True
                        break
                elif fb:
                    im = Image.open(io.BytesIO(fb))
                    if im.size[0] >= 100 and finalize_rgba(im, OUT):
                        print("Thunderpick img =>", u)
                        ok = True
                        break
except Exception as e:
    print("DOM err:", e)

# 2. Fallback: cleanly key the crisp white+cyan THUNDERPICK logo right out of the user's screenshot!
if not ok:
    src = Path(r"C:/Users/CUFA01/.gemini/antigravity/brain/e2c23c6a-7ac6-4ec9-a3b3-f64ceba2bdbe/.user_uploaded/media_1795712318138_fa5f8ce1.jpg")
    im = Image.open(src).convert("RGBA")
    w, h = im.size
    # Crop exact logo region around center-upper area (x: 33%-66%, y: 36%-47%)
    crop = im.crop((int(w * 0.33), int(h * 0.36), int(w * 0.66), int(h * 0.47)))
    px = crop.load()
    cw, ch = crop.size
    # Keep bright white & bright cyan pixels, make dark background transparent with smooth alpha ramp
    for y in range(ch):
        for x in range(cw):
            r, g, b, _ = px[x, y]
            mx = max(r, g, b)
            # Background is dark (< 65); logo is bright white (>180) or bright cyan (b>140, g>110)
            if mx < 70:
                px[x, y] = (0, 0, 0, 0)
            elif mx < 165:
                a = int((mx - 70) / 95.0 * 255)
                px[x, y] = (r, g, b, max(0, min(255, a)))
            else:
                px[x, y] = (r, g, b, 255)
    ok = finalize_rgba(crop, OUT)
    print("Thunderpick => extracted from screenshot:", ok)
