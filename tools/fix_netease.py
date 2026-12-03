import io, json, re, urllib.parse, sys
from pathlib import Path
from PIL import Image
sys.path.insert(0, r".\tools")
from realize_vanilla_logos_and_backfill import finalize_rgba, render_svg_resvg
from fetch_remaining_117_logos import fetch_polite

OUT = Path(r".\assets\sponsors_png")

# 1. Search Wikimedia for exact NetEase logo (NOT Marvel Rivals!)
wb, _ = fetch_polite("https://commons.wikimedia.org/w/api.php?action=query&list=search&srsearch=NetEase+logo&srnamespace=6&format=json&srlimit=10", timeout=12)
netease_ok = False
if wb:
    titles = [it["title"] for it in json.loads(wb.decode("utf-8", errors="ignore")).get("query", {}).get("search", [])]
    print("NetEase wiki candidates:", titles)
    for t in titles:
        if "netease" not in t.lower() or "marvel" in t.lower() or "music" in t.lower():
            continue
        if not t.lower().endswith((".svg", ".png")):
            continue
        fn = t.replace("File:", "").replace(" ", "_")
        fb, _ = fetch_polite(f"https://commons.wikimedia.org/wiki/Special:FilePath/{urllib.parse.quote(fn)}", timeout=12)
        if not fb:
            continue
        if t.lower().endswith(".svg") and b"<svg" in fb:
            if render_svg_resvg(fb.decode("utf-8", errors="ignore"), OUT / "custom_sponsor_netease.png"):
                print("NetEase =>", fn)
                netease_ok = True
                break
        else:
            try:
                im = Image.open(io.BytesIO(fb))
                if im.size[0] >= 100 and finalize_rgba(im, OUT / "custom_sponsor_netease.png"):
                    print("NetEase png =>", fn)
                    netease_ok = True
                    break
            except Exception:
                pass

if not netease_ok:
    # Fallback: NetEase Games official website header logo
    hb, _ = fetch_polite("https://www.neteasegames.com/", timeout=12, retries=0)
    if hb:
        html = hb.decode("utf-8", errors="ignore")
        for m in re.finditer(r'src=["\']([^"\']*logo[^"\']*\.(?:svg|png))["\']', html[:50000], re.I):
            u = urllib.parse.urljoin("https://www.neteasegames.com/", m.group(1))
            fb, _ = fetch_polite(u, timeout=10, retries=0)
            if fb and (fb.lstrip().startswith(b"<svg") or u.lower().endswith(".svg")):
                if render_svg_resvg(fb.decode("utf-8", errors="ignore"), OUT / "custom_sponsor_netease.png"):
                    print("NetEase site =>", u)
                    netease_ok = True
                    break
            elif fb:
                try:
                    im = Image.open(io.BytesIO(fb))
                    if im.size[0] >= 80 and finalize_rgba(im, OUT / "custom_sponsor_netease.png"):
                        print("NetEase site png =>", u)
                        netease_ok = True
                        break
                except Exception:
                    pass
print("NetEase final ok:", netease_ok)
