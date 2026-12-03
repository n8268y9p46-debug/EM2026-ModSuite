import io
import json
import os
import re
import subprocess
import urllib.parse
from pathlib import Path
from PIL import Image
import sys

sys.path.insert(0, r".\tools")
from add_batch5_hosting_sponsors import finalize_logo, render_svg_with_edge, fetch_bytes

ROOT = Path(r".")
CUSTOM_JSON = ROOT / "config" / "custom_sponsors.json"
OUT_DIR = ROOT / "assets" / "sponsors_png"
EDGE = r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
if not os.path.exists(EDGE):
    EDGE = r"C:\Program Files\Microsoft\Edge\Application\msedge.exe"


def main():
    # 1. Inspect gemmy-ai.com / jimmy-ai.com for rebrand & new logo
    logo_ok = False
    out_png = OUT_DIR / "custom_sponsor_gemmy.png"
    for url in ["https://gemmy-ai.com/", "https://jimmy-ai.com/", "https://jimmy-ai.app/"]:
        try:
            dom = subprocess.check_output(
                [EDGE, "--headless=new", "--disable-gpu", "--dump-dom", url],
                stderr=subprocess.DEVNULL,
                timeout=18,
            ).decode("utf-8", errors="ignore")
            t = re.search(r"<title[^>]*>(.*?)</title>", dom, re.I | re.S)
            print(f"{url} => title={t.group(1).strip() if t else 'NONE'} len={len(dom)}")
            # Look for logo img or inline svg in header
            hdr = re.search(r"<(?:header|nav)\b[^>]*>.*?</(?:header|nav)>", dom, re.I | re.S)
            chunk = hdr.group(0) if hdr else dom[:40000]
            imgs = re.findall(r'<img\b[^>]*src=["\']([^"\']+)["\'][^>]*>', chunk, re.I)
            for u in imgs:
                if u.startswith("data:"):
                    continue
                full = urllib.parse.urljoin(url, u)
                if any(k in full.lower() for k in ("logo", "jimmy", "gemmy", "brand")):
                    print("  found logo img:", full)
                    b, ct = fetch_bytes(full, timeout=10)
                    if b:
                        if b.lstrip().startswith(b"<svg") or "svg" in ct.lower() or full.lower().endswith(".svg"):
                            if render_svg_with_edge(b.decode("utf-8", errors="ignore"), out_png):
                                logo_ok = True
                                break
                        else:
                            try:
                                im = Image.open(io.BytesIO(b))
                                if im.size[0] >= 48 and finalize_logo(im, out_png):
                                    logo_ok = True
                                    break
                            except Exception:
                                pass
            if logo_ok:
                break
            svgs = re.findall(r"<svg\b[^>]*>.*?</svg>", chunk, re.I | re.S)
            for sv in svgs:
                if 200 < len(sv) < 60000:
                    if render_svg_with_edge(sv, out_png):
                        print("  used header inline svg from", url)
                        logo_ok = True
                        break
            if logo_ok:
                break
        except Exception as e:
            print(f"  {url} err: {e}")

    # 2. Update Gemmy AI -> Jimmy AI in custom_sponsors.json (keep Id custom_sponsor_gemmy for save compatibility!)
    data = json.loads(CUSTOM_JSON.read_text(encoding="utf-8"))
    for sp in data:
        if sp.get("Id") == "custom_sponsor_gemmy" or sp.get("Name", "").lower().startswith("gemmy"):
            sp["Name"] = "Jimmy AI"
            sp["Nick"] = "Jimmy AI"
            sp["DescriptionZh"] = "面向大众与开发者的第三方 AI 聚合与对话服务平台（原名 Gemmy AI，现已正式更名为 Jimmy AI）。"
            sp["DescriptionEn"] = "Third-party AI assistant and model aggregation platform (formerly Gemmy AI, rebranded as Jimmy AI)."
            print("Updated custom_sponsors.json entry -> Jimmy AI")
    CUSTOM_JSON.write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding="utf-8")
    print("Jimmy AI logo updated:", logo_ok)


if __name__ == "__main__":
    main()
