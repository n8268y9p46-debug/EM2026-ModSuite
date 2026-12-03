import io
import json
import os
import re
import subprocess
import time
import urllib.parse
from pathlib import Path
from PIL import Image, ImageDraw
import sys

sys.path.insert(0, r".\tools")
from realize_vanilla_logos_and_backfill import finalize_rgba, render_svg_resvg
from fetch_remaining_117_logos import fetch_polite, try_wiki

ROOT = Path(r".")
OUT_DIR = ROOT / "assets" / "sponsors_png"
EDGE = r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
if not os.path.exists(EDGE):
    EDGE = r"C:\Program Files\Microsoft\Edge\Application\msedge.exe"

# Exact Wikimedia queries or official websites for the remaining 34
EXACT_PLAN = [
    ("27", "Noctua", ["wiki:Noctua logo", "dom:https://noctua.at/"]),
    ("36", "Turtle Beach", ["wiki:Turtle Beach Corporation logo", "dom:https://www.turtlebeach.com/"]),
    ("39", "ROCCAT", ["wiki:Roccat logo", "si:roccat"]),
    ("41", "Wooting", ["dom:https://wooting.io/"]),
    ("42", "Endgame Gear", ["dom:https://www.endgamegear.com/"]),
    ("45", "MSI Clutch", ["si:msi"]),
    ("46", "ASUS TUF Gaming", ["wiki:ASUS TUF Gaming logo", "si:asus"]),
    ("49", "SCUF Gaming", ["wiki:Scuf Gaming logo", "dom:https://scufgaming.com/"]),
    ("51", "Stream Deck", ["si:elgato"]),
    ("112", "Mondelēz", ["wiki:Mondelez International logo"]),
    ("123", "Lay's", ["wiki:Lays logo"]),
    ("158", "Grovemade", ["dom:https://grovemade.com/"]),
    ("161", "Muuto", ["wiki:Muuto logo", "dom:https://www.muuto.com/"]),
    ("190", "MGM Resorts", ["wiki:MGM Resorts International logo"]),
    ("191", "Flutter Entertainment", ["wiki:Flutter Entertainment logo"]),
    ("192", "DraftKings", ["wiki:DraftKings logo"]),
    ("194", "GG.BET", ["wiki:GG.BET logo", "dom:https://gg.bet/"]),
    ("198", "CS.MONEY", ["dom:https://cs.money/"]),
    ("207", "Thunderpick", ["dom:https://thunderpick.io/"]),
    ("209", "Roobet", ["wiki:Roobet logo", "dom:https://roobet.com/"]),
    ("211", "LeoVegas", ["wiki:LeoVegas logo"]),
    ("215", "Duelbits", ["dom:https://duelbits.com/"]),
    ("216", "Skinport", ["dom:https://skinport.com/"]),
    ("252", "iRacing", ["wiki:iRacing logo", "dom:https://www.iracing.com/"]),
    ("293", "Jaguar", ["wiki:Jaguar Cars logo", "si:jaguar"]),
    ("310", "Dove MenCare", ["wiki:Dove logo"]),
    ("318", "Degree", ["wiki:Rexona logo", "wiki:Degree deodorant logo"]),
    ("323", "Amazon Logistics", ["si:amazon"]),
    ("330", "Kuehne+Nagel", ["wiki:Kuehne Nagel logo"]),
    ("338", "ShipBob", ["dom:https://www.shipbob.com/"]),
    ("341", "SF Express", ["wiki:SF Express logo"]),
    ("custom_sponsor_tangem", "Tangem", ["dom:https://tangem.com/"]),
    ("custom_sponsor_coreweave", "CoreWeave", ["dom:https://www.coreweave.com/"]),
    ("custom_sponsor_bingx", "BingX", ["wiki:BingX logo", "dom:https://bingx.com/"]),
]


def try_dom(url: str, out_png: Path) -> bool:
    try:
        dom = subprocess.check_output(
            [EDGE, "--headless=new", "--disable-gpu", "--dump-dom", url],
            stderr=subprocess.DEVNULL,
            timeout=16,
        ).decode("utf-8", errors="ignore")
    except Exception:
        return False
    hdr = re.search(r"<(?:header|nav)\b[^>]*>.*?</(?:header|nav)>", dom, re.I | re.S)
    chunk = hdr.group(0) if hdr else dom[:50000]
    # Inline SVG in header
    for m in re.finditer(r"<svg\b[^>]*>.*?</svg>", chunk, re.I | re.S):
        s = m.group(0)
        if 180 < len(s) < 60000:
            if render_svg_resvg(s, out_png):
                return True
    # Img in header
    for m in re.finditer(r'<img\b[^>]*src=["\']([^"\']+)["\'][^>]*>', chunk, re.I):
        u = m.group(1)
        if u.startswith("data:"):
            continue
        full = urllib.parse.urljoin(url, u)
        if "logo" in m.group(0).lower() or "brand" in m.group(0).lower():
            fb, ct = fetch_polite(full, timeout=10, retries=0)
            if not fb or len(fb) < 200:
                continue
            if fb.lstrip().startswith(b"<svg") or "svg" in ct.lower() or full.lower().split("?")[0].endswith(".svg"):
                if render_svg_resvg(fb.decode("utf-8", errors="ignore"), out_png):
                    return True
            else:
                try:
                    im = Image.open(io.BytesIO(fb))
                    if im.size[0] >= 64 and finalize_rgba(im, out_png):
                        return True
                except Exception:
                    pass
    return False


def main():
    ok_cnt = 0
    still = []
    for sid, name, steps in EXACT_PLAN:
        out_png = OUT_DIR / f"{sid}.png"
        if out_png.exists() and out_png.stat().st_size > 1500:
            ok_cnt += 1
            continue
        hit = None
        for st in steps:
            if st.startswith("si:"):
                slug = st[3:]
                fb, _ = fetch_polite(f"https://cdn.simpleicons.org/{slug}", timeout=10, retries=0)
                if fb and b"<svg" in fb and render_svg_resvg(fb.decode("utf-8", errors="ignore"), out_png, fill_hex="#F0F4FA"):
                    hit = st
                    break
            elif st.startswith("wiki:"):
                r = try_wiki(st[5:], out_png)
                if r:
                    hit = r
                    break
            elif st.startswith("dom:"):
                if try_dom(st[4:], out_png):
                    hit = st
                    break
        if hit:
            ok_cnt += 1
            print(f"  OK  {name:22s} => {hit}")
        else:
            still.append((sid, name))
            print(f"  --  {name:22s} => fallback to vanilla")
    print(f"Pass 3 finished: {ok_cnt}/{len(EXACT_PLAN)} resolved, {len(still)} still missing")

    # Generate 20-logo BEFORE/AFTER verification sample (same 20 IDs!)
    sheet = Image.new("RGB", (5 * 140, 4 * 140), (20, 26, 40))
    d = ImageDraw.Draw(sheet)
    for i, sid in enumerate([1, 2, 3, 4, 5, 28, 55, 56, 83, 85, 111, 113, 163, 164, 173, 271, 274, 279, 324, 326]):
        r, c = divmod(i, 5)
        p = OUT_DIR / f"{sid}.png"
        if p.exists():
            im = Image.open(p).convert("RGBA")
            im.thumbnail((110, 110))
            sheet.paste(im, (c * 140 + 15, r * 140 + 10), im)
        d.text((c * 140 + 8, r * 140 + 120), str(sid), fill=(220, 230, 245))
    sheet.save(ROOT / "assets" / "vanilla_sample_20_REAL.png")
    print("Saved vanilla_sample_20_REAL.png")


if __name__ == "__main__":
    main()
