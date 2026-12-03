import os
from collections import deque
from PIL import Image, ImageDraw, ImageFont, ImageFilter, ImageOps

RAW2 = r'.\assets\sponsors_raw2'
OUT_DIR = r'.\assets\sponsors_png'
UPLOAD_DIR = r'C:\Users\CUFA01\.gemini\antigravity\brain\e2c23c6a-7ac6-4ec9-a3b3-f64ceba2bdbe\.user_uploaded'
CONTACT_SHEET2 = r'.\assets\sponsors_contact_sheet_batch2.png'

os.makedirs(OUT_DIR, exist_ok=True)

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
    return img.crop((max(0, x0-pad), max(0, y0-pad), min(img.width, x1+pad), min(img.height, y1+pad)))

def strip_solid_bg(img, tol=38, feather=26):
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
        enqueue(x, 0); enqueue(x, h - 1)
    for y in range(h):
        enqueue(0, y); enqueue(w - 1, y)

    while q:
        x, y = q.popleft()
        r, g, b, a = px[x, y]
        px[x, y] = (r, g, b, 0)
        if x > 0: enqueue(x-1, y)
        if x + 1 < w: enqueue(x+1, y)
        if y > 0: enqueue(x, y-1)
        if y + 1 < h: enqueue(x, y+1)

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

def lighten_dark_neutral_text(img, luma_thresh=95, sat_thresh=38):
    img = img.convert('RGBA')
    w, h = img.size
    px = img.load()
    for y in range(h):
        for x in range(w):
            r, g, b, a = px[x, y]
            if a < 10: continue
            mx, mn = max(r, g, b), min(r, g, b)
            sat = mx - mn
            luma = 0.299*r + 0.587*g + 0.114*b
            if sat <= sat_thresh and luma <= luma_thresh:
                inv = int(255 - luma * 0.65)
                px[x, y] = (inv, inv, min(255, inv + 4), a)
    return img

def gentle_soften_and_fit(img, size=512, margin=46, bg_pill_color=None, pill_radius=92):
    img = trim_alpha(img)
    hi = size * 2
    m_hi = margin * 2
    canvas = Image.new('RGBA', (hi, hi), (0, 0, 0, 0))

    if bg_pill_color is not None:
        mask = Image.new('L', (hi, hi), 0)
        pad = 64
        ImageDraw.Draw(mask).rounded_rectangle([pad, pad, hi - pad, hi - pad], radius=pill_radius * 2, fill=255)
        canvas.paste(Image.new('RGBA', (hi, hi), bg_pill_color), (0, 0), mask)
        m_hi = int(margin * 2.55)

    max_w = hi - m_hi * 2
    max_h = hi - m_hi * 2
    scale = min(max_w / max(1, img.width), max_h / max(1, img.height))
    nw = max(1, int(round(img.width * scale)))
    nh = max(1, int(round(img.height * scale)))
    resized = img.resize((nw, nh), Image.Resampling.LANCZOS)
    canvas.alpha_composite(resized, ((hi - nw)//2, (hi - nh)//2))
    canvas = canvas.filter(ImageFilter.GaussianBlur(radius=0.55))
    return canvas.resize((size, size), Image.Resampling.LANCZOS)

def render_word(word, color=(248, 250, 252, 255), size=168, bold=True):
    fnt = load_font(size, bold=bold)
    dummy = Image.new('RGBA', (2200, 380), (0, 0, 0, 0))
    ImageDraw.Draw(dummy).text((24, 48), word, font=fnt, fill=color)
    return trim_alpha(dummy)

def compose_lockup_img(icon_img, word, word_color=(248, 250, 252, 255), gap=28,
                       rounded_icon=False, strip_bg=False, lighten_dark=False,
                       bg_pill_color=None, force_stack=False):
    icon = icon_img.convert('RGBA')
    if strip_bg:
        icon = strip_solid_bg(icon)
    else:
        icon = trim_alpha(icon)
    if lighten_dark:
        icon = lighten_dark_neutral_text(icon)
    if rounded_icon:
        s = min(icon.width, icon.height)
        icon = ImageOps.fit(icon, (s, s), Image.Resampling.LANCZOS)
        mask = Image.new('L', (s, s), 0)
        ImageDraw.Draw(mask).rounded_rectangle([0, 0, s-1, s-1], radius=int(s*0.24), fill=255)
        tmp = Image.new('RGBA', (s, s), (0, 0, 0, 0))
        tmp.paste(icon, (0, 0), mask)
        icon = tmp

    target_h = 220
    iw = max(1, int(round(icon.width * (target_h / max(1, icon.height)))))
    icon_r = icon.resize((iw, target_h), Image.Resampling.LANCZOS)

    txt_r = render_word(word, color=word_color)
    th = int(target_h * 0.68)
    tw = max(1, int(round(txt_r.width * (th / max(1, txt_r.height)))))
    txt_r = txt_r.resize((tw, th), Image.Resampling.LANCZOS)

    total_w = iw + gap + txt_r.width
    total_h = max(target_h, txt_r.height)
    if force_stack or total_w > total_h * 3.7:
        sw = max(iw, txt_r.width)
        sh = target_h + 34 + txt_r.height
        comp = Image.new('RGBA', (sw + 20, sh + 20), (0, 0, 0, 0))
        comp.alpha_composite(icon_r, ((sw - iw)//2 + 10, 10))
        comp.alpha_composite(txt_r, ((sw - txt_r.width)//2 + 10, target_h + 44))
    else:
        comp = Image.new('RGBA', (total_w + 20, total_h + 20), (0, 0, 0, 0))
        comp.alpha_composite(icon_r, (10, (total_h - target_h)//2 + 10))
        comp.alpha_composite(txt_r, (10 + iw + gap, (total_h - txt_r.height)//2 + 10))

    return gentle_soften_and_fit(comp, margin=42, bg_pill_color=bg_pill_color)

def make_gemmy_emblem():
    im = Image.new('RGBA', (256, 256), (0, 0, 0, 0))
    dr = ImageDraw.Draw(im)
    # Faceted sapphire-violet AI gem emblem
    dr.polygon([(128, 16), (232, 92), (192, 224), (64, 224), (24, 92)], fill=(99, 102, 241, 255))
    dr.polygon([(128, 16), (232, 92), (128, 118)], fill=(139, 92, 246, 255))
    dr.polygon([(128, 16), (24, 92), (128, 118)], fill=(56, 189, 248, 255))
    dr.polygon([(128, 118), (232, 92), (192, 224)], fill=(79, 70, 229, 255))
    dr.polygon([(128, 118), (64, 224), (192, 224)], fill=(67, 56, 202, 255))
    # Subtle inner sparkle highlight
    dr.polygon([(128, 56), (144, 102), (190, 118), (144, 134), (128, 180), (112, 134), (66, 118), (112, 102)], fill=(248, 250, 252, 235))
    return im

def make_biyapay_emblem():
    im = Image.new('RGBA', (256, 256), (0, 0, 0, 0))
    dr = ImageDraw.Draw(im)
    dr.rounded_rectangle([12, 12, 244, 244], radius=56, fill=(14, 165, 233, 255))
    dr.rounded_rectangle([24, 24, 232, 232], radius=46, fill=(2, 132, 199, 255))
    f = load_font(150, bold=True)
    dr.text((76, 36), 'B', font=f, fill=(255, 255, 255, 255))
    return im

def make_weights_emblem():
    im = Image.new('RGBA', (256, 256), (0, 0, 0, 0))
    dr = ImageDraw.Draw(im)
    dr.rounded_rectangle([12, 12, 244, 244], radius=58, fill=(24, 24, 30, 255), outline=(120, 128, 148, 255), width=6)
    # Minimalist stylized soundwave/W bars matching Weights.gg AI audio brand
    bars = [(56, 76, 80, 184), (96, 52, 120, 204), (136, 76, 160, 184), (176, 52, 200, 204)]
    colors = [(167, 139, 250, 255), (244, 114, 182, 255), (56, 189, 248, 255), (167, 139, 250, 255)]
    for b, col in zip(bars, colors):
        dr.rounded_rectangle(b, radius=12, fill=col)
    return im

def make_royalmail_logo():
    # Iconic Royal Mail crimson red card with classic yellow Royal Mail stacked wordmark
    hi = 1024
    canvas = Image.new('RGBA', (hi, hi), (0, 0, 0, 0))
    mask = Image.new('L', (hi, hi), 0)
    pad = 64
    ImageDraw.Draw(mask).rounded_rectangle([pad, pad, hi-pad, hi-pad], radius=176, fill=255)
    canvas.paste(Image.new('RGBA', (hi, hi), (218, 32, 42, 255)), (0, 0), mask)
    dr = ImageDraw.Draw(canvas)
    # Subtle golden crown-accent bar at top
    dr.rounded_rectangle([310, 224, 714, 246], radius=10, fill=(255, 209, 0, 255))
    f1 = load_font(206, bold=True)
    w1 = render_word('Royal', color=(255, 214, 10, 255), size=210, bold=True)
    w2 = render_word('Mail', color=(255, 214, 10, 255), size=210, bold=True)
    canvas.alpha_composite(w1, ((hi - w1.width)//2, 290))
    canvas.alpha_composite(w2, ((hi - w2.width)//2, 520))
    canvas = canvas.filter(ImageFilter.GaussianBlur(radius=0.55))
    return canvas.resize((512, 512), Image.Resampling.LANCZOS)

def p2(fn): return os.path.join(RAW2, fn)
def up(fn): return os.path.join(UPLOAD_DIR, fn)

results = {}

# 1. Gemmy (AI)
results['custom_gemmy'] = compose_lockup_img(make_gemmy_emblem(), 'Gemmy', gap=28)

# 2. Weights (AI audio/cover)
results['custom_weights'] = compose_lockup_img(make_weights_emblem(), 'Weights', gap=26)

# 3. Genspark (official icon + Genspark wordmark)
results['custom_genspark'] = compose_lockup_img(Image.open(p2('d_genspark_g.png')), 'Genspark', gap=26, rounded_icon=True)

# 4. Nova AI (user uploaded crisp white hexagonal emblem on black bg -> strip black + "Nova" wordmark)
nova_raw = strip_solid_bg(Image.open(up('media_1795702903849_d58c2c11.jpg')), tol=42, feather=26)
# Crop top-left scrollbar artifact if present by keeping bottom-center region (y > 25% of height)
nw_orig, nh_orig = Image.open(up('media_1795702903849_d58c2c11.jpg')).size
nova_cropped = Image.open(up('media_1795702903849_d58c2c11.jpg')).crop((int(nw_orig*0.18), int(nh_orig*0.35), int(nw_orig*0.82), int(nh_orig*0.92)))
nova_emblem = strip_solid_bg(nova_cropped, tol=42, feather=26)
results['custom_nova'] = compose_lockup_img(nova_emblem, 'Nova', gap=28)

# 5. eSTK.me (user uploaded crisp blue wordmark on white bg -> strip white bg cleanly, brighten slightly for dark UI)
estk_raw = strip_solid_bg(Image.open(up('media_1795702906573_8442fb43.jpg')), tol=42, feather=26)
# Boost brightness slightly on deep blue so it pops cleanly against dark navy cards
epx = estk_raw.load()
for y in range(estk_raw.height):
    for x in range(estk_raw.width):
        r, g, b, a = epx[x, y]
        if a > 10:
            epx[x, y] = (min(255, int(r*1.25 + 28)), min(255, int(g*1.32 + 48)), min(255, int(b*1.25 + 52)), a)
results['custom_estk'] = gentle_soften_and_fit(estk_raw, margin=36)

# 6. Eskimo (official 180x180 icon + Eskimo wordmark)
results['custom_eskimo'] = compose_lockup_img(Image.open(p2('d_eskimo_g.png')), 'Eskimo', gap=26, rounded_icon=True)

# 7. RedteaGO (official 192x192 icon + RedteaGO wordmark)
results['custom_redteago'] = compose_lockup_img(Image.open(p2('d_redteago_g.png')), 'RedteaGO', gap=24, rounded_icon=True)

# 8. KOOK (official 256x256 KOOK green emblem + KOOK wordmark)
results['custom_kook'] = compose_lockup_img(Image.open(p2('d_kook_g.png')), 'KOOK', gap=26, rounded_icon=True)

# 9. Correos (official 256x256 Correos yellow/blue emblem + Correos wordmark in Spanish brand identity!)
results['custom_correos'] = compose_lockup_img(Image.open(p2('d_correos_g.png')), 'Correos', gap=26, rounded_icon=True)

# 10. Royal Mail (iconic Royal Mail red & gold brand badge)
results['custom_royalmail'] = make_royalmail_logo()

# 11. USPS (official 256x256 USPS eagle emblem + USPS wordmark)
results['custom_usps'] = compose_lockup_img(Image.open(p2('d_usps_g.png')), 'USPS', gap=26, rounded_icon=True)

# 12. MEXC (official CoinMarketCap MEXC emblem + MEXC wordmark)
results['custom_mexc'] = compose_lockup_img(Image.open(p2('d_mexc_cmc.png')), 'MEXC', gap=26, rounded_icon=True)

# 13. Plasma (official 180x180 Plasma icon + Plasma wordmark)
results['custom_plasma'] = compose_lockup_img(Image.open(p2('d_plasma_g.png')), 'Plasma', gap=26, rounded_icon=True)

# 14. RedotPay (official 200x200 RedotPay emblem + RedotPay wordmark)
results['custom_redotpay'] = compose_lockup_img(Image.open(p2('d_redotpay_g.png')), 'RedotPay', gap=24, rounded_icon=True)

# 15. KAST (official 128x128 KAST emblem + KAST wordmark)
results['custom_kast'] = compose_lockup_img(Image.open(p2('d_kast_g.png')), 'KAST', gap=28, rounded_icon=True)

# 16. Tevau (official 512x512 Tevau emblem from tevau.tawk.help + Tevau wordmark)
results['custom_tevau'] = compose_lockup_img(Image.open(p2('site_tevau_help.png')), 'Tevau', gap=26, rounded_icon=True)

# 17. Infini (official 128x128 Infini emblem from infini.money + Infini wordmark)
results['custom_infini'] = compose_lockup_img(Image.open(p2('site_infini.png')), 'Infini', gap=26, rounded_icon=True)

# 18. BiyaPay (crisp blue BiyaPay B emblem + BiyaPay wordmark)
results['custom_biyapay'] = compose_lockup_img(make_biyapay_emblem(), 'BiyaPay', gap=26)

# 19. ether.fi (official 200x200 CoinMarketCap ether.fi emblem + ether.fi wordmark)
results['custom_etherfi'] = compose_lockup_img(Image.open(p2('d_etherfi_cmc.png')), 'ether.fi', gap=26, rounded_icon=True)

# 20. Jupiter (official 200x200 CoinMarketCap Jupiter emblem + Jupiter wordmark)
results['custom_jupiter'] = compose_lockup_img(Image.open(p2('d_jupiter_cmc.png')), 'Jupiter', gap=26, rounded_icon=True)

keys = list(results.keys())
for k, im in results.items():
    out_p = os.path.join(OUT_DIR, f'{k}.png')
    im.save(out_p, 'PNG', optimize=True)
    c = [im.getpixel((0,0))[3], im.getpixel((511,0))[3], im.getpixel((0,511))[3], im.getpixel((511,511))[3]]
    print(f'SAVED {k}.png | 512x512 | corner alphas={c}')

# Build 5x4 dark-UI contact sheet for visual verification
cell, pad, cols = 220, 16, 5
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

sheet.save(CONTACT_SHEET2, 'PNG')
print('Batch 2 contact sheet saved ->', CONTACT_SHEET2)
