import os, json
from PIL import Image, ImageDraw, ImageFont, ImageFilter, ImageOps

RAW4 = r'.\assets\sponsors_raw4'
OUT_DIR = r'.\assets\sponsors_png'
CFG_PATH = r'.\config\custom_sponsors.json'
CONTACT4 = r'.\assets\sponsors_contact_sheet_batch4.png'

os.makedirs(OUT_DIR, exist_ok=True)

BATCH4 = [
    # --- A. 14 GLOBAL ENTITY CARRIERS (MNO) ---
    ('custom_vodafone', 'Vodafone', 'Vodafone', 'United Kingdom', 'S', 'Telecom',
     'Vodafone（沃达丰）是全球最具影响力的跨国移动通信巨头之一，曾重金赞助 G2、MOUZ 等顶级 CS 豪门与欧洲电竞联赛。',
     'Vodafone is a global telecommunications powerhouse with an iconic track record sponsoring top European CS organizations.',
     ('icon_word', 'vodafone', 'Vodafone')),
    ('custom_o2', 'O2', 'O2', 'United Kingdom', 'S', 'Telecom',
     'O2 是英国与德国极具统治力的旗舰移动运营商，也是伦敦 O2 体育馆等世界级电竞大赛场馆的标志性冠名金主。',
     'O2 is a flagship mobile carrier across the UK and Germany, famed for iconic O2 Arena naming rights and S-tier esports sponsorships.',
     ('icon_word', 'o2', 'O2')),
    ('custom_tmobile', 'T-Mobile', 'T-Mobile', 'Germany', 'S', 'Telecom',
     'T-Mobile（德国电信旗下）是全球品牌价值最高的电信超级巨头之一，长期重金赞助欧美顶级电竞俱乐部与赛事转播。',
     'T-Mobile (Deutsche Telekom) is one of the world\'s most valuable telecom brands and a headline S-tier esports sponsor.',
     ('icon_word', 'tmobile', 'T-Mobile')),
    ('custom_telefonica', 'Telefónica', 'Telefónica', 'Spain', 'S', 'Telecom',
     'Telefónica（西班牙电信）是西语世界与拉丁美洲最大的跨国电信集团（Movistar 母公司），深度布局欧洲及拉美电竞产业。',
     'Telefónica is Spain\'s multinational telecom titan (parent of Movistar), commanding S-tier presence across Europe and Latin America.',
     ('icon_word', 'telefonica', 'Telefónica')),
    ('custom_att', 'AT&T', 'AT&T', 'United States', 'S', 'Telecom',
     'AT&T 是美国历史最悠久的通信与光纤网络巨擘，也是 ESL、Cloud9 等国际顶级电竞生态的重量级 S 级合作伙伴。',
     'AT&T is a legendary US telecommunications giant and longtime S-tier partner of major esports leagues and championship clubs.',
     ('icon_word', 'att', 'AT&T')),
    ('custom_verizon', 'Verizon', 'Verizon', 'United States', 'S', 'Telecom',
     'Verizon 是北美规模领先的 5G 与企业级无线通信超级巨头，坐拥顶级商业预算与全美体育电竞曝光度。',
     'Verizon is a premier North American 5G and wireless giant delivering S-tier budgets and nationwide broadcast reach.',
     ('icon_word', 'verizon', 'verizon')),
    ('custom_singtel', 'Singtel', 'Singtel', 'Singapore', 'S', 'Telecom',
     'Singtel（新加坡电信）是亚洲及大洋洲最具实力的跨国电信财团，长期主办并赞助亚太顶级电竞联赛。',
     'Singtel is Asia-Pacific\'s premier telecommunications conglomerate, bringing S-tier corporate prestige and regional esports backing.',
     ('icon_word', 'singtel', 'Singtel')),
    ('custom_americamovil', 'América Móvil', 'América Móvil', 'Mexico', 'S', 'Telecom',
     'América Móvil（美洲电信，Claro 母公司）是拉丁美洲规模最大的电信巨擘，用户覆盖整个美洲大陆数亿受众。',
     'América Móvil (parent of Claro) is Latin America\'s largest telecommunications titan, offering S-tier pan-American reach.',
     ('icon_word', 'americamovil', 'América Móvil')),
    ('custom_ntt', 'NTT', 'NTT', 'Japan', 'S', 'Telecom',
     'NTT（日本电信电话株式会社）是世界 500 强通信与前沿网络基础设施超级巨头，具备顶格 S 级国际科技背书。',
     'NTT is Japan\'s Fortune Global 500 telecommunications and global IT infrastructure titan with S-tier global clout.',
     ('icon_word', 'ntt', 'NTT')),
    ('custom_jio', 'Jio', 'Jio', 'India', 'A', 'Telecom',
     'Jio（Reliance Jio）是拥有超四亿用户的印度第一大 5G 移动通信巨头，正大力推动南亚电竞与数字娱乐生态爆发。',
     'Jio is India\'s largest 5G mobile network serving over 450 million subscribers and fueling South Asia\'s esports boom.',
     ('icon_word', 'jio', 'Jio')),
    ('custom_mtn', 'MTN', 'MTN', 'South Africa', 'A', 'Telecom',
     'MTN 是非洲规模最大、覆盖最广的跨国移动通信巨头，在非洲与中东市场拥有无可撼动的 A 级国民影响力。',
     'MTN is Africa\'s largest multinational mobile telecom leader, bringing powerhouse A-tier reach across Africa and the Middle East.',
     ('icon_word', 'mtn', 'MTN')),
    ('custom_ee', 'EE', 'EE', 'United Kingdom', 'A', 'Telecom',
     'EE（BT 集团旗下）是英国 5G 覆盖率与网速领先的旗舰移动运营商，长期赞助英国本土大型电竞与游戏节活动。',
     'EE is the UK\'s flagship 5G mobile network under BT Group, actively supporting British esports tournaments and gaming events.',
     ('icon_word', 'ee', 'EE')),
    ('custom_bt', 'BT', 'BT', 'United Kingdom', 'A', 'Telecom',
     'BT（英国电信）是英国最具历史底蕴的国家级通信与宽带集团（含 BT Mobile 业务），具备稳健的 A 级商业实力。',
     'BT (British Telecom) is the UK\'s historic national telecom and broadband leader, offering prestigious A-tier corporate sponsorship.',
     ('icon_word', 'bt', 'BT')),
    ('custom_tigo', 'Tigo', 'Tigo', 'Luxembourg', 'B', 'Telecom',
     'Tigo（Millicom 旗下）是中南美洲极具影响力的主流移动与有线宽带运营商，深耕拉美年轻玩家市场。',
     'Tigo (Millicom) is a major Central and South American mobile and broadband operator with strong B-tier regional presence.',
     ('icon_word', 'tigo', 'Tigo')),

    # --- B. 16 MVNOs (Calibrated with giffgaff = C as benchmark!) ---
    ('custom_giffgaff', 'giffgaff', 'giffgaff', 'United Kingdom', 'C', 'Telecom',
     'giffgaff 是英国最具人气的社区驱动型虚拟运营商（依托 O2 网络），以灵活无合约与极客友好闻名全球留学生与玩家圈。',
     'giffgaff is the UK\'s beloved community-powered MVNO on O2, famous for flexible no-contract plans and vibrant youth branding.',
     ('icon_word', 'giffgaff', 'giffgaff')),
    ('custom_lebara', 'Lebara', 'Lebara', 'United Kingdom', 'C', 'Telecom',
     'Lebara 是横跨欧洲多国的知名国际虚拟运营商（英国采用 Vodafone 网络），主打高性价比跨国通话与漫游流量。',
     'Lebara is a major European international MVNO (on Vodafone UK) known for affordable cross-border calling and roaming plans.',
     ('icon_word', 'lebara', 'Lebara')),
    ('custom_lycamobile', 'Lyca Mobile', 'Lyca Mobile', 'United Kingdom', 'C', 'Telecom',
     'Lyca Mobile 是全球覆盖超过 20 个国家的国际虚拟运营商巨头（英国采用 EE 网络），深受常年跨国参赛的选手欢迎。',
     'Lyca Mobile is one of the world\'s largest international MVNOs across 20+ countries, well suited for traveling esports rosters.',
     ('icon_word', 'lycamobile', 'Lyca Mobile')),
    ('custom_idmobile', 'iD Mobile', 'iD Mobile', 'United Kingdom', 'C', 'Telecom',
     'iD Mobile 是英国消费电子巨头 Currys 旗下的主流虚拟运营商（依托 Three 网络），用户突破两百万，性价比突出。',
     'iD Mobile is Currys\' fast-growing UK MVNO on the Three network with over two million subscribers and value-packed 5G plans.',
     ('icon_word', 'idmobile', 'iD Mobile')),
    ('custom_asdamobile', 'Asda Mobile', 'Asda Mobile', 'United Kingdom', 'C', 'Telecom',
     'Asda Mobile 是英国四大连锁超市之一 Asda 旗下的虚拟移动通信品牌（依托 Vodafone 网络），国民渠道覆盖广泛。',
     'Asda Mobile is the mobile network brand of major UK supermarket chain Asda (powered by Vodafone), delivering dependable C-tier backing.',
     ('icon_word', 'asdamobile', 'Asda Mobile')),
    ('custom_utilitywarehouse', 'Utility Warehouse', 'Utility Warehouse', 'United Kingdom', 'C', 'Telecom',
     'Utility Warehouse（UW）是英国富时 250 上市综合能源与通信服务商（移动依托 EE 网络），实力稳健可靠。',
     'Utility Warehouse is a FTSE 250 UK multi-service telecom and energy provider offering stable C-tier sponsorship deals.',
     ('icon_word', 'utilitywarehouse', 'Utility Warehouse')),
    ('custom_cmlink', 'CMLink', 'CMLink', 'United Kingdom', 'C', 'Telecom',
     'CMLink 是中国移动国际（CMI）在英国及海外运营的国际虚拟运营商（英国依托 EE 网络），主打中英一卡多号与跨境漫游。',
     'CMLink is China Mobile International\'s overseas MVNO (running on EE in the UK), bridging global roaming for international teams.',
     ('badge', (0, 133, 208, 255), 'CMLink', 'CHINA MOBILE INTL')),
    ('custom_1pmobile', '1pMobile', '1pMobile', 'United Kingdom', 'D', 'Telecom',
     '1pMobile 是英国极客圈口碑极佳的独立虚拟运营商，主打 EE 原生全速网络与透明低价资费，适合起步阶段俱乐部。',
     '1pMobile is a lean independent UK MVNO prized by enthusiasts for full-speed EE access and transparent pay-as-you-go pricing.',
     ('badge', (21, 128, 61, 255), '1pMobile', 'UK MVNO')),
    ('custom_spusu', 'spusu', 'spusu', 'Austria', 'D', 'Telecom',
     'spusu 是源自奥地利并在英国、意大利快速扩张的高性价比虚拟运营商，以简洁透明套餐与优质客服著称。',
     'spusu is an Austrian-born value MVNO expanding across the UK and Europe with straightforward SIM plans and crisp customer service.',
     ('icon_word', 'spusu', 'spusu')),
    ('custom_honestmobile', 'Honest Mobile', 'Honest Mobile', 'United Kingdom', 'D', 'Telecom',
     'Honest Mobile 是英国主打环保认证与多网络无缝切换（Smart SIM）的新锐精品虚拟运营商。',
     'Honest Mobile is a modern eco-certified UK MVNO featuring multi-network Smart SIM connectivity for uninterrupted travel.',
     ('icon_word', 'honestmobile', 'Honest Mobile')),
    ('custom_superdrugmobile', 'Superdrug Mobile', 'Superdrug Mobile', 'United Kingdom', 'D', 'Telecom',
     'Superdrug Mobile 是屈臣氏集团英国零售品牌 Superdrug 旗下的轻量虚拟运营商（依托 Three 网络）。',
     'Superdrug Mobile is the retail MVNO of UK high-street chain Superdrug on Three, offering approachable D-tier sponsorship.',
     ('icon_word', 'superdrugmobile', 'Superdrug Mobile')),
    ('custom_ecotalk', 'Ecotalk', 'Ecotalk', 'United Kingdom', 'D', 'Telecom',
     'Ecotalk 是英国主打绿色能源供电与野生动物保护理念的小众环保虚拟运营商（依托 EE 网络）。',
     'Ecotalk is a UK green-powered eco-friendly MVNO on EE partnering with rising grassroots esports squads.',
     ('icon_word', 'ecotalk', 'Ecotalk')),
    ('custom_yourcoopmobile', 'Your Co-op Mobile', 'Your Co-op Mobile', 'United Kingdom', 'D', 'Telecom',
     'Your Co-op Mobile 是英国 Midcounties 合作社体系下的社区型移动通信品牌（依托 EE 网络）。',
     'Your Co-op Mobile is the community-focused telecom service of the UK Co-op network, offering practical entry-level backing.',
     ('icon_word', 'yourcoopmobile', 'Your Co-op Mobile')),
    ('custom_talkhomemobile', 'Talk Home Mobile', 'Talk Home Mobile', 'United Kingdom', 'D', 'Telecom',
     'Talk Home Mobile 是英国老牌主打低价国际长途与灵活月租的独立虚拟运营商（依托 EE 网络）。',
     'Talk Home Mobile is an independent UK MVNO on EE specializing in budget international calling and flexible SIM deals.',
     ('icon_word', 'talkhomemobile', 'Talk Home')),
    ('custom_mozillion', 'Mozillion', 'Mozillion', 'United Kingdom', 'D', 'Telecom',
     'Mozillion 是英国结合翻新智能手机交易与 EE 全速移动套餐的新锐小众虚拟运营商。',
     'Mozillion combines refurbished smartphone trading with full-speed EE MVNO plans for budget-conscious UK gamers.',
     ('icon_word', 'mozillion', 'Mozillion')),
    ('custom_rwgmobile', 'RWG Mobile', 'RWG Mobile', 'United Kingdom', 'D', 'Telecom',
     'RWG Mobile 是威尔士起源的英国极客向超低月租虚拟运营商（依托 EE 网络），深受多卡备份玩家青睐。',
     'RWG Mobile is a Welsh-founded UK niche MVNO on EE known for ultra-low-cost backup SIM plans.',
     ('icon_word', 'rwgmobile', 'RWG Mobile')),
]

# 1. Update Proton tier to C & merge all 30 new Telecom/MVNO sponsors into custom_sponsors.json
existing = json.load(open(CFG_PATH, encoding='utf-8'))
by_id = {x['Id']: x for x in existing}

if 'custom_proton' in by_id:
    by_id['custom_proton']['Tier'] = 'C'
    by_id['custom_proton']['DescriptionZh'] = 'Proton 是总部位于瑞士的隐私安全全家桶品牌（涵盖 Proton Mail、Proton VPN、Drive 与 Pass），在硬核极客与安全圈口碑极佳。'
    by_id['custom_proton']['DescriptionEn'] = 'Proton is Switzerland\'s unified privacy ecosystem (Proton Mail, VPN, Drive, and Pass), respected across tech and security communities.'
    print('Updated custom_proton Tier -> C (unified Proton brand logo retained)')

added = 0
for row in BATCH4:
    sid, name, nick, country, tier, stype, zh, en, _ = row
    entry = {
        'Id': sid, 'Name': name, 'Nick': nick, 'Country': country,
        'Tier': tier, 'Type': stype, 'DescriptionZh': zh, 'DescriptionEn': en
    }
    if sid not in by_id:
        existing.append(entry)
        by_id[sid] = entry
        added += 1
    else:
        by_id[sid].update(entry)

with open(CFG_PATH, 'w', encoding='utf-8') as f:
    json.dump(existing, f, ensure_ascii=False, indent=2)
print(f'custom_sponsors.json updated: added={added}, total={len(existing)}')

# 2. Image helpers
def load_font(size):
    for p in [r'C:\Windows\Fonts\segoeuib.ttf', r'C:\Windows\Fonts\arialbd.ttf', r'C:\Windows\Fonts\msyhbd.ttc']:
        if os.path.exists(p): return ImageFont.truetype(p, size)
    return ImageFont.load_default()

def trim_alpha(img, pad=2):
    img = img.convert('RGBA')
    b = img.getbbox()
    return img.crop((max(0, b[0]-pad), max(0, b[1]-pad), min(img.width, b[2]+pad), min(img.height, b[3]+pad))) if b else img

def gentle_fit(img, size=512, margin=42):
    img = trim_alpha(img)
    hi = size * 2; m = margin * 2
    canvas = Image.new('RGBA', (hi, hi), (0, 0, 0, 0))
    sc = min((hi - m*2)/max(1, img.width), (hi - m*2)/max(1, img.height))
    nw, nh = max(1, int(round(img.width * sc))), max(1, int(round(img.height * sc)))
    canvas.alpha_composite(img.resize((nw, nh), Image.Resampling.LANCZOS), ((hi-nw)//2, (hi-nh)//2))
    return canvas.filter(ImageFilter.GaussianBlur(radius=0.5)).resize((size, size), Image.Resampling.LANCZOS)

def render_word(word, color=(248, 250, 252, 255), size=156):
    fnt = load_font(size)
    dummy = Image.new('RGBA', (2600, 400), (0, 0, 0, 0))
    ImageDraw.Draw(dummy).text((24, 52), word, font=fnt, fill=color)
    return trim_alpha(dummy)

def round_icon(im):
    im = im.convert('RGBA')
    s = min(im.width, im.height)
    im = ImageOps.fit(im, (s, s), Image.Resampling.LANCZOS)
    corners_opaque = sum(1 for pt in [(0,0),(s-1,0),(0,s-1),(s-1,s-1)] if im.getpixel(pt)[3] > 200)
    if corners_opaque >= 3:
        mask = Image.new('L', (s, s), 0)
        ImageDraw.Draw(mask).rounded_rectangle([0, 0, s-1, s-1], radius=int(s*0.24), fill=255)
        tmp = Image.new('RGBA', (s, s), (0, 0, 0, 0))
        tmp.paste(im, (0, 0), mask)
        return tmp
    return trim_alpha(im)

def build_badge(bg_rgba, main_txt, sub_txt=''):
    hi = 1024
    canvas = Image.new('RGBA', (hi, hi), (0, 0, 0, 0))
    mask = Image.new('L', (hi, hi), 0)
    pad = 72
    ImageDraw.Draw(mask).rounded_rectangle([pad, pad, hi-pad, hi-pad], radius=180, fill=255)
    canvas.paste(Image.new('RGBA', (hi, hi), bg_rgba), (0, 0), mask)
    w1 = render_word(main_txt, size=185)
    max_w = hi - 220
    if w1.width > max_w:
        sc = max_w / w1.width
        w1 = w1.resize((max_w, max(1, int(w1.height*sc))), Image.Resampling.LANCZOS)
    if sub_txt:
        w2 = render_word(sub_txt, color=(230, 244, 255, 225), size=74)
        if w2.width > max_w:
            sc = max_w / w2.width
            w2 = w2.resize((max_w, max(1, int(w2.height*sc))), Image.Resampling.LANCZOS)
        th = w1.height + 34 + w2.height
        y0 = (hi - th)//2
        canvas.alpha_composite(w1, ((hi - w1.width)//2, y0))
        canvas.alpha_composite(w2, ((hi - w2.width)//2, y0 + w1.height + 34))
    else:
        canvas.alpha_composite(w1, ((hi - w1.width)//2, (hi - w1.height)//2))
    return canvas.filter(ImageFilter.GaussianBlur(radius=0.5)).resize((512, 512), Image.Resampling.LANCZOS)

def build_lockup(icon_path, word):
    icon = round_icon(Image.open(icon_path))
    target_h = 220
    iw = max(1, int(round(icon.width * (target_h / max(1, icon.height)))))
    icon_r = icon.resize((iw, target_h), Image.Resampling.LANCZOS)
    txt_r = render_word(word)
    th = int(target_h * 0.65)
    tw = max(1, int(round(txt_r.width * (th / max(1, txt_r.height)))))
    txt_r = txt_r.resize((tw, th), Image.Resampling.LANCZOS)
    gap = 26
    total_w = iw + gap + tw
    if total_w > target_h * 3.5:
        sw = max(iw, tw)
        sh = target_h + 36 + th
        comp = Image.new('RGBA', (sw + 20, sh + 20), (0, 0, 0, 0))
        comp.alpha_composite(icon_r, ((sw - iw)//2 + 10, 10))
        comp.alpha_composite(txt_r, ((sw - tw)//2 + 10, target_h + 46))
    else:
        comp = Image.new('RGBA', (total_w + 20, target_h + 20), (0, 0, 0, 0))
        comp.alpha_composite(icon_r, (10, 10))
        comp.alpha_composite(txt_r, (10 + iw + gap, 10 + (target_h - th)//2))
    return gentle_fit(comp, margin=40)

built = []
for row in BATCH4:
    sid, name, spec = row[0], row[1], row[8]
    if spec[0] == 'badge':
        im = build_badge(spec[1], spec[2], spec[3])
    else:
        ip = os.path.join(RAW4, spec[1] + '.png')
        im = build_lockup(ip, spec[2]) if os.path.exists(ip) else build_badge((2, 132, 199, 255), spec[2], 'TELECOM')
    im.save(os.path.join(OUT_DIR, f'{sid}.png'), 'PNG', optimize=True)
    built.append((sid.replace('custom_', ''), im))

print(f'Generated {len(built)} batch-4 telecom logos -> {OUT_DIR}')

cols, cell, pad = 6, 178, 12
rows = (len(built) + cols - 1) // cols
sheet = Image.new('RGBA', (cols*(cell+pad)+pad, rows*(cell+pad+22)+pad), (14, 21, 37, 255))
dr = ImageDraw.Draw(sheet)
lf = load_font(14)
for idx, (slug, im) in enumerate(built):
    r, c = divmod(idx, cols)
    x = pad + c*(cell+pad); y = pad + r*(cell+pad+22)
    dr.rounded_rectangle([x, y, x+cell, y+cell], radius=12, fill=(24, 34, 54, 255), outline=(48, 66, 98, 255), width=2)
    sheet.alpha_composite(im.resize((cell-16, cell-16), Image.Resampling.LANCZOS), (x+8, y+8))
    dr.text((x+6, y+cell+3), slug, font=lf, fill=(210, 224, 245, 255))
sheet.save(CONTACT4, 'PNG')
print('Batch 4 contact sheet saved ->', CONTACT4)
