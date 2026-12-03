import io
import os
import urllib.parse
from pathlib import Path
from PIL import Image
import sys

sys.path.insert(0, r".\tools")
from realize_vanilla_logos_and_backfill import finalize_rgba, render_svg_resvg
from fetch_remaining_117_logos import fetch_polite

ROOT = Path(r".")
OUT = ROOT / "assets" / "sponsors_png"

# Remove 4 false-positive Wikimedia matches immediately
for bad in ["123", "252", "341", "custom_sponsor_bingx"]:
    p = OUT / f"{bad}.png"
    if p.exists():
        p.unlink()
        print("Removed bad match:", p.name)

# Direct exact Wikimedia FilePath URLs for Lay's, SF Express, Amazon Logistics, Tangem, CoreWeave, BingX
EXACT_FILES = [
    ("123", "https://commons.wikimedia.org/wiki/Special:FilePath/Lay%27s_logo_2019.svg"),
    ("341", "https://commons.wikimedia.org/wiki/Special:FilePath/SF_Express_Logo.svg"),
    ("323", "https://commons.wikimedia.org/wiki/Special:FilePath/Amazon_logo.svg"),
    ("192", "https://commons.wikimedia.org/wiki/Special:FilePath/DraftKings_logo.svg"),
    ("190", "https://commons.wikimedia.org/wiki/Special:FilePath/MGM_Resorts_International_logo.svg"),
    ("custom_sponsor_bingx", "https://commons.wikimedia.org/wiki/Special:FilePath/BingX_logo.svg"),
    ("custom_sponsor_tangem", "https://commons.wikimedia.org/wiki/Special:FilePath/Tangem_logo.svg"),
    ("custom_sponsor_coreweave", "https://commons.wikimedia.org/wiki/Special:FilePath/CoreWeave_logo.svg"),
]

# Also fallback direct official favicons/brand marks for Tangem/CoreWeave/BingX via Google high-res 256px if wiki doesn't have them
DOMAIN_FALLBACK = {
    "custom_sponsor_bingx": "https://www.google.com/s2/favicons?domain=bingx.com&sz=256",
    "custom_sponsor_tangem": "https://www.google.com/s2/favicons?domain=tangem.com&sz=256",
    "custom_sponsor_coreweave": "https://www.google.com/s2/favicons?domain=coreweave.com&sz=256",
}

for sid, url in EXACT_FILES:
    out_p = OUT / f"{sid}.png"
    b, ct = fetch_polite(url, timeout=12, retries=1)
    ok = False
    if b and len(b) > 200:
        if b.lstrip().startswith(b"<svg") or "svg" in ct.lower() or url.lower().endswith(".svg"):
            ok = render_svg_resvg(b.decode("utf-8", errors="ignore"), out_p)
        else:
            try:
                ok = finalize_rgba(Image.open(io.BytesIO(b)), out_p)
            except Exception:
                pass
    if not ok and sid in DOMAIN_FALLBACK:
        fb, _ = fetch_polite(DOMAIN_FALLBACK[sid], timeout=10, retries=0)
        if fb:
            try:
                ok = finalize_rgba(Image.open(io.BytesIO(fb)), out_p)
            except Exception:
                pass
    print(f"  {sid:26s} => {'OK' if ok else 'SKIP'}")
