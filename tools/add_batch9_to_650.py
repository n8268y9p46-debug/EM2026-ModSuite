import concurrent.futures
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
from realize_vanilla_logos_and_backfill import finalize_rgba, render_svg_resvg, lift_hex_for_dark_bg
from fetch_remaining_117_logos import fetch_polite, try_wiki

ROOT = Path(r".")
CS_PATH = ROOT / "config" / "custom_sponsors.json"
TO_PATH = ROOT / "config" / "sponsors_tier_overrides.json"
OUT_DIR = ROOT / "assets" / "sponsors_png"
URLS_EXTRA = ROOT / "tools" / "extra_urls_batch9.json"

# 1. Update 4 vanilla hardware brands D -> B
to = json.loads(TO_PATH.read_text(encoding="utf-8"))
for k in ["Cooler Master", "Thermaltake", "NZXT", "Noctua"]:
    to[k] = "B"
TO_PATH.write_text(json.dumps(to, ensure_ascii=False, indent=2), encoding="utf-8")
print("Updated vanilla overrides: Cooler Master, Thermaltake, NZXT, Noctua -> B")

# 2. 50 new brands (18 user PC DIY + 32 curated hardware & heavy industry = EXACT 650 total!)
BATCH9_50 = [
    # --- User's 12 C-tier PC DIY ---
    ("custom_sponsor_gamemax", "GAMEMAX", "游戏帝国", "China", "C", "Hardware",
     "专注高性价比电竞机箱、电源与散热器产品的 PC 硬件品牌，在入门与主流装机市场出货量可观。",
     "https://www.gamemaxpc.com/", "gamemaxpc.com", None),
    ("custom_sponsor_palit", "Palit", "同德", "Taiwan", "C", "Hardware",
     "全球规模最大的显卡代工与自有品牌厂商之一，长期深耕 NVIDIA 显卡制造与欧洲、亚太零售市场。",
     "https://www.palit.com/", "palit.com", None),
    ("custom_sponsor_gainward", "Gainward", "耕升", "Taiwan", "C", "Hardware",
     "老牌 NVIDIA 显卡合作伙伴，以炫光、星极等高性价比系列显卡在国内与欧洲装机市场拥有稳定用户群。",
     "https://www.gainward.com/", "gainward.com", None),
    ("custom_sponsor_inno3d", "Inno3D", "映众", "Hong Kong", "C", "Hardware",
     "香港柏能集团旗下老牌 NVIDIA 显卡品牌，以冰龙（iChill）系列多风扇散热显卡闻名 DIY 圈。",
     "https://www.inno3d.com/", "inno3d.com", None),
    ("custom_sponsor_xfx", "XFX", "讯景", "Hong Kong", "C", "Hardware",
     "老牌 AMD 显卡核心合作伙伴，以硬朗工业风设计的海外版（MERC / QICK）系列显卡深受 A 卡玩家喜爱。",
     "https://www.xfxforce.com/", "xfxforce.com", None),
    ("custom_sponsor_biostar", "BIOSTAR", "映泰", "Taiwan", "C", "Hardware",
     "创立于 1986 年的中国台湾老牌主板与显卡制造商，主打实用型与高性价比 DIY 平台。",
     "https://www.biostar.com.tw/", "biostar.com.tw", None),
    ("custom_sponsor_deepcool", "DeepCool", "九州风神", "China", "C", "Hardware",
     "中国知名 PC 散热器、机箱与电源厂商，旗下阿萨辛风冷与冰堡垒水冷在全球 DIY 市场口碑出色。",
     "https://www.deepcool.com/", "deepcool.com", None),
    ("custom_sponsor_antec", "Antec", "安钛克", "United States", "C", "Hardware",
     "创立于 1986 年的老牌 PC 电源与机箱品牌，以扎实做工的金牌/白金牌电源与静音机箱著称。",
     "https://www.antec.com/", "antec.com", None),
    ("custom_sponsor_silverstone", "SilverStone", "银欣", "Taiwan", "C", "Hardware",
     "中国台湾知名精品机箱、SFX 小电源与散热厂商，在 ITX 迷你主机与 HTPC 圈层享有极高声誉。",
     "https://www.silverstonetek.com/", "silverstonetek.com", None),
    ("custom_sponsor_montech", "Montech", "君主", "Taiwan", "C", "Hardware",
     "近年来凭借高风道海景房机箱与亲民定价迅速走红欧美与亚洲装机圈的台湾机电散新锐品牌。",
     "https://www.montechpc.com/", "montechpc.com", None),
    ("custom_sponsor_phanteks", "Phanteks", "追风者", "Netherlands", "C", "Hardware",
     "起源于荷兰的知名高端机箱、T30 旗舰风扇与分体水冷配件品牌，设计感与做工备受玩家推崇。",
     "https://www.phanteks.com/", "phanteks.com", None),
    ("custom_sponsor_thermalright", "Thermalright", "利民", "Taiwan", "C", "Hardware",
     "以极致性价比风冷（如 PA120 / FC140）与水冷席卷全球 DIY 市场的老牌散热专家。",
     "https://www.thermalright.com/", "thermalright.com", None),

    # --- User's 5 B-tier PC DIY (Cooler Master/Thermaltake/NZXT/Noctua upgraded in vanilla!) ---
    ("custom_sponsor_seasonic", "Seasonic", "海韵", "Taiwan", "B", "Hardware",
     "创立于 1975 年的顶级 PC 电源制造商与大厂代工标杆，FOCUS 与 PRIME 系列被公认为行业品质天花板之一。",
     "https://seasonic.com/", "seasonic.com", None),
    ("custom_sponsor_superflower", "Super Flower", "振华", "Taiwan", "B", "Hardware",
     "中国台湾一线 PC 电源原厂，以 Leadex 系列全模组电源与扎实用料在硬核玩家圈享有极高口碑。",
     "https://www.super-flower.com.tw/", "super-flower.com.tw", None),
    ("custom_sponsor_bequiet", "be quiet!", "德商必酷", "Germany", "B", "Hardware",
     "德国旗舰级静音电源、风冷散热器与机箱品牌，连续多年稳居德国 PC 电源销量榜首。",
     "https://www.bequiet.com/", "bequiet.com", None),
    ("custom_sponsor_lianli", "Lian Li", "联力", "Taiwan", "B", "Hardware",
     "中国台湾高端铝制机箱与积木风扇领导品牌，O11 包豪斯系列几乎重新定义了现代海景房装机美学。",
     "https://lian-li.com/", "lian-li.com", None),
    ("custom_sponsor_maxsun", "MAXSUN", "铭瑄", "China", "B", "Hardware",
     "商科集团旗下中国知名主板与显卡品牌，凭借终结者系列高性价比主板与瑷珈二次元显卡迅速破圈。",
     "https://www.maxsun.com.cn/", "maxsun.com.cn", None),

    # --- User's 1 D-tier PC DIY ---
    ("custom_sponsor_zephyr", "ZEPHYR", "西风", "China", "D", "Hardware",
     "以 ITX 单风扇小显卡与个性化涂装走红网络的新兴显卡品牌，因供应链与芯片货源透明度备受争议，装机圈评价两极分化。友情提醒：颜值确实吸睛，但买卡前先做足功课、认准质保渠道。",
     "https://www.zephyrgpu.com/", "zephyrgpu.com", None),

    # --- 10 Curated Non-Duplicate PC Hardware / Storage Brands ---
    ("custom_sponsor_skhynix", "SK hynix", "SK海力士", "South Korea", "S", "Hardware",
     "韩国半导体存储巨头，全球 HBM 高带宽内存与 DRAM/NAND 芯片三大霸主之一。",
     "https://www.skhynix.com/", "skhynix.com", "skhynix"),
    ("custom_sponsor_kioxia", "Kioxia", "铠侠", "Japan", "A", "Hardware",
     "原东芝存储独立而成的日本闪存芯片原厂，全球 NAND Flash 核心供应商与 SSD 品牌。",
     "https://www.kioxia.com/", "kioxia.com", None),
    ("custom_sponsor_gskill", "G.SKILL", "芝奇", "Taiwan", "B", "Hardware",
     "中国台湾顶级高频超频内存与外设品牌，幻锋戟与皇家戟系列常年霸榜全球超频世界纪录。",
     "https://www.gskill.com/", "gskill.com", None),
    ("custom_sponsor_powercolor", "PowerColor", "撼讯", "Taiwan", "C", "Hardware",
     "老牌 AMD 显卡核心合作伙伴，红魔（Red Devil）与暗黑犬系列在 A 卡玩家圈口碑扎实。",
     "https://www.powercolor.com/", "powercolor.com", None),
    ("custom_sponsor_pny", "PNY", "必恩威", "United States", "B", "Hardware",
     "美国老牌显卡、专业工作站 GPU 与存储厂商，NVIDIA 欧美核心合作伙伴之一。",
     "https://www.pny.com/", "pny.com", None),
    ("custom_sponsor_fractal", "Fractal Design", "分形工艺", "Sweden", "B", "Hardware",
     "瑞典极简北欧风高端 PC 机箱与散热品牌，North 胡桃木格栅与 Torrent 高风道机箱风靡全球。",
     "https://www.fractal-design.com/", "fractal-design.com", None),
    ("custom_sponsor_fsp", "FSP", "全汉", "Taiwan", "B", "Hardware",
     "全球排名前列的 PC 与工业电源原厂，为众多一线品牌提供电源代工并推出 Hydro 系列零售电源。",
     "https://www.fsplifestyle.com/", "fsplifestyle.com", None),
    ("custom_sponsor_arctic", "ARCTIC", "ARCTIC", "Germany", "C", "Hardware",
     "德国老牌散热器与硅脂厂商，MX-4/MX-6 导热硅脂与 Liquid Freezer 系列水冷性价比极高。",
     "https://www.arctic.de/", "arctic.de", None),
    ("custom_sponsor_lexar", "Lexar", "雷克沙", "China", "B", "Hardware",
     "国际知名存储卡、固态硬盘与内存品牌，在影像存储与电竞高速 SSD 领域均有广泛布局。",
     "https://www.lexar.com/", "lexar.com", None),
    ("custom_sponsor_patriot", "Patriot", "博帝", "United States", "C", "Hardware",
     "创立于 1985 年的美国老牌内存与存储厂商，旗下 Viper 毒蛇系列主打电竞内存与固态硬盘。",
     "https://www.patriotmemory.com/", "patriotmemory.com", None),

    # --- 22 Curated Real-World Heavy Industry / Shipping / Aviation / Auto Brands ---
    ("custom_sponsor_msc", "MSC", "地中海航运", "Switzerland", "S", "Logistics",
     "总部位于瑞士日内瓦的全球第一大集装箱航运巨头，船队规模居世界首位。",
     "https://www.msc.com/", "msc.com", None),
    ("custom_sponsor_cmacgm", "CMA CGM", "达飞海运", "France", "S", "Logistics",
     "法国全球前三集装箱航运与综合海空物流集团，长期活跃于足球与 F1 顶级体育赞助。",
     "https://www.cma-cgm.com/", "cma-cgm.com", None),
    ("custom_sponsor_cosco", "COSCO Shipping", "中远海运", "China", "S", "Logistics",
     "中国远洋海运集团，全球规模领先的综合航运、港口运营与供应链物流巨头。",
     "https://www.coscoshipping.com/", "coscoshipping.com", None),
    ("custom_sponsor_hapaglloyd", "Hapag-Lloyd", "赫伯罗特", "Germany", "A", "Logistics",
     "德国汉堡百年老牌航运企业，全球前五大集装箱班轮公司之一。",
     "https://www.hapag-lloyd.com/", "hapag-lloyd.com", None),
    ("custom_sponsor_evergreen", "Evergreen Marine", "长荣海运", "Taiwan", "A", "Logistics",
     "中国台湾标志性全球集装箱航运巨头，鲜绿色涂装集装箱遍布世界各地港口。",
     "https://www.evergreen-marine.com/", "evergreen-marine.com", None),
    ("custom_sponsor_caterpillar", "Caterpillar", "卡特彼勒", "United States", "S", "Infrastructure",
     "全球最大的工程机械、矿山设备与柴油燃气发动机制造商，经典黄黑 CAT 标志享誉世界。",
     "https://www.caterpillar.com/", "caterpillar.com", "caterpillar"),
    ("custom_sponsor_siemens", "Siemens", "西门子", "Germany", "S", "Infrastructure",
     "德国工业制造、智能基础设施、轨道交通与医疗科技跨国巨头。",
     "https://www.siemens.com/", "siemens.com", "siemens"),
    ("custom_sponsor_bosch", "Bosch", "博世", "Germany", "S", "Infrastructure",
     "德国全球顶级汽车技术、工业自动化、电动工具与家电集团。",
     "https://www.bosch.com/", "bosch.com", "bosch"),
    ("custom_sponsor_komatsu", "Komatsu", "小松", "Japan", "A", "Infrastructure",
     "日本百年工程与矿山机械巨头，全球市场份额仅次于卡特彼勒的行业第二。",
     "https://www.komatsu.jp/", "komatsu.jp", None),
    ("custom_sponsor_abb", "ABB", "ABB", "Switzerland", "A", "Infrastructure",
     "瑞士-瑞典跨国电气化、工业机器人与自动化技术巨头，电动方程式（Formula E）长期冠名商。",
     "https://global.abb/", "global.abb", None),
    ("custom_sponsor_schneider", "Schneider Electric", "施耐德电气", "France", "A", "Infrastructure",
     "法国全球能源管理、数据中心配电与工业自动化领军企业。",
     "https://www.se.com/", "se.com", "schneiderelectric"),
    ("custom_sponsor_sany", "SANY", "三一重工", "China", "A", "Infrastructure",
     "中国工程机械龙头企业，挖掘机与混凝土泵车销量常年位居全球前列。",
     "https://www.sanyglobal.com/", "sanyglobal.com", None),
    ("custom_sponsor_liebherr", "Liebherr", "利勃海尔", "Switzerland", "A", "Infrastructure",
     "德瑞家族工业巨头，全球顶级起重机、矿用自卸车与精密机床制造商。",
     "https://www.liebherr.com/", "liebherr.com", None),
    ("custom_sponsor_airbus", "Airbus", "空客", "France", "S", "Travel",
     "欧洲航空航天制造巨头，全球民用客机双霸主之一。",
     "https://www.airbus.com/", "airbus.com", "airbus"),
    ("custom_sponsor_boeing", "Boeing", "波音", "United States", "S", "Travel",
     "美国老牌航空航天与民用飞机制造巨头，百年航空工业标志品牌。",
     "https://www.boeing.com/", "boeing.com", "boeing"),
    ("custom_sponsor_cathay", "Cathay Pacific", "国泰航空", "Hong Kong", "A", "Travel",
     "中国香港载旗航空公司，长期名列全球最佳航空榜单的亚太五星级国际航司。",
     "https://www.cathaypacific.com/", "cathaypacific.com", None),
    ("custom_sponsor_britishairways", "British Airways", "英国航空", "United Kingdom", "A", "Travel",
     "英国国家载旗航空公司，以伦敦希思罗为枢纽连接全球核心航线。",
     "https://www.britishairways.com/", "britishairways.com", "britishairways"),
    ("custom_sponsor_etihad", "Etihad Airways", "阿提哈德航空", "United Arab Emirates", "A", "Travel",
     "阿联酋阿布扎比国家航空公司，英超曼城俱乐部长期胸前主赞助商。",
     "https://www.etihad.com/", "etihad.com", "etihadairways"),
    ("custom_sponsor_koreanair", "Korean Air", "大韩航空", "South Korea", "A", "Travel",
     "韩国最大载旗航空公司，天合联盟创始成员之一。",
     "https://www.koreanair.com/", "koreanair.com", None),
    ("custom_sponsor_qantas", "Qantas", "澳洲航空", "Australia", "A", "Travel",
     "创立于 1920 年的澳大利亚国家载旗航空，标志性红色袋鼠尾翼闻名全球。",
     "https://www.qantas.com/", "qantas.com", "qantas"),
    ("custom_sponsor_rollsroyce", "Rolls-Royce", "劳斯莱斯", "United Kingdom", "S", "Automotive",
     "英国超豪华汽车与航空发动机制造传奇，顶级奢华与精密工业的代名词。",
     "https://www.rolls-roycemotorcars.com/", "rolls-roycemotorcars.com", "rollsroyce"),
    ("custom_sponsor_mclaren", "McLaren", "迈凯伦", "United Kingdom", "A", "Automotive",
     "英国传奇超跑制造商与 F1 豪门车队品牌，兼具赛道基因与顶级科技形象。",
     "https://www.mclaren.com/", "mclaren.com", "mclaren"),
]

# Save extra URLs for sponsor_urls.py
extra_urls = {x[1].lower(): x[7] for x in BATCH9_50}
URLS_EXTRA.write_text(json.dumps(extra_urls, ensure_ascii=False, indent=2), encoding="utf-8")

# Merge into custom_sponsors.json
cs = json.loads(CS_PATH.read_text(encoding="utf-8"))
by_id = {x["Id"]: x for x in cs}
added = 0
for sid, name, nick, country, tier, stype, desc_zh, url, dom, si_slug in BATCH9_50:
    rec = {
        "Id": sid,
        "Name": name,
        "Nick": nick,
        "Country": country,
        "Tier": tier,
        "Type": stype,
        "DescriptionZh": desc_zh,
        "DescriptionEn": f"{name} ({nick}) - {country}.",
    }
    if sid in by_id:
        by_id[sid].update(rec)
    else:
        cs.append(rec)
        by_id[sid] = rec
        added += 1

CS_PATH.write_text(json.dumps(cs, ensure_ascii=False, indent=2), encoding="utf-8")
print(f"Updated custom_sponsors.json: +{added} new -> total custom={len(cs)} (total with 400 vanilla = {len(cs)+400})")

# Download SimpleIcons hex map
si_hex = {}
sb, _ = fetch_polite("https://raw.githubusercontent.com/simple-icons/simple-icons/develop/data/simple-icons.json", timeout=15)
if sb:
    for e in json.loads(sb.decode("utf-8")):
        sl = e.get("slug") or re.sub(r"[^a-z0-9]", "", e.get("title", "").lower())
        si_hex[sl] = e.get("hex", "FFFFFF")


def fetch_one(item):
    sid, name, nick, country, tier, stype, desc_zh, url, dom, si_slug = item
    out_p = OUT_DIR / f"{sid}.png"
    if out_p.exists() and out_p.stat().st_size > 1500:
        return sid, name, "cached"

    # 1. SimpleIcons
    if si_slug:
        b, _ = fetch_polite(f"https://cdn.simpleicons.org/{si_slug}", timeout=10, retries=0)
        if b and b"<svg" in b:
            fill = lift_hex_for_dark_bg(si_hex.get(si_slug, "FFFFFF"))
            if render_svg_resvg(b.decode("utf-8", errors="ignore"), out_p, fill_hex=fill):
                return sid, name, f"si:{si_slug}"

    # 2. Wikimedia Commons polite search
    time.sleep(0.15)
    r = try_wiki(name, out_p)
    if r:
        return sid, name, r

    # 3. Direct website header logo
    hb, _ = fetch_polite(url, timeout=10, retries=0)
    if hb:
        html = hb.decode("utf-8", errors="ignore")
        for m in re.finditer(r'<img\b[^>]*>', html[:50000], re.I):
            tag = m.group(0)
            if "logo" in tag.lower():
                sm = re.search(r'(?:data-src|src)=["\']([^"\']+)["\']', tag, re.I)
                if sm and not sm.group(1).startswith("data:"):
                    u = urllib.parse.urljoin(url, sm.group(1).strip())
                    fb, ct = fetch_polite(u, timeout=10, retries=0)
                    if not fb or len(fb) < 200:
                        continue
                    if fb.lstrip().startswith(b"<svg") or u.lower().split("?")[0].endswith(".svg"):
                        if render_svg_resvg(fb.decode("utf-8", errors="ignore"), out_p):
                            return sid, name, f"site-svg:{dom}"
                    else:
                        try:
                            im = Image.open(io.BytesIO(fb))
                            if im.size[0] >= 64 and finalize_rgba(im, out_p):
                                return sid, name, f"site-img:{dom}"
                        except Exception:
                            pass

    # 4. High-res Google favicon fallback
    fb, _ = fetch_polite(f"https://www.google.com/s2/favicons?domain={dom}&sz=256", timeout=10, retries=0)
    if fb:
        try:
            im = Image.open(io.BytesIO(fb))
            if finalize_rgba(im, out_p):
                return sid, name, f"gfav:{dom}"
        except Exception:
            pass
    return sid, name, "MISS"


results = []
with concurrent.futures.ThreadPoolExecutor(max_workers=5) as ex:
    for res in ex.map(fetch_one, BATCH9_50):
        results.append(res)

ok_cnt = sum(1 for _, _, r in results if r != "MISS")
misses = [(s, n) for s, n, r in results if r == "MISS"]
print(f"Batch 9 logos DONE: {ok_cnt}/{len(BATCH9_50)}, misses={misses}")

# Render 10x5 preview sheet
cols, rows, cell = 10, 5, 160
sheet = Image.new("RGB", (cols * cell, rows * cell), (20, 26, 40))
draw = ImageDraw.Draw(sheet)
for idx, (sid, name, res) in enumerate(results):
    r, c = divmod(idx, cols)
    x0, y0 = c * cell, r * cell
    draw.rectangle([x0 + 3, y0 + 3, x0 + cell - 3, y0 + cell - 3], outline=(50, 62, 86), width=1)
    p = OUT_DIR / f"{sid}.png"
    if p.exists():
        im = Image.open(p).convert("RGBA").resize((112, 112), Image.Resampling.LANCZOS)
        sheet.paste(im, (x0 + 24, y0 + 12), im)
    draw.text((x0 + 8, y0 + cell - 22), name[:15], fill=(225, 235, 248))
prev = ROOT / "assets" / "batch9_50_preview.png"
sheet.save(prev, "PNG")
print("Saved preview:", prev)
