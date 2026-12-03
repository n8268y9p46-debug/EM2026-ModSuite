import io
import json
import os
import re
import subprocess
import tempfile
import urllib.parse
import urllib.request
from pathlib import Path
from PIL import Image, ImageDraw

ROOT = Path(r".")
OUT_DIR = ROOT / "assets" / "sponsors_png"
EDGE = r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
if not os.path.exists(EDGE):
    EDGE = r"C:\Program Files\Microsoft\Edge\Application\msedge.exe"

HEADERS = {
    "User-Agent": "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36",
    "Accept": "*/*",
}

from add_batch5_hosting_sponsors import BATCH5, finalize_logo, render_svg_with_edge


def fetch_bytes(url: str, timeout: int = 12):
    try:
        req = urllib.request.Request(url, headers=HEADERS)
        with urllib.request.urlopen(req, timeout=timeout) as r:
            return r.read(), r.headers.get("Content-Type", "")
    except Exception:
        return None, ""


def find_wiki_logo(query: str) -> list[str]:
    q = urllib.parse.quote(query)
    b, _ = fetch_bytes(f"https://commons.wikimedia.org/w/api.php?action=query&list=search&srsearch={q}&srnamespace=6&format=json&srlimit=5")
    if not b:
        return []
    try:
        j = json.loads(b.decode("utf-8", errors="ignore"))
        urls = []
        for it in j.get("query", {}).get("search", []):
            title = it["title"]
            if title.lower().endswith((".svg", ".png")):
                fn = title.replace("File:", "").replace(" ", "_")
                urls.append(f"https://commons.wikimedia.org/wiki/Special:FilePath/{urllib.parse.quote(fn)}")
        return urls
    except Exception:
        return []


def find_site_brand_urls(site_url: str, brand_kw: str) -> list[str]:
    b, _ = fetch_bytes(site_url, timeout=14)
    if not b:
        return []
    html = b.decode("utf-8", errors="ignore")
    out = []

    # 1. Navbar / header img tags mentioning brand_kw or logo (excluding partner logos)
    hdr = re.search(r"<(?:header|nav)\b[^>]*>.*?</(?:header|nav)>", html, re.I | re.S)
    chunk = hdr.group(0) if hdr else html[:35000]
    for m in re.finditer(r'<img\b[^>]*>', chunk, re.I):
        tag = m.group(0)
        sm = re.search(r'(?:data-src|src)=["\']([^"\']+)["\']', tag, re.I)
        if not sm:
            continue
        u = urllib.parse.urljoin(site_url, sm.group(1).strip())
        if u.startswith("data:"):
            continue
        low = (u + " " + tag).lower()
        if any(bad in low for bad in ("eazyply", "titan", "flag", "payment", "visa", "mastercard", "trustpilot", "plan_diagnosis")):
            continue
        if brand_kw.lower() in low or "logo" in low:
            out.append(u)

    # 2. Inline SVG inside <a ... href="/" ...> in header/nav
    for m in re.finditer(r'<a\b[^>]*href=["\'](?:/|' + re.escape(site_url.rstrip("/")) + r'/?)["\'][^>]*>(.*?)</a>', chunk, re.I | re.S):
        inner = m.group(1)
        sv = re.search(r"<svg\b[^>]*>.*?</svg>", inner, re.I | re.S)
        if sv and len(sv.group(0)) > 150:
            out.insert(0, "INLINE_SVG:" + sv.group(0))

    # 3. Full HTML search for filename containing brand_kw + logo
    for m in re.finditer(r'["\']([^"\']*' + re.escape(brand_kw) + r'[^"\']*(?:logo|brand)[^"\']*\.(?:svg|png|webp))["\']', html, re.I):
        out.append(urllib.parse.urljoin(site_url, m.group(1)))
    for m in re.finditer(r'["\']([^"\']*(?:logo|brand)[^"\']*' + re.escape(brand_kw) + r'[^"\']*\.(?:svg|png|webp))["\']', html, re.I):
        out.append(urllib.parse.urljoin(site_url, m.group(1)))

    # 4. apple-touch-icon / large icon fallback
    for m in re.finditer(r'<link\b[^>]*rel=["\'][^"\']*(?:apple-touch-icon|icon)[^"\']*["\'][^>]*>', html, re.I):
        tag = m.group(0)
        hm = re.search(r'href=["\']([^"\']+)["\']', tag, re.I)
        if hm:
            u = urllib.parse.urljoin(site_url, hm.group(1))
            if u.lower().endswith((".svg", ".png")):
                out.append(u)

    return list(dict.fromkeys(out))


def try_candidate(cand: str, out_png: Path) -> bool:
    if cand.startswith("INLINE_SVG:"):
        return render_svg_with_edge(cand[11:], out_png)
    b, ct = fetch_bytes(cand, timeout=12)
    if not b or len(b) < 200:
        return False
    if b.lstrip().startswith(b"<svg") or "svg" in ct.lower() or cand.lower().split("?")[0].endswith(".svg"):
        txt = b.decode("utf-8", errors="ignore")
        if "<svg" in txt:
            return render_svg_with_edge(txt, out_png)
        return False
    try:
        im = Image.open(io.BytesIO(b))
        if im.size[0] >= 96 and im.size[1] >= 28:
            return finalize_logo(im, out_png)
    except Exception:
        pass
    return False


TARGETS = [
    ("custom_sponsor_hostnownow", "HostNowNow", "https://www.hostnownow.com/", "hostnownow", ["HostNowNow logo"]),
    ("custom_sponsor_tfhost", "TFHost", "https://tfhost.ng/", "tfhost", ["TFHost logo"]),
    ("custom_sponsor_dynadot", "Dynadot", "https://www.dynadot.com/", "dynadot", ["Dynadot logo"]),
    ("custom_sponsor_namesilo", "NameSilo", "https://www.namesilo.com/", "namesilo", ["NameSilo logo"]),
    ("custom_sponsor_dreamhost", "DreamHost", "https://www.dreamhost.com/", "dreamhost", ["DreamHost logo"]),
    ("custom_sponsor_siteground", "SiteGround", "https://www.siteground.com/", "siteground", ["SiteGround logo"]),
    ("custom_sponsor_leaseweb", "Leaseweb", "https://www.leaseweb.com/", "leaseweb", ["Leaseweb logo"]),
    ("custom_sponsor_xserver", "XServer", "https://www.xserver.ne.jp/", "xserver", ["Xserver logo", "XServer logo"]),
    ("custom_sponsor_gabia", "Gabia", "https://www.gabia.com/", "gabia", ["Gabia logo"]),
]


def main():
    for sid, name, url, kw, wqueries in TARGETS:
        out_png = OUT_DIR / f"{sid}.png"
        cands = []
        for wq in wqueries:
            cands.extend(find_wiki_logo(wq))
        cands.extend(find_site_brand_urls(url, kw))
        ok = None
        for c in cands:
            if try_candidate(c, out_png):
                ok = c[:90]
                break
        print(f"{name:14s} => {ok or 'STILL_FAILED'} (tried {len(cands)})")

    # Rebuild preview contact sheet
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
