import io, re, sys
from pathlib import Path
from PIL import Image
sys.path.insert(0, r".\tools")
from realize_vanilla_logos_and_backfill import finalize_rgba, render_svg_resvg
from fetch_remaining_117_logos import fetch_polite

out_p = Path(r".\assets\sponsors_png\custom_sponsor_machenike.png")
ok = False
b, _ = fetch_polite("https://logo-teka.com/machenike/", timeout=12, retries=0)
if b:
    html = b.decode("utf-8", errors="ignore")
    urls = list(dict.fromkeys(re.findall(r'https?://[^"\'\s>]+machenike[^"\'\s>]+\.(?:svg|png)', html, re.I)))
    urls.sort(key=lambda u: (0 if u.lower().endswith(".svg") else 1))
    for u in urls[:6]:
        fb, _ = fetch_polite(u, timeout=10, retries=0)
        if fb and len(fb) > 200:
            if fb.lstrip().startswith(b"<svg") or u.lower().endswith(".svg"):
                if render_svg_resvg(fb.decode("utf-8", errors="ignore"), out_p):
                    print("MACHENIKE svg =>", u)
                    ok = True
                    break
            else:
                try:
                    if finalize_rgba(Image.open(io.BytesIO(fb)), out_p):
                        print("MACHENIKE png =>", u)
                        ok = True
                        break
                except Exception:
                    pass

if not ok:
    for dom in ["global.machenike.com", "machenike.com"]:
        fb, _ = fetch_polite(f"https://www.google.com/s2/favicons?domain={dom}&sz=256", timeout=10, retries=0)
        if fb and len(fb) > 200:
            try:
                if finalize_rgba(Image.open(io.BytesIO(fb)), out_p):
                    print("MACHENIKE gfav =>", dom)
                    ok = True
                    break
            except Exception:
                pass
print("MACHENIKE ok:", ok)
