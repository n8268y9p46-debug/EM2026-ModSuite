import os
import urllib.request
from collections import deque
from PIL import Image, ImageDraw, ImageFont, ImageFilter, ImageOps

RAW_DIR = r'.\assets\sponsors_raw'
OUT_DIR = r'.\assets\sponsors_png'
UPLOAD_DIR = r'C:\Users\CUFA01\.gemini\antigravity\brain\e2c23c6a-7ac6-4ec9-a3b3-f64ceba2bdbe\.user_uploaded'
CONTACT_SHEET = r'.\assets\sponsors_contact_sheet.png'

os.makedirs(RAW_DIR, exist_ok=True)
os.makedirs(OUT_DIR, exist_ok=True)

# Try fetching dpt.xyz official logo too
try:
    req = urllib.request.Request('https://dpt.xyz/assets/logo.png', headers={'User-Agent': 'Mozilla/5.0'})
    data = urllib.request.urlopen(req, timeout=8).read()
    if len(data) > 500:
        with open(os.path.join(RAW_DIR, 'official_dpt.png'), 'wb') as f:
            f.write(data)
        print('Fetched official_dpt.png:', len(data), 'bytes')
except Exception as e:
    print('official_dpt skip:', e)

def load_font(size, bold=True):
    candidates = [
        r'C:\Windows\Fonts\segoeuib.ttf' if bold else r'C:\Windows\Fonts\segoeui.ttf',
        r'C:\Windows\Fonts\arialbd.ttf' if bold else r'C:\Windows\Fonts\arial.ttf',
        r'C:\Windows\Fonts\msyhbd.ttc' if bold else r'C:\Windows\Fonts\msyh.ttc',
    ]
    for p in candidates:
        if os.path.exists(p):
            return ImageFont.truetype(p, size)
    return ImageFont.load_default()

def trim_alpha(img, pad=2):
    img = img.convert('RGBA')
    bbox = img.getbbox()
    if not bbox:
        return img
    x0, y0, x1, y1 = bbox
    x0 = max(0, x0 - pad)
    y0 = max(0, y0 - pad)
    x1 = min(img.width, x1 + pad)
    y1 = min(img.height, y1 + pad)
    return img.crop((x0, y0, x1, y1))

def strip_solid_bg(img, tol=36, feather=24):
    """Border BFS flood-fill solid background remover (never harms interior pixels)."""
    img = img.convert('RGBA')
    w, h = img.size
    px = img.load()
    bg = px[0, 0][:3]
    visited = [[False]*w for _ in range(h)]
    q = deque()

    def dist(c):
        return max(abs(c[0]-bg[0]), abs(c[1]-bg[1]), abs(c[2]-bg[2]))

    def enqueue(x, y):
        if not visited[y][x] and dist(px[x, y]) <= tol:
            visited[y][x] = True
            q.append((x, y))

    for x in range(w):
        enqueue(x, 0)
        enqueue(x, h - 1)
    for y in range(h):
        enqueue(0, y)
        enqueue(w - 1, y)

    while q:
        x, y = q.popleft()
        r, g, b, a = px[x, y]
        px[x, y] = (r, g, b, 0)
        if x > 0: enqueue(x-1, y)
        if x + 1 < w: enqueue(x+1, y)
        if y > 0: enqueue(x, y-1)
        if y + 1 < h: enqueue(x, y+1)

    # Anti-alias feathering on 1-2px border
    for y in range(1, h-1):
        for x in range(1, w-1):
            if visited[y][x]:
                continue
            if visited[y][x-1] or visited[y][x+1] or visited[y-1][x] or visited[y+1][x]:
                r, g, b, a = px[x, y]
                d = dist((r, g, b))
                if d < tol + feather:
                    ratio = max(0.0, min(1.0, (d - tol) / float(feather)))
                    px[x, y] = (r, g, b, int(a * ratio))
    return trim_alpha(img)

def lighten_dark_neutral_text(img, luma_thresh=85, sat_thresh=38):
    """Convert pure dark/black neutral text pixels into crisp white for dark esports UI while preserving colored icons."""
    img = img.convert('RGBA')
    w, h = img.size
    px = img.load()
    for y in range(h):
        for x in range(w):
            r, g, b, a = px[x, y]
            if a < 10:
                continue
            mx, mn = max(r, g, b), min(r, g, b)
            sat = mx - mn
            luma = 0.299*r + 0.587*g + 0.114*b
            if sat <= sat_thresh and luma <= luma_thresh:
                # Invert dark gray/black text smoothly to bright white/silver
                inv = int(255 - luma * 0.65)
                px[x, y] = (inv, inv, min(255, inv + 4), a)
    return img

def gentle_soften_and_fit(img, size=512, margin=46, bg_pill_color=None, pill_radius=92):
    """Fit centered into 512x512 transparent canvas with subtle anti-over-sharp smoothing."""
    img = trim_alpha(img)
    hi = size * 2  # 1024 supersample
    m_hi = margin * 2
    canvas = Image.new('RGBA', (hi, hi), (0, 0, 0, 0))

    if bg_pill_color is not None:
        mask = Image.new('L', (hi, hi), 0)
        md = ImageDraw.Draw(mask)
        pad = 64
        md.rounded_rectangle([pad, pad, hi - pad, hi - pad], radius=pill_radius * 2, fill=255)
        pill = Image.new('RGBA', (hi, hi), bg_pill_color)
        canvas.paste(pill, (0, 0), mask)
        m_hi = int(margin * 2.7)

    max_w = hi - m_hi * 2
    max_h = hi - m_hi * 2
    scale = min(max_w / max(1, img.width), max_h / max(1, img.height))
    nw = max(1, int(round(img.width * scale)))
    nh = max(1, int(round(img.height * scale)))
    resized = img.resize((nw, nh), Image.Resampling.LANCZOS)

    ox = (hi - nw) // 2
    oy = (hi - nh) // 2
    canvas.alpha_composite(resized, (ox, oy))

    # Gentle softening so ultra-sharp vectors sit naturally on game UI without aliasing/glare
    canvas = canvas.filter(ImageFilter.GaussianBlur(radius=0.55))
    out = canvas.resize((size, size), Image.Resampling.LANCZOS)
    return out

def compose_lockup(icon_path, text_path=None, fallback_word=None, word_color=(248, 250, 252, 255),
                   icon_ratio=1.0, gap=32, strip_icon_bg=False, lighten_icon_dark=False,
                   bg_pill_color=None, rounded_icon=False):
    icon = Image.open(icon_path).convert('RGBA')
    if strip_icon_bg:
        icon = strip_solid_bg(icon)
    else:
        icon = trim_alpha(icon)
    if lighten_icon_dark:
        icon = lighten_dark_neutral_text(icon)
    if rounded_icon:
        # Clean circular/squircle mask for square exchange icons
        s = min(icon.width, icon.height)
        icon = ImageOps.fit(icon, (s, s), Image.Resampling.LANCZOS)
        mask = Image.new('L', (s, s), 0)
        ImageDraw.Draw(mask).rounded_rectangle([0, 0, s-1, s-1], radius=int(s*0.24), fill=255)
        tmp = Image.new('RGBA', (s, s), (0, 0, 0, 0))
        tmp.paste(icon, (0, 0), mask)
        icon = tmp

    target_h = 220
    ih = int(target_h * icon_ratio)
    iw = max(1, int(round(icon.width * (ih / max(1, icon.height)))))
    icon_r = icon.resize((iw, ih), Image.Resampling.LANCZOS)

    if text_path and os.path.exists(text_path):
        txt_img = trim_alpha(Image.open(text_path).convert('RGBA'))
        th = int(target_h * 0.72)
        tw = max(1, int(round(txt_img.width * (th / max(1, txt_img.height)))))
        txt_r = txt_img.resize((tw, th), Image.Resampling.LANCZOS)
    elif fallback_word:
        fnt = load_font(168, bold=True)
        dummy = Image.new('RGBA', (1600, 320), (0, 0, 0, 0))
        dr = ImageDraw.Draw(dummy)
        dr.text((20, 40), fallback_word, font=fnt, fill=word_color)
        txt_r = trim_alpha(dummy)
        th = int(target_h * 0.68)
        tw = max(1, int(round(txt_r.width * (th / max(1, txt_r.height)))))
        txt_r = txt_r.resize((tw, th), Image.Resampling.LANCZOS)
    else:
        return gentle_soften_and_fit(icon, bg_pill_color=bg_pill_color)

    # Decide horizontal vs stacked based on aspect ratio so it stays bold & readable inside 512x512
    total_w = iw + gap + txt_r.width
    total_h = max(ih, txt_r.height)
    if total_w > total_h * 3.8:
        # Stack vertically (emblem on top, wordmark below) for very wide wordmarks!
        sw = max(iw, txt_r.width)
        sh = ih + 38 + txt_r.height
        comp = Image.new('RGBA', (sw + 20, sh + 20), (0, 0, 0, 0))
        comp.alpha_composite(icon_r, ((sw - iw)//2 + 10, 10))
        comp.alpha_composite(txt_r, ((sw - txt_r.width)//2 + 10, ih + 48))
    else:
        comp = Image.new('RGBA', (total_w + 20, total_h + 20), (0, 0, 0, 0))
        comp.alpha_composite(icon_r, (10, (total_h - ih)//2 + 10))
        comp.alpha_composite(txt_r, (10 + iw + gap, (total_h - txt_r.height)//2 + 10))

    return gentle_soften_and_fit(comp, margin=42, bg_pill_color=bg_pill_color)

def rpath(fn): return os.path.join(RAW_DIR, fn)
def upath(fn): return os.path.join(UPLOAD_DIR, fn)

results = {}

# 1. ChatGPT (official OpenAI blossom emblem + clean "ChatGPT" wordmark — NOT app icon!)
results['custom_chatgpt'] = compose_lockup(rpath('lobe_openai.png'), fallback_word='ChatGPT', gap=30)

# 2. Claude (official Claude coral starburst + official Claude serif wordmark — NOT app icon!)
results['custom_claude'] = compose_lockup(rpath('lobe_claude-color.png'), text_path=rpath('lobe_claude-text.png'), gap=28)

# 3. DeepSeek (official whale emblem + official wordmark)
results['custom_deepseek'] = compose_lockup(rpath('lobe_deepseek-color.png'), text_path=rpath('lobe_deepseek-text.png'), gap=26)

# 4. Grok (official Grok mark + official wordmark)
results['custom_grok'] = compose_lockup(rpath('lobe_grok.png'), text_path=rpath('lobe_grok-text.png'), gap=26)

# 5. Mistral AI (official pixel M + official wordmark)
results['custom_mistral'] = compose_lockup(rpath('lobe_mistral-color.png'), text_path=rpath('lobe_mistral-text.png'), gap=28)

# 6. Inflection AI (official Inflection mark + wordmark)
results['custom_inflection'] = compose_lockup(rpath('lobe_inflection.png'), text_path=rpath('lobe_inflection-text.png'), gap=26)

# 7. Zhipu AI (English identity as requested: official Zhipu color emblem + Z.ai English wordmark — avoids double Z!)
results['custom_zhipu'] = compose_lockup(rpath('lobe_zhipu-color.png'), text_path=rpath('lobe_zai-text.png'), gap=28)

# 8. Kimi (official Kimi brand wordmark — avoids double K!)
results['custom_kimi'] = gentle_soften_and_fit(Image.open(rpath('lobe_kimi-text.png')), margin=56)

# 9. Qwen (official Qwen purple emblem + official wordmark)
results['custom_qwen'] = compose_lockup(rpath('lobe_qwen-color.png'), text_path=rpath('lobe_qwen-text.png'), gap=28)

# 10. Tencent Yuanbao (official color emblem + official wordmark)
results['custom_yuanbao'] = compose_lockup(rpath('lobe_yuanbao-color.png'), text_path=rpath('lobe_yuanbao-text.png'), gap=28)

# 11. ERNIE / Wenxin (official color emblem + official wordmark)
results['custom_ernie'] = compose_lockup(rpath('lobe_wenxin-color.png'), text_path=rpath('lobe_wenxin-text.png'), gap=28)

# 12. Bilibili (official Bilibili 2023 pink logo from Wikimedia)
results['custom_bilibili'] = gentle_soften_and_fit(Image.open(rpath('wiki_bilibili_wiki.png')), margin=40)

# 13. McDonald's (official Golden Arches)
results['custom_mcdonalds'] = gentle_soften_and_fit(Image.open(rpath('wiki_mcdonalds.png')), margin=52)

# 14. Burger King (official 2020 emblem)
results['custom_burgerking'] = gentle_soften_and_fit(Image.open(rpath('wiki_burgerking.png')), margin=48)

# 15. KFC (iconic KFC red #E4002B rounded brand card with crisp white KFC wordmark so it pops on dark UI!)
kfc_img = Image.open(rpath('wiki_kfc.png')).convert('RGBA')
kfc_white = lighten_dark_neutral_text(kfc_img, luma_thresh=140, sat_thresh=50)
results['custom_kfc'] = gentle_soften_and_fit(kfc_white, margin=46, bg_pill_color=(228, 0, 43, 255), pill_radius=88)

# 16. USDC (official Circle USDC coin + crisp white USDC wordmark)
usdc_src = rpath('wiki_usdc.png') if os.path.exists(rpath('wiki_usdc.png')) else rpath('direct_usdc_cc.png')
results['custom_usdc'] = compose_lockup(usdc_src, fallback_word='USDC', gap=28)

# 17. Gate.io (official CoinMarketCap exchange mark + Gate.io wordmark)
results['custom_gateio'] = compose_lockup(rpath('extra_gateio_cmc.png'), fallback_word='Gate.io', gap=26, rounded_icon=True)

# 18. Bitget (official Wikimedia Bitget logo, dark text lightened for dark UI!)
bg_img = Image.open(rpath('wiki_bitget.png')).convert('RGBA')
bg_img = lighten_dark_neutral_text(bg_img, luma_thresh=95, sat_thresh=35)
results['custom_bitget'] = gentle_soften_and_fit(bg_img, margin=42)

# 19. HTX (official CoinMarketCap HTX mark + crisp white HTX wordmark)
results['custom_htx'] = compose_lockup(rpath('extra_htx_coinmarketcap.png'), fallback_word='HTX', gap=28, rounded_icon=True)

# 20. BitMart (official CoinMarketCap crisp BitMart mark + crisp white BitMart wordmark)
bm_src = rpath('extra_bitmart_cmc.png') if os.path.exists(rpath('extra_bitmart_cmc.png')) else rpath('direct_bitmart_cg.png')
results['custom_bitmart'] = compose_lockup(bm_src, fallback_word='BitMart', gap=26, rounded_icon=True)

# 21. Saily (official Saily yellow brand icon + crisp white Saily wordmark)
results['custom_saily'] = compose_lockup(rpath('direct_saily_g.png'), fallback_word='Saily', gap=26, rounded_icon=True)

# 22. DPT (user uploaded crisp white DPT emblem + DPT wordmark on dark background -> transparent white!)
dpt_raw = strip_solid_bg(Image.open(upath('media_1795700209693_a14a717f.jpg')), tol=46, feather=28)
results['custom_dpt'] = gentle_soften_and_fit(dpt_raw, margin=44)

# 23. MPChat (user uploaded crisp logo -> strip white bg + brighten black "MPChat" text to crisp white, keep green feather!)
mp_raw = strip_solid_bg(Image.open(upath('media_1795700206249_8d501fde.jpg')), tol=38, feather=26)
mp_raw = lighten_dark_neutral_text(mp_raw, luma_thresh=95, sat_thresh=35)
results['custom_mpchat'] = gentle_soften_and_fit(mp_raw, margin=42)

# 24. dtcpay (user uploaded crisp logo -> strip white bg + brighten black "pay" to crisp white, keep cyan hex & "dtc"!)
dtc_raw = strip_solid_bg(Image.open(upath('media_1795700200009_cc387ad5.jpg')), tol=38, feather=26)
dtc_raw = lighten_dark_neutral_text(dtc_raw, luma_thresh=95, sat_thresh=35)
results['custom_dtcpay'] = gentle_soften_and_fit(dtc_raw, margin=42)

# 25. YPT (user uploaded vibrant emerald-green brand logo -> keep iconic emerald rounded brand card with transparent corners!)
ypt_raw = strip_solid_bg(Image.open(upath('media_1795700202629_e2c100b9.jpg')), tol=55, feather=30)
results['custom_ypt'] = gentle_soften_and_fit(ypt_raw, margin=44, bg_pill_color=(0, 200, 83, 255), pill_radius=88)

# Save all 25 PNGs and build a 5x5 dark-UI contact sheet for visual QA!
keys = list(results.keys())
for k, im in results.items():
    out_p = os.path.join(OUT_DIR, f'{k}.png')
    im.save(out_p, 'PNG', optimize=True)
    # Verify transparent corners
    c = [im.getpixel((0,0))[3], im.getpixel((511,0))[3], im.getpixel((0,511))[3], im.getpixel((511,511))[3]]
    print(f'SAVED {k}.png | 512x512 | corner alphas={c}')

# Build 5x5 contact sheet on EM2026 dark navy card background (#141B29)
cell = 220
pad = 16
cols = 5
rows = (len(keys) + cols - 1) // cols
sheet = Image.new('RGBA', (cols * (cell + pad) + pad, rows * (cell + pad + 26) + pad), (14, 21, 37, 255))
dr = ImageDraw.Draw(sheet)
lbl_font = load_font(16, bold=True)
for idx, k in enumerate(keys):
    r, c = divmod(idx, cols)
    x = pad + c * (cell + pad)
    y = pad + r * (cell + pad + 26)
    dr.rounded_rectangle([x, y, x + cell, y + cell], radius=14, fill=(24, 34, 54, 255), outline=(48, 66, 98, 255), width=2)
    thumb = results[k].resize((cell - 20, cell - 20), Image.Resampling.LANCZOS)
    sheet.alpha_composite(thumb, (x + 10, y + 10))
    dr.text((x + 8, y + cell + 4), k.replace('custom_', ''), font=lbl_font, fill=(210, 224, 245, 255))

sheet.save(CONTACT_SHEET, 'PNG')
print('Contact sheet saved ->', CONTACT_SHEET)
