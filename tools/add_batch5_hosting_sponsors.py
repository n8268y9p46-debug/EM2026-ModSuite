import io
import json
import os
import re
import subprocess
import tempfile
import urllib.parse
import urllib.request
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(r".")
CUSTOM_JSON = ROOT / "config" / "custom_sponsors.json"
OUT_DIR = ROOT / "assets" / "sponsors_png"
OUT_DIR.mkdir(parents=True, exist_ok=True)

EDGE = r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
if not os.path.exists(EDGE):
    EDGE = r"C:\Program Files\Microsoft\Edge\Application\msedge.exe"

HEADERS = {
    "User-Agent": "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36",
    "Accept": "text/html,application/xhtml+xml,application/xml;q=0.9,image/svg+xml,image/png,*/*;q=0.8",
}

# 24 curated, non-duplicate Web Hosting & Domain Services sponsors
# (Cloudflare, DigitalOcean, Akamai already exist in vanilla)
BATCH5 = [
    # Mandatory 4 from user
    {
        "Id": "custom_sponsor_hostnownow",
        "Name": "HostNowNow",
        "Nick": "HostNowNow",
        "Country": "Nigeria",
        "Tier": "D",
        "Type": "Hosting",
        "DescriptionZh": "尼日利亚本土知名的域名注册与网站托管服务商，为非洲地区中小企业与开发者提供虚拟主机与云服务。",
        "DescriptionEn": "Nigerian web hosting and domain registration provider serving businesses and developers across Africa.",
        "sources": ["site:https://www.hostnownow.com/"],
    },
    {
        "Id": "custom_sponsor_tfhost",
        "Name": "TFHost",
        "Nick": "TFHost",
        "Country": "Nigeria",
        "Tier": "D",
        "Type": "Hosting",
        "DescriptionZh": "尼日利亚本土网站托管与域名注册商，以高性价比虚拟主机、云托管及本地化技术支持闻名。",
        "DescriptionEn": "Nigerian domain registrar and web hosting provider known for affordable cloud hosting and local support.",
        "sources": ["site:https://tfhost.ng/"],
    },
    {
        "Id": "custom_sponsor_spaceship",
        "Name": "Spaceship",
        "Nick": "Spaceship",
        "Country": "United States",
        "Tier": "B",
        "Type": "Hosting",
        "DescriptionZh": "Namecheap 推出的新一代域名注册与数字资产管理平台，以极具竞争力的域名定价与现代化极简交互著称。",
        "DescriptionEn": "Next-generation domain registrar and digital asset platform launched by Namecheap with modern UX and sharp pricing.",
        "sources": ["site:https://www.spaceship.com/"],
    },
    {
        "Id": "custom_sponsor_hostinger",
        "Name": "Hostinger",
        "Nick": "Hostinger",
        "Country": "Lithuania",
        "Tier": "A",
        "Type": "Hosting",
        "DescriptionZh": "全球领先的网站托管、VPS 与建站服务商，业务覆盖 150 多个国家，服务数百万创作者与企业站点。",
        "DescriptionEn": "Global web hosting, VPS, and website builder powerhouse serving millions of sites across 150+ countries.",
        "sources": ["si:hostinger", "site:https://www.hostinger.com/"],
    },
    # Global Tier A / B Hosting & Registrar Giants
    {
        "Id": "custom_sponsor_godaddy",
        "Name": "GoDaddy",
        "Nick": "GoDaddy",
        "Country": "United States",
        "Tier": "S",
        "Type": "Hosting",
        "DescriptionZh": "全球最大的域名注册与中小企业建站托管巨头，管理着全球数千万域名并长期活跃于顶级体育与赛事赞助。",
        "DescriptionEn": "World's largest domain registrar and SMB web hosting giant managing tens of millions of domains globally.",
        "sources": ["si:godaddy", "site:https://www.godaddy.com/"],
    },
    {
        "Id": "custom_sponsor_namecheap",
        "Name": "Namecheap",
        "Nick": "Namecheap",
        "Country": "United States",
        "Tier": "A",
        "Type": "Hosting",
        "DescriptionZh": "全球头部域名注册与主机服务商，以透明定价、免费隐私保护和开发者友好生态闻名。",
        "DescriptionEn": "Leading global domain registrar and web host renowned for transparent pricing and free WHOIS privacy.",
        "sources": ["si:namecheap", "site:https://www.namecheap.com/"],
    },
    {
        "Id": "custom_sponsor_ovhcloud",
        "Name": "OVHcloud",
        "Nick": "OVHcloud",
        "Country": "France",
        "Tier": "A",
        "Type": "Hosting",
        "DescriptionZh": "欧洲规模最大的云计算、独立服务器与域名托管巨头，拥有遍布全球的自建水冷数据中心。",
        "DescriptionEn": "Europe's largest cloud, dedicated server, and domain hosting provider operating global water-cooled data centers.",
        "sources": ["si:ovh", "site:https://www.ovhcloud.com/"],
    },
    {
        "Id": "custom_sponsor_ionos",
        "Name": "IONOS",
        "Nick": "IONOS",
        "Country": "Germany",
        "Tier": "A",
        "Type": "Hosting",
        "DescriptionZh": "德国老牌互联网基础设施与域名托管巨头（原 1&1），欧洲企业级云与建站市场核心服务商。",
        "DescriptionEn": "German internet infrastructure, cloud, and web hosting leader (formerly 1&1) serving European enterprises.",
        "sources": ["si:ionos", "site:https://www.ionos.com/"],
    },
    {
        "Id": "custom_sponsor_hetzner",
        "Name": "Hetzner",
        "Nick": "Hetzner",
        "Country": "Germany",
        "Tier": "A",
        "Type": "Hosting",
        "DescriptionZh": "德国极具口碑的独立服务器与云服务器提供商，以极致性价比和硬核数据中心运维闻名全球技术圈。",
        "DescriptionEn": "Renowned German dedicated server and cloud provider celebrated worldwide for raw performance per euro.",
        "sources": ["si:hetzner", "site:https://www.hetzner.com/"],
    },
    {
        "Id": "custom_sponsor_vultr",
        "Name": "Vultr",
        "Nick": "Vultr",
        "Country": "United States",
        "Tier": "B",
        "Type": "Hosting",
        "DescriptionZh": "全球化高频计算云服务器与裸金属托管服务商，在六大洲部署超过 30 个数据中心节点。",
        "DescriptionEn": "Global cloud compute and bare-metal hosting provider with 30+ data center locations across six continents.",
        "sources": ["si:vultr", "site:https://www.vultr.com/"],
    },
    {
        "Id": "custom_sponsor_porkbun",
        "Name": "Porkbun",
        "Nick": "Porkbun",
        "Country": "United States",
        "Tier": "B",
        "Type": "Hosting",
        "DescriptionZh": "以粉红小猪形象和极致低价闻名的口碑域名注册商，在开发者与极客社区中人气极高。",
        "DescriptionEn": "Beloved low-cost domain registrar famous for its pink pig mascot, transparent pricing, and developer love.",
        "sources": ["si:porkbun", "site:https://porkbun.com/"],
    },
    {
        "Id": "custom_sponsor_dynadot",
        "Name": "Dynadot",
        "Nick": "Dynadot",
        "Country": "United States",
        "Tier": "C",
        "Type": "Hosting",
        "DescriptionZh": "硅谷老牌域名注册与交易平台，以简洁高效的批量域名管理工具和域名拍卖市场著称。",
        "DescriptionEn": "Silicon Valley domain registrar and aftermarket platform known for clean bulk tools and domain auctions.",
        "sources": ["site:https://www.dynadot.com/"],
    },
    {
        "Id": "custom_sponsor_namesilo",
        "Name": "NameSilo",
        "Nick": "NameSilo",
        "Country": "United States",
        "Tier": "C",
        "Type": "Hosting",
        "DescriptionZh": "美国老牌批量域名注册商，以长期稳定的低续费价格与免费隐私保护深受站长青睐。",
        "DescriptionEn": "Established US domain registrar favored by webmasters for consistently low renewal rates and free privacy.",
        "sources": ["site:https://www.namesilo.com/"],
    },
    {
        "Id": "custom_sponsor_dreamhost",
        "Name": "DreamHost",
        "Nick": "DreamHost",
        "Country": "United States",
        "Tier": "B",
        "Type": "Hosting",
        "DescriptionZh": "创立于 1996 年的美国老牌独立网站托管与 WordPress 服务商，以开放互联网理念著称。",
        "DescriptionEn": "Independent US web hosting and WordPress provider founded in 1996, championing an open internet.",
        "sources": ["site:https://www.dreamhost.com/"],
    },
    {
        "Id": "custom_sponsor_bluehost",
        "Name": "Bluehost",
        "Nick": "Bluehost",
        "Country": "United States",
        "Tier": "B",
        "Type": "Hosting",
        "DescriptionZh": "WordPress 官方长期推荐的美国主流网站托管与域名服务商，服务全球数百万网站。",
        "DescriptionEn": "Major US web hosting and domain provider officially recommended by WordPress, powering millions of sites.",
        "sources": ["site:https://www.bluehost.com/"],
    },
    {
        "Id": "custom_sponsor_siteground",
        "Name": "SiteGround",
        "Nick": "SiteGround",
        "Country": "Bulgaria",
        "Tier": "B",
        "Type": "Hosting",
        "DescriptionZh": "欧洲知名高性能托管式 WordPress 与云主机服务商，以出色速度与全天候客服口碑闻名。",
        "DescriptionEn": "High-performance European managed WordPress and cloud hosting provider known for speed and support.",
        "sources": ["site:https://www.siteground.com/"],
    },
    {
        "Id": "custom_sponsor_infomaniak",
        "Name": "Infomaniak",
        "Nick": "Infomaniak",
        "Country": "Switzerland",
        "Tier": "B",
        "Type": "Hosting",
        "DescriptionZh": "瑞士领先的绿色能源云服务、域名注册与隐私邮件提供商，坚持 100% 瑞士本土数据托管。",
        "DescriptionEn": "Leading Swiss ethical cloud, domain, and privacy email provider powered by 100% renewable energy.",
        "sources": ["si:infomaniak", "site:https://www.infomaniak.com/"],
    },
    {
        "Id": "custom_sponsor_gandi",
        "Name": "Gandi",
        "Nick": "Gandi",
        "Country": "France",
        "Tier": "C",
        "Type": "Hosting",
        "DescriptionZh": "法国老牌域名注册与云主机服务商，以“No Bullshit”品牌口号和丰富的国家顶级域名闻名。",
        "DescriptionEn": "Veteran French domain registrar and cloud host famous for its 'No Bullshit' ethos and broad TLD catalog.",
        "sources": ["si:gandi", "site:https://www.gandi.net/"],
    },
    {
        "Id": "custom_sponsor_contabo",
        "Name": "Contabo",
        "Nick": "Contabo",
        "Country": "Germany",
        "Tier": "C",
        "Type": "Hosting",
        "DescriptionZh": "德国高性价比 VPS 与独立服务器服务商，以大内存大存储配置在全球开发者中广受欢迎。",
        "DescriptionEn": "German VPS and dedicated server host widely popular among developers for high-capacity, value-packed plans.",
        "sources": ["site:https://contabo.com/"],
    },
    {
        "Id": "custom_sponsor_scaleway",
        "Name": "Scaleway",
        "Nick": "Scaleway",
        "Country": "France",
        "Tier": "B",
        "Type": "Hosting",
        "DescriptionZh": "法国 Iliad 集团旗下的欧洲云计算与服务器基础设施服务商，专注主权云与 AI 算力托管。",
        "DescriptionEn": "European cloud and server infrastructure provider under Iliad Group focusing on sovereign cloud and AI compute.",
        "sources": ["si:scaleway", "site:https://www.scaleway.com/"],
    },
    {
        "Id": "custom_sponsor_leaseweb",
        "Name": "Leaseweb",
        "Nick": "Leaseweb",
        "Country": "Netherlands",
        "Tier": "B",
        "Type": "Hosting",
        "DescriptionZh": "荷兰老牌全球基础设施即服务（IaaS）与裸金属服务器托管商，为游戏与流媒体提供高带宽骨干网。",
        "DescriptionEn": "Dutch global IaaS and bare-metal hosting powerhouse providing high-bandwidth backbone for gaming and streaming.",
        "sources": ["site:https://www.leaseweb.com/"],
    },
    {
        "Id": "custom_sponsor_netcup",
        "Name": "netcup",
        "Nick": "netcup",
        "Country": "Germany",
        "Tier": "C",
        "Type": "Hosting",
        "DescriptionZh": "德国本土人气极高的根服务器（Root Server）、VPS 与域名托管服务商，以扎实的硬件性能著称。",
        "DescriptionEn": "Popular German root server, VPS, and domain hosting provider prized for rock-solid hardware performance.",
        "sources": ["si:netcup", "site:https://www.netcup.com/"],
    },
    {
        "Id": "custom_sponsor_xserver",
        "Name": "XServer",
        "Nick": "XServer",
        "Country": "Japan",
        "Tier": "B",
        "Type": "Hosting",
        "DescriptionZh": "日本市场占有率第一的高速虚拟主机与域名服务商，为日本海量网站与企业提供稳定托管。",
        "DescriptionEn": "Japan's #1 market-share high-speed web hosting and domain provider powering millions of Japanese websites.",
        "sources": ["site:https://www.xserver.ne.jp/"],
    },
    {
        "Id": "custom_sponsor_gabia",
        "Name": "Gabia",
        "Nick": "Gabia",
        "Country": "South Korea",
        "Tier": "C",
        "Type": "Hosting",
        "DescriptionZh": "韩国代表性的域名注册、云主机与企业邮箱服务商，长期领跑韩国本土域名与托管市场。",
        "DescriptionEn": "Leading South Korean domain registrar, cloud hosting, and enterprise groupware provider.",
        "sources": ["site:https://www.gabia.com/"],
    },
]

# Brand accent colors for SimpleIcons monochrome SVGs so they look authentic & vibrant on dark UI
SI_COLORS = {
    "hostinger": "#673DE6",
    "godaddy": "#1BDBDB",
    "namecheap": "#DE3723",
    "ovh": "#3898FF",
    "ionos": "#2E7CF6",
    "hetzner": "#D50C2D",
    "vultr": "#007BFC",
    "porkbun": "#F1787D",
    "infomaniak": "#0098FF",
    "gandi": "#4FA8FF",
    "scaleway": "#9A6BFF",
    "netcup": "#00A5B5",
}


def fetch_bytes(url: str, timeout: int = 12) -> tuple[bytes | None, str]:
    try:
        req = urllib.request.Request(url, headers=HEADERS)
        with urllib.request.urlopen(req, timeout=timeout) as resp:
            ctype = resp.headers.get("Content-Type", "")
            return resp.read(), ctype
    except Exception:
        return None, ""


def render_svg_with_edge(svg_text: str, out_png: Path, color_override: str | None = None) -> bool:
    if color_override:
        # Inject fill on <svg> if monochrome simpleicon
        if 'fill="' not in svg_text[:300]:
            svg_text = svg_text.replace("<svg ", f'<svg fill="{color_override}" ', 1)
    html = f"""<!doctype html>
<html><head><meta charset="utf-8"><style>
html,body{{margin:0;padding:0;width:512px;height:512px;background:transparent;display:flex;align-items:center;justify-content:center;overflow:hidden;}}
svg{{max-width:440px;max-height:440px;width:440px;height:440px;object-fit:contain;}}
</style></head><body>{svg_text}</body></html>"""
    with tempfile.TemporaryDirectory() as td:
        html_path = Path(td) / "logo.html"
        raw_png = Path(td) / "raw.png"
        html_path.write_text(html, encoding="utf-8")
        cmd = [
            EDGE,
            "--headless=new",
            "--disable-gpu",
            "--hide-scrollbars",
            "--default-background-color=00000000",
            "--window-size=512,512",
            f"--screenshot={raw_png}",
            html_path.as_uri(),
        ]
        subprocess.run(cmd, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=20)
        if not raw_png.exists():
            return False
        img = Image.open(raw_png).convert("RGBA")
        return finalize_logo(img, out_png)


def finalize_logo(img: Image.Image, out_png: Path) -> bool:
    img = img.convert("RGBA")
    # If opaque background (all 4 corners alpha > 240 and similar color), flood-remove corner bg
    w, h = img.size
    if w < 32 or h < 32:
        return False
    px = img.load()
    corners = [px[0, 0], px[w - 1, 0], px[0, h - 1], px[w - 1, h - 1]]
    if all(c[3] > 235 for c in corners):
        # Check if corners are nearly uniform (solid background)
        c0 = corners[0]
        if all(sum(abs(c[i] - c0[i]) for i in range(3)) < 45 for c in corners):
            # Border flood fill background removal
            from collections import deque
            visited = [[False] * w for _ in range(h)]
            q = deque()
            for x in range(w):
                q.append((x, 0))
                q.append((x, h - 1))
            for y in range(h):
                q.append((0, y))
                q.append((w - 1, y))
            bg = c0[:3]
            while q:
                x, y = q.popleft()
                if x < 0 or x >= w or y < 0 or y >= h or visited[y][x]:
                    continue
                visited[y][x] = True
                r, g, b, a = px[x, y]
                dist = abs(r - bg[0]) + abs(g - bg[1]) + abs(b - bg[2])
                if dist < 55:
                    px[x, y] = (r, g, b, 0)
                    q.append((x + 1, y))
                    q.append((x - 1, y))
                    q.append((x, y + 1))
                    q.append((x, y - 1))

    # Crop to non-transparent bbox
    bbox = img.getbbox()
    if not bbox:
        return False
    cropped = img.crop(bbox)
    cw, ch = cropped.size
    if cw < 16 or ch < 16:
        return False

    # Check if logo is super dark (low luminance on dark UI) -> lift dark pixels gently
    cpx = cropped.load()
    opaque = 0
    lum_sum = 0.0
    for y in range(ch):
        for x in range(cw):
            r, g, b, a = cpx[x, y]
            if a > 80:
                opaque += 1
                lum_sum += 0.299 * r + 0.587 * g + 0.114 * b
    if opaque > 0 and (lum_sum / opaque) < 55:
        # Very dark logo -> invert/brighten near-black pixels to crisp white while preserving saturated colors
        for y in range(ch):
            for x in range(cw):
                r, g, b, a = cpx[x, y]
                if a > 10:
                    mx, mn = max(r, g, b), min(r, g, b)
                    if mx < 95 and (mx - mn) < 35:
                        cpx[x, y] = (242, 245, 250, a)

    # Fit into 512x512 with generous padding (max 430px)
    scale = min(430.0 / cw, 430.0 / ch)
    nw, nh = max(1, int(round(cw * scale))), max(1, int(round(ch * scale)))
    resized = cropped.resize((nw, nh), Image.Resampling.LANCZOS)
    canvas = Image.new("RGBA", (512, 512), (0, 0, 0, 0))
    canvas.paste(resized, ((512 - nw) // 2, (512 - nh) // 2), resized)
    canvas.save(out_png, "PNG")
    return True


def scrape_site_logo(site_url: str, out_png: Path) -> str | None:
    data, _ = fetch_bytes(site_url, timeout=12)
    if not data:
        return None
    html = data.decode("utf-8", errors="ignore")

    # 1. Look for img/link/svg logo candidates in HTML
    candidates = []
    # Match <img ... src="..."> where src or alt or class mentions logo
    for m in re.finditer(r'<img\b[^>]*>', html, re.I):
        tag = m.group(0)
        if re.search(r'logo|brand', tag, re.I):
            sm = re.search(r'(?:data-src|src)=["\']([^"\']+)["\']', tag, re.I)
            if sm:
                u = urllib.parse.urljoin(site_url, sm.group(1).strip())
                if not u.startswith("data:"):
                    candidates.append(u)

    # Also check header inline <svg> if big enough
    header_m = re.search(r'<(?:header|nav)\b[^>]*>.*?</(?:header|nav)>', html, re.I | re.S)
    inline_svgs = []
    if header_m:
        for sm in re.finditer(r'<svg\b[^>]*>.*?</svg>', header_m.group(0), re.I | re.S):
            s = sm.group(0)
            if len(s) > 250 and len(s) < 60000:
                inline_svgs.append(s)

    # Try downloaded image candidates first (prefer svg, then png/webp)
    candidates.sort(key=lambda u: (0 if ".svg" in u.lower() else 1 if ".png" in u.lower() else 2))
    seen = set()
    for u in candidates:
        if u in seen:
            continue
        seen.add(u)
        b, ct = fetch_bytes(u, timeout=10)
        if not b or len(b) < 200:
            continue
        if b.lstrip().startswith(b"<svg") or "svg" in ct.lower() or u.lower().endswith(".svg"):
            txt = b.decode("utf-8", errors="ignore")
            if "<svg" in txt:
                if render_svg_with_edge(txt, out_png):
                    return f"site-svg:{u}"
        else:
            try:
                im = Image.open(io.BytesIO(b))
                if im.size[0] >= 64 and im.size[1] >= 24:
                    if finalize_logo(im, out_png):
                        return f"site-img:{u}"
            except Exception:
                pass

    # Fallback: try inline header SVG
    for s in inline_svgs[:3]:
        if render_svg_with_edge(s, out_png):
            return "site-inline-svg"

    return None


def fetch_simpleicon_with_wordmark(slug: str, display_name: str, out_png: Path) -> bool:
    url = f"https://cdn.simpleicons.org/{slug}"
    b, _ = fetch_bytes(url, timeout=10)
    if not b or b"<svg" not in b:
        return False
    svg = b.decode("utf-8", errors="ignore")
    color = SI_COLORS.get(slug, "#FFFFFF")
    # Render icon + crisp official brand name below or beside it? Wait: pure icon looks super clean on 3D jerseys & cards!
    # Let's render pure high-res official SVG mark in its official brand color!
    return render_svg_with_edge(svg, out_png, color_override=color)


def main():
    # 1. Update custom_sponsors.json
    existing = json.loads(CUSTOM_JSON.read_text(encoding="utf-8"))
    by_id = {x["Id"]: x for x in existing}
    added = 0
    for item in BATCH5:
        rec = {k: v for k, v in item.items() if k != "sources"}
        if rec["Id"] in by_id:
            by_id[rec["Id"]].update(rec)
        else:
            existing.append(rec)
            by_id[rec["Id"]] = rec
            added += 1
    CUSTOM_JSON.write_text(json.dumps(existing, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"Updated custom_sponsors.json: +{added} new (total={len(existing)})")

    # 2. Fetch & render official logos
    results = []
    for item in BATCH5:
        sid = item["Id"]
        name = item["Name"]
        out_png = OUT_DIR / f"{sid}.png"
        ok_src = None
        for src in item["sources"]:
            if src.startswith("si:"):
                slug = src[3:]
                if fetch_simpleicon_with_wordmark(slug, name, out_png):
                    ok_src = src
                    break
            elif src.startswith("site:"):
                res = scrape_site_logo(src[5:], out_png)
                if res:
                    ok_src = res
                    break
        print(f"  {name:16s} => {ok_src or 'FAILED'}")
        results.append((sid, name, ok_src))

    # 3. Generate contact sheet preview (6x4)
    cols, rows = 6, 4
    cell = 200
    sheet = Image.new("RGB", (cols * cell, rows * cell), (22, 28, 42))
    draw = ImageDraw.Draw(sheet)
    for idx, (sid, name, src) in enumerate(results):
        r, c = divmod(idx, cols)
        x0, y0 = c * cell, r * cell
        draw.rectangle([x0 + 4, y0 + 4, x0 + cell - 4, y0 + cell - 4], outline=(55, 68, 92), width=1)
        p = OUT_DIR / f"{sid}.png"
        if p.exists():
            im = Image.open(p).convert("RGBA").resize((140, 140), Image.Resampling.LANCZOS)
            sheet.paste(im, (x0 + 30, y0 + 16), im)
        draw.text((x0 + 12, y0 + cell - 26), f"{name} [{'OK' if src else 'MISS'}]", fill=(225, 235, 245))
    preview_path = ROOT / "assets" / "batch5_hosting_preview.png"
    sheet.save(preview_path, "PNG")
    print(f"Saved preview: {preview_path}")


if __name__ == "__main__":
    main()
