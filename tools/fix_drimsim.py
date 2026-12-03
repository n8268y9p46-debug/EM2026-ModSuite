import io, re, urllib.parse, sys
from pathlib import Path
from PIL import Image
sys.path.insert(0, r".\tools")
from realize_vanilla_logos_and_backfill import finalize_rgba, render_svg_resvg
from fetch_remaining_117_logos import fetch_polite

out_p = Path(r".\assets\sponsors_png\custom_sponsor_drimsim.png")
b, _ = fetch_polite("https://drimsim.com/", timeout=12, retries=0)
done = False
if b:
    html = b.decode("utf-8", errors="ignore")
    for s in re.findall(r"<svg\b[^>]*>.*?</svg>", html[:50000], re.I | re.S):
        if 300 < len(s) < 50000 and ("drimsim" in s.lower() or "logo" in s[:220].lower()):
            if render_svg_resvg(s, out_p):
                print("Drimsim => inline svg")
                done = True
                break
    if not done:
        for m in re.finditer(r'src=["\']([^"\']*logo[^"\']*)["\']', html[:60000], re.I):
            u = urllib.parse.urljoin("https://drimsim.com/", m.group(1))
            fb, _ = fetch_polite(u, timeout=10, retries=0)
            if fb and (fb.lstrip().startswith(b"<svg") or u.lower().endswith(".svg")):
                if render_svg_resvg(fb.decode("utf-8", errors="ignore"), out_p):
                    print("Drimsim =>", u)
                    done = True
                    break
            elif fb:
                try:
                    im = Image.open(io.BytesIO(fb))
                    if im.size[0] >= 64 and finalize_rgba(im, out_p):
                        print("Drimsim img =>", u)
                        done = True
                        break
                except Exception:
                    pass
print("Drimsim done:", done)
