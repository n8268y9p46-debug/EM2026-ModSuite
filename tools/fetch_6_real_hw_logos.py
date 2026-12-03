import io, os, re, urllib.parse, sys
from pathlib import Path
from PIL import Image, ImageDraw
sys.path.insert(0, r".\tools")
from realize_vanilla_logos_and_backfill import finalize_rgba, render_svg_resvg
from fetch_remaining_117_logos import fetch_polite

ROOT = Path(r".")
OUT = ROOT / "assets" / "sponsors_png"

DIRECT = [
    ("custom_sponsor_gainward", "Gainward", [
        "https://upload.wikimedia.org/wikipedia/de/c/c3/Gainward_Logo.svg",
        "https://de.wikipedia.org/wiki/Special:FilePath/Gainward_Logo.svg",
    ]),
    ("custom_sponsor_biostar", "BIOSTAR", [
        "https://www.logo.wine/a/logo/Biostar/Biostar-Logo.wine.svg",
        "https://de.wikipedia.org/wiki/Special:FilePath/Biostar.svg",
    ]),
    ("custom_sponsor_silverstone", "SilverStone", [
        "https://wp.logos-download.com/wp-content/uploads/2019/01/Silverstone_Technology_Logo.png",
    ]),
    ("custom_sponsor_arctic", "ARCTIC", [
        "https://commons.wikimedia.org/wiki/Special:FilePath/ARCTIC_(computer_cooling)_logo.png",
    ]),
]

def try_shopify_header_logo(site_url: str, out_p: Path) -> str | None:
    b, _ = fetch_polite(site_url, timeout=12, retries=0)
    if not b:
        return None
    html = b.decode("utf-8", errors="ignore")
    # Match Shopify header logo img src
    for m in re.finditer(r'<img\b[^>]*>', html[:80000], re.I):
        tag = m.group(0)
        if "logo" in tag.lower() or "header__heading-logo" in tag.lower():
            sm = re.search(r'(?:data-src|src)=["\']([^"\']+)["\']', tag, re.I)
            if sm and not sm.group(1).startswith("data:"):
                u = sm.group(1).strip()
                if u.startswith("//"):
                    u = "https:" + u
                else:
                    u = urllib.parse.urljoin(site_url, u)
                fb, ct = fetch_polite(u, timeout=10, retries=0)
                if not fb or len(fb) < 200:
                    continue
                if fb.lstrip().startswith(b"<svg") or u.lower().split("?")[0].endswith(".svg"):
                    if render_svg_resvg(fb.decode("utf-8", errors="ignore"), out_p):
                        return f"shopify-svg:{u[:65]}"
                else:
                    try:
                        im = Image.open(io.BytesIO(fb))
                        if im.size[0] >= 64 and finalize_rgba(im, out_p):
                            return f"shopify-img:{u[:65]}"
                    except Exception:
                        pass
    return None

results = []
for sid, name, urls in DIRECT:
    out_p = OUT / f"{sid}.png"
    ok_u = None
    for u in urls:
        b, ct = fetch_polite(u, timeout=14, retries=1)
        if not b or len(b) < 200:
            continue
        if b.lstrip().startswith(b"<svg") or "svg" in ct.lower() or u.lower().endswith(".svg"):
            if render_svg_resvg(b.decode("utf-8", errors="ignore"), out_p):
                ok_u = u
                break
        else:
            try:
                im = Image.open(io.BytesIO(b))
                if im.size[0] >= 64 and finalize_rgba(im, out_p):
                    ok_u = u
                    break
            except Exception:
                pass
    print(f"  {name:12s} => {ok_u or 'FAILED'}")
    results.append((sid, name))

for sid, name, site in [
    ("custom_sponsor_yeston", "YESTON", "https://yestonstore.com/"),
    ("custom_sponsor_peladn", "PELADN", "https://peladn.com/"),
]:
    out_p = OUT / f"{sid}.png"
    r = try_shopify_header_logo(site, out_p)
    print(f"  {name:12s} => {r or 'FAILED'}")
    results.append((sid, name))

# Preview 6 upgraded logos
sheet = Image.new("RGB", (6 * 200, 220), (20, 26, 40))
draw = ImageDraw.Draw(sheet)
for i, (sid, name) in enumerate(results):
    x0 = i * 200
    draw.rectangle([x0 + 4, 4, x0 + 196, 216], outline=(55, 68, 92), width=1)
    p = OUT / f"{sid}.png"
    if p.exists():
        im = Image.open(p).convert("RGBA").resize((140, 140), Image.Resampling.LANCZOS)
        sheet.paste(im, (x0 + 30, 18), im)
    draw.text((x0 + 14, 186), name, fill=(230, 238, 250))
prev = ROOT / "assets" / "batch10_6real_preview.png"
sheet.save(prev, "PNG")
print("Saved preview:", prev)
