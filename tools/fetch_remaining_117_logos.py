import concurrent.futures
import io
import json
import re
import time
import urllib.parse
import urllib.request
from pathlib import Path
from PIL import Image
import sys

sys.path.insert(0, r".\tools")
from realize_vanilla_logos_and_backfill import finalize_rgba, render_svg_resvg

ROOT = Path(r".")
OUT_DIR = ROOT / "assets" / "sponsors_png"
MISSES_PATH = ROOT / "tools" / "vanilla_logo_misses.json"

HEADERS = {
    "User-Agent": "EM2026AtlasBot/1.1 (https://example.org/em2026; polite-fetch)",
    "Accept": "*/*",
}

# Known official brand domains for brands that might not have Wikimedia SVGs
BRAND_DOMAINS = {
    "Noctua": "noctua.at",
    "Turtle Beach": "turtlebeach.com",
    "BenQ": "benq.com",
    "ROCCAT": "roccat.com",
    "Wooting": "wooting.io",
    "Endgame Gear": "endgamegear.com",
    "Finalmouse": "finalmouse.com",
    "MSI Clutch": "msi.com",
    "ASUS TUF Gaming": "asus.com",
    "SCUF Gaming": "scufgaming.com",
    "Stream Deck": "elgato.com",
    "G FUEL": "gfuel.com",
    "Huel": "huel.com",
    "Secretlab": "secretlab.co",
    "Nanoleaf": "nanoleaf.me",
    "Therabody": "therabody.com",
    "Fellow": "fellowproducts.com",
    "Ember": "ember.com",
    "Grovemade": "grovemade.com",
    "Muuto": "muuto.com",
    "Tangem": "tangem.com",
    "AndaSeat": "andaseat.com",
    "KTC": "ktcplay.com",
    "Colorful": "colorful.cn",
    "Sapphire": "sapphiretech.com",
    "TeamGroup": "teamgroupinc.com",
    "Emsisoft": "emsisoft.com",
    "VIPRE": "vipre.com",
    "BingX": "bingx.com",
    "GLS": "gls-group.com",
    "Dr Pepper": "drpepper.com",
    "GG.BET": "gg.bet",
    "CS.MONEY": "cs.money",
    "DMarket": "dmarket.com",
    "Skinport": "skinport.com",
    "Aimlabs": "aimlabs.com",
    "Rivalry": "rivalry.com",
    "Thunderpick": "thunderpick.io",
    "Midnite": "midnite.com",
    "Roobet": "roobet.com",
    "Duelbits": "duelbits.com",
    "Vave": "vave.com",
    "BetBoom": "betboom.com",
    "ShipBob": "shipbob.com",
}


def fetch_polite(url: str, timeout: int = 12, retries: int = 2):
    for attempt in range(retries + 1):
        try:
            req = urllib.request.Request(url, headers=HEADERS)
            with urllib.request.urlopen(req, timeout=timeout) as r:
                return r.read(), r.headers.get("Content-Type", "")
        except urllib.error.HTTPError as e:
            if e.code == 429 and attempt < retries:
                time.sleep(1.8 * (attempt + 1))
                continue
            return None, ""
        except Exception:
            return None, ""
    return None, ""


def try_wiki(name: str, out_png: Path) -> str | None:
    # Try exact English Wikipedia / Wikimedia Commons logo search
    clean_q = re.sub(r"['’]", "", name)
    q = urllib.parse.quote(f"{clean_q} logo")
    wb, _ = fetch_polite(
        f"https://commons.wikimedia.org/w/api.php?action=query&list=search&srsearch={q}&srnamespace=6&format=json&srlimit=6",
        timeout=12,
    )
    if not wb:
        return None
    try:
        j = json.loads(wb.decode("utf-8", errors="ignore"))
        titles = [it["title"] for it in j.get("query", {}).get("search", [])]
        titles.sort(key=lambda t: (0 if t.lower().endswith(".svg") else 1 if t.lower().endswith(".png") else 2))
        toks = [re.sub(r"[^a-z0-9]", "", w.lower()) for w in clean_q.split() if len(re.sub(r"[^a-z0-9]", "", w)) >= 2]
        for t in titles[:5]:
            if not t.lower().endswith((".svg", ".png")):
                continue
            t_norm = re.sub(r"[^a-z0-9]", "", t.lower())
            if toks and not any(tok in t_norm for tok in toks[:2]):
                continue
            fn = t.replace("File:", "").replace(" ", "_")
            fu = f"https://commons.wikimedia.org/wiki/Special:FilePath/{urllib.parse.quote(fn)}"
            fb, ct = fetch_polite(fu, timeout=14)
            if not fb or len(fb) < 200:
                continue
            if t.lower().endswith(".svg") or fb.lstrip().startswith(b"<svg"):
                if render_svg_resvg(fb.decode("utf-8", errors="ignore"), out_png):
                    return f"wiki-svg:{fn[:28]}"
            else:
                try:
                    im = Image.open(io.BytesIO(fb))
                    if im.size[0] >= 80 and finalize_rgba(im, out_png):
                        return f"wiki-png:{fn[:28]}"
                except Exception:
                    pass
    except Exception:
        pass
    return None


def try_site_logo(name: str, out_png: Path) -> str | None:
    dom = BRAND_DOMAINS.get(name)
    if not dom:
        slug = re.sub(r"[^a-z0-9]", "", name.lower())
        if len(slug) >= 3:
            dom = f"{slug}.com"
        else:
            return None
    url = f"https://www.{dom}/"
    b, _ = fetch_polite(url, timeout=10, retries=0)
    if not b:
        url = f"https://{dom}/"
        b, _ = fetch_polite(url, timeout=10, retries=0)
    if not b:
        return None
    html = b.decode("utf-8", errors="ignore")
    hdr = re.search(r"<(?:header|nav)\b[^>]*>.*?</(?:header|nav)>", html, re.I | re.S)
    chunk = hdr.group(0) if hdr else html[:35000]
    cands = []
    for m in re.finditer(r'<img\b[^>]*>', chunk, re.I):
        tag = m.group(0)
        if "logo" in tag.lower():
            sm = re.search(r'(?:data-src|src)=["\']([^"\']+)["\']', tag, re.I)
            if sm and not sm.group(1).startswith("data:"):
                cands.append(urllib.parse.urljoin(url, sm.group(1).strip()))
    for c in list(dict.fromkeys(cands))[:4]:
        fb, ct = fetch_polite(c, timeout=10, retries=0)
        if not fb or len(fb) < 200:
            continue
        if fb.lstrip().startswith(b"<svg") or "svg" in ct.lower() or c.lower().split("?")[0].endswith(".svg"):
            if render_svg_resvg(fb.decode("utf-8", errors="ignore"), out_png):
                return f"site-svg:{dom}"
        else:
            try:
                im = Image.open(io.BytesIO(fb))
                if im.size[0] >= 80 and im.size[1] >= 24 and finalize_rgba(im, out_png):
                    return f"site-img:{dom}"
            except Exception:
                pass
    return None


def main():
    misses = json.loads(MISSES_PATH.read_text(encoding="utf-8"))
    print(f"Pass 2 polite fetch for {len(misses)} remaining brands...")
    ok_wiki, ok_site, still_miss = 0, 0, []

    def work(item):
        sid, name = item
        out_png = OUT_DIR / f"{sid}.png"
        if out_png.exists() and out_png.stat().st_size > 1500:
            return sid, name, "cached"
        time.sleep(0.15)
        r = try_wiki(name, out_png)
        if r:
            return sid, name, r
        r = try_site_logo(name, out_png)
        if r:
            return sid, name, r
        return sid, name, "MISS"

    # Low concurrency (4 workers) so Wikimedia never 429s!
    with concurrent.futures.ThreadPoolExecutor(max_workers=4) as ex:
        for sid, name, res in ex.map(work, misses):
            if res.startswith("wiki"):
                ok_wiki += 1
            elif res.startswith("site"):
                ok_site += 1
            elif res == "MISS":
                still_miss.append((sid, name))

    print(f"Pass 2 DONE: wiki={ok_wiki}, site={ok_site}, still_miss={len(still_miss)}")
    print("Remaining misses:", still_miss[:40])
    MISSES_PATH.write_text(json.dumps(still_miss, ensure_ascii=False, indent=2), encoding="utf-8")


if __name__ == "__main__":
    main()
