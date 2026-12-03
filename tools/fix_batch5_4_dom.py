import io
import os
import re
import subprocess
import urllib.parse
from pathlib import Path
from PIL import Image, ImageDraw
from add_batch5_hosting_sponsors import BATCH5, finalize_logo, render_svg_with_edge, fetch_bytes

ROOT = Path(r".")
OUT_DIR = ROOT / "assets" / "sponsors_png"
EDGE = r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
if not os.path.exists(EDGE):
    EDGE = r"C:\Program Files\Microsoft\Edge\Application\msedge.exe"

FOUR = [
    ("custom_sponsor_tfhost", "TFHost", "https://tfhost.ng/", "tfhost"),
    ("custom_sponsor_siteground", "SiteGround", "https://www.siteground.com/", "siteground"),
    ("custom_sponsor_leaseweb", "Leaseweb", "https://www.leaseweb.com/", "leaseweb"),
    ("custom_sponsor_gabia", "Gabia", "https://www.gabia.com/", "gabia"),
]


def grab_from_dom(url: str, kw: str, out_png: Path) -> str | None:
    try:
        dom = subprocess.check_output(
            [EDGE, "--headless=new", "--disable-gpu", "--dump-dom", url],
            stderr=subprocess.DEVNULL,
            timeout=25,
        ).decode("utf-8", errors="ignore")
    except Exception as e:
        print(f"  Edge DOM failed for {url}: {e}")
        return None

    cands = []
    # 1. Header / nav inline SVG
    hdr = re.search(r"<(?:header|nav)\b[^>]*>.*?</(?:header|nav)>", dom, re.I | re.S)
    chunk = hdr.group(0) if hdr else dom[:60000]
    for m in re.finditer(r'<a\b[^>]*>(.*?)</a>', chunk, re.I | re.S):
        inner = m.group(1)
        if kw in m.group(0).lower() or "logo" in m.group(0).lower() or 'href="/"' in m.group(0) or f'href="{url}' in m.group(0):
            sv = re.search(r"<svg\b[^>]*>.*?</svg>", inner, re.I | re.S)
            if sv and 180 < len(sv.group(0)) < 80000:
                cands.append("SVG:" + sv.group(0))
            im = re.search(r'<img\b[^>]*src=["\']([^"\']+)["\']', inner, re.I)
            if im and not im.group(1).startswith("data:"):
                cands.append(urllib.parse.urljoin(url, im.group(1)))

    # 2. Any img with logo or kw in chunk
    for m in re.finditer(r'<img\b[^>]*>', chunk, re.I):
        tag = m.group(0)
        if "logo" in tag.lower() or kw in tag.lower():
            sm = re.search(r'(?:data-src|src)=["\']([^"\']+)["\']', tag, re.I)
            if sm and not sm.group(1).startswith("data:"):
                cands.append(urllib.parse.urljoin(url, sm.group(1)))

    # 3. Any inline svg with logo/brand in class/id/aria-label anywhere in top 120KB
    for m in re.finditer(r'<svg\b[^>]*>.*?</svg>', dom[:120000], re.I | re.S):
        s = m.group(0)
        head = s[:300].lower()
        if ("logo" in head or kw in head) and 180 < len(s) < 80000:
            cands.append("SVG:" + s)

    # 4. Also check meta og:image or link icon if still needed
    for c in list(dict.fromkeys(cands)):
        if c.startswith("SVG:"):
            if render_svg_with_edge(c[4:], out_png):
                return "dom-svg"
        else:
            b, ct = fetch_bytes(c, timeout=12)
            if not b or len(b) < 200:
                continue
            if b.lstrip().startswith(b"<svg") or "svg" in ct.lower() or c.lower().split("?")[0].endswith(".svg"):
                txt = b.decode("utf-8", errors="ignore")
                if "<svg" in txt and render_svg_with_edge(txt, out_png):
                    return f"dom-svg-url:{c}"
            else:
                try:
                    im = Image.open(io.BytesIO(b))
                    if im.size[0] >= 64 and im.size[1] >= 24 and finalize_logo(im, out_png):
                        return f"dom-img:{c}"
                except Exception:
                    pass
    return None


def main():
    for sid, name, url, kw in FOUR:
        out_png = OUT_DIR / f"{sid}.png"
        res = grab_from_dom(url, kw, out_png)
        print(f"{name:12s} => {res or 'FAILED'}")

    # Rebuild preview
    cols, rows = 6, 4
    cell = 200
    sheet = Image.new("RGB", (cols * cell, rows * cell), (22, 28, 42))
    draw = ImageDraw.Draw(sheet)
    for idx, item in enumerate(BATCH5):
        sid, name = item["Id"], item["Name"]
        r, c = divmod(idx, cols)
        x0, y0 = c * cell, r * cell
        draw.rectangle([x0 + 4, y0 + 4, x0 + cell - 4, y0 + cell - 4], outline=(55, 68, 92), width=1)
        p = OUT_DIR / f"{sid}.png"
        if p.exists():
            im = Image.open(p).convert("RGBA").resize((140, 140), Image.Resampling.LANCZOS)
            sheet.paste(im, (x0 + 30, y0 + 16), im)
        draw.text((x0 + 12, y0 + cell - 26), name, fill=(225, 235, 245))
    preview_path = ROOT / "assets" / "batch5_hosting_preview.png"
    sheet.save(preview_path, "PNG")
    print(f"Updated preview: {preview_path}")


if __name__ == "__main__":
    main()
