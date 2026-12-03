"""Generate yearless fallback + 2020..2036 yearly Major logos for all 21 cities.

- Preserves original ornate/native digits wherever possible (e.g., Shanghai's ornate '20'
  and original orange '2'/'4'; Cologne/Katowice/Berlin/Cluj-Napoca's original '20').
- Preserves original pre-2020 logos (berlin_2019, london_2018, cluj-napoca_2015).
- Outputs 512x512 RGBA transparent PNGs to assets/tournaments_png/:
    major_<id>.png              (yearless fallback for years outside 2020..2036)
    major_<id>_2020.png .. 2036 (exact year-matched Major logos)
"""

from pathlib import Path
import shutil
import numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(r".")
ASSETS = ROOT / "assets" / "tournaments_png"
ORIG_BACKUP = Path(r"C:\Users\CUFA01\.gemini\antigravity\brain\e2c23c6a-7ac6-4ec9-a3b3-f64ceba2bdbe\scratch\major_originals_backup")
PREVIEW_DIR = Path(r"C:\Users\CUFA01\.gemini\antigravity\brain\e2c23c6a-7ac6-4ec9-a3b3-f64ceba2bdbe\scratch\yearly_all_preview")
FONTS_DIR = Path(r"C:\Windows\Fonts")

YEARS = list(range(2020, 2037))  # 2020..2036

ALL_CITIES = [
    "antwerp", "atlanta", "austin", "berlin", "boston", "budapest", "buenos-aires",
    "cluj-napoca", "cologne", "columbus", "copenhagen", "jonkoping", "katowice",
    "krakow", "las-vegas", "london", "paris", "rio", "shanghai", "singapore", "stockholm"
]


def ensure_backups():
    ORIG_BACKUP.mkdir(parents=True, exist_ok=True)
    PREVIEW_DIR.mkdir(parents=True, exist_ok=True)
    for cid in ALL_CITIES:
        src = ASSETS / f"major_{cid}.png"
        dst = ORIG_BACKUP / f"major_{cid}.png"
        if not dst.exists() and src.exists():
            shutil.copy2(src, dst)


def load_orig(cid: str) -> Image.Image:
    return Image.open(ORIG_BACKUP / f"major_{cid}.png").convert("RGBA")


def pick_font(candidates, size):
    for name in candidates:
        p = FONTS_DIR / name
        if p.exists():
            return ImageFont.truetype(str(p), size)
    return ImageFont.truetype(str(FONTS_DIR / "segoeuib.ttf"), size)


def find_h_bands(alpha_arr, min_gap=4):
    row_has = (alpha_arr > 20).any(axis=1)
    bands, in_b, s = [], False, 0
    for y, v in enumerate(row_has):
        if v and not in_b:
            s, in_b = y, True
        elif not v and in_b:
            bands.append((s, y - 1))
            in_b = False
    if in_b:
        bands.append((s, len(row_has) - 1))
    merged = []
    for b in bands:
        if merged and b[0] - merged[-1][1] <= min_gap:
            merged[-1] = (merged[-1][0], b[1])
        else:
            merged.append(b)
    return merged


def find_x_tokens(alpha_band, min_gap=6):
    col_has = (alpha_band > 20).any(axis=0)
    segs, in_s, s = [], False, 0
    for x, v in enumerate(col_has):
        if v and not in_s:
            s, in_s = x, True
        elif not v and in_s:
            segs.append((s, x - 1))
            in_s = False
    if in_s:
        segs.append((s, len(col_has) - 1))
    merged = []
    for seg in segs:
        if merged and seg[0] - merged[-1][1] <= min_gap:
            merged[-1] = (merged[-1][0], seg[1])
        else:
            merged.append(seg)
    return merged


def render_digit_tight(ch, font, color_rgba, target_h, x_scale=1.0, italic_shear=0.0):
    tmp = Image.new("RGBA", (220, 220), (0, 0, 0, 0))
    d = ImageDraw.Draw(tmp)
    d.text((110, 110), ch, fill=color_rgba, font=font, anchor="mm")
    bb = tmp.getbbox()
    if not bb:
        return Image.new("RGBA", (1, max(1, int(target_h))), (0, 0, 0, 0))
    crop = tmp.crop(bb)
    if italic_shear != 0.0:
        w, h = crop.size
        extra = int(abs(italic_shear) * h) + 4
        crop = crop.transform(
            (w + extra, h),
            Image.Transform.AFFINE,
            (1, italic_shear, -extra / 2.0 if italic_shear > 0 else 0, 0, 1, 0),
            resample=Image.Resampling.BICUBIC,
        )
        bb2 = crop.getbbox()
        if bb2:
            crop = crop.crop(bb2)
    w, h = crop.size
    new_h = max(1, int(round(target_h)))
    new_w = max(1, int(round(w * (new_h / float(h)) * x_scale)))
    return crop.resize((new_w, new_h), Image.Resampling.LANCZOS)


def save_both(cid: str, yearless_im: Image.Image, yearly_map: dict):
    yearless_im.save(ASSETS / f"major_{cid}.png", "PNG")
    for yr, im in yearly_map.items():
        im.save(ASSETS / f"major_{cid}_{yr}.png", "PNG")


# ---------------------------------------------------------------------------
# 1. IEM Cologne (2026) & IEM Katowice (2022) — keep original '20' untouched!
# ---------------------------------------------------------------------------
def process_iem_bottom_year(cid: str, orig_year: str):
    im = load_orig(cid)
    arr = np.array(im)
    bands = find_h_bands(arr[:, :, 3], min_gap=4)
    y0, y1 = bands[-1]
    words = find_x_tokens(arr[y0:y1 + 1, :, 3], min_gap=18)
    yr_x0, yr_x1 = words[-1]
    keep_x0, keep_x1 = words[0][0], words[-2][1]

    # Yearless: drop year word, center remaining text
    keep_crop = im.crop((keep_x0, y0, keep_x1 + 1, y1 + 1))
    yl_arr = arr.copy()
    yl_arr[y0:y1 + 1, :, :] = 0
    yearless = Image.fromarray(yl_arr, "RGBA")
    upper_cols = np.where((yl_arr[:y0, :, 3] > 20).any(axis=0))[0]
    cx = int(round((upper_cols[0] + upper_cols[-1]) / 2.0)) if len(upper_cols) else 256
    yearless.paste(keep_crop, (cx - keep_crop.width // 2, y0), keep_crop)

    # Extract exact 4 digit boxes from original year
    digits = find_x_tokens(arr[y0:y1 + 1, yr_x0:yr_x1 + 1, 3], min_gap=3)
    digits = [(yr_x0 + a, yr_x0 + b) for a, b in digits]
    # Sample exact yellow color
    yr_slice = arr[y0:y1 + 1, yr_x0:yr_x1 + 1]
    vis = yr_slice[yr_slice[:, :, 3] > 200]
    yellow = tuple(int(np.median(vis[:, c])) for c in range(3)) + (255,)

    # Reusable original digit crops!
    orig_glyphs = {}
    if len(digits) == 4:
        for idx, ch in enumerate(orig_year):
            dx0, dx1 = digits[idx]
            if ch not in orig_glyphs:
                orig_glyphs[ch] = im.crop((dx0, y0, dx1 + 1, y1 + 1))
        # Keep original "20" (digits[0], digits[1]) 100% untouched; erase only last 2 digits!
        erase_x0 = digits[2][0] - 2
        d2_cx = (digits[2][0] + digits[2][1]) // 2
        d3_cx = (digits[3][0] + digits[3][1]) // 2
    else:
        erase_x0 = yr_x0 + (yr_x1 - yr_x0) // 2
        slot = (yr_x1 - yr_x0) / 4.0
        d2_cx = int(round(yr_x0 + 2.5 * slot))
        d3_cx = int(round(yr_x0 + 3.5 * slot))

    base_20_arr = arr.copy()
    base_20_arr[max(0, y0 - 2):min(512, y1 + 3), erase_x0:min(512, yr_x1 + 4), :] = 0
    base_20 = Image.fromarray(base_20_arr, "RGBA")

    font = pick_font(["bahnschrift.ttf", "arialnb.ttf", "impact.ttf", "segoeuib.ttf"], 96)
    target_h = y1 - y0 + 1
    yearly = {}
    for yr in YEARS:
        s = str(yr)
        if s == orig_year:
            yearly[yr] = im.copy()
            continue
        out = base_20.copy()
        for ch, center_x in ((s[2], d2_cx), (s[3], d3_cx)):
            if ch in orig_glyphs:
                g = orig_glyphs[ch]
            else:
                g = render_digit_tight(ch, font, yellow, target_h=target_h, x_scale=0.76)
            out.paste(g, (center_x - g.width // 2, y0), g)
        yearly[yr] = out

    save_both(cid, yearless, yearly)
    print(f"[OK] {cid}: kept orig '20' + reused glyphs {list(orig_glyphs.keys())}")


# ---------------------------------------------------------------------------
# 2. Perfect World Shanghai Major (2024) — KEEP ORNATE '20' + REUSE ORANGE '2','4'!
# ---------------------------------------------------------------------------
def process_shanghai():
    im = load_orig("shanghai")
    arr = np.array(im)
    bands = find_h_bands(arr[:, :, 3], min_gap=4)
    y0, y1 = bands[-1]  # 372..403
    words = find_x_tokens(arr[y0:y1 + 1, :, 3], min_gap=15)
    # words[0] = MAJOR, words[1] = 2024
    maj_x0, maj_x1 = words[0]
    yr_x0, yr_x1 = words[1]

    # Yearless: center MAJOR cleanly
    maj_crop = im.crop((maj_x0, y0, maj_x1 + 1, y1 + 1))
    yl_arr = arr.copy()
    yl_arr[y0:y1 + 1, :, :] = 0
    yearless = Image.fromarray(yl_arr, "RGBA")
    upper_cols = np.where((yl_arr[:y0, :, 3] > 20).any(axis=0))[0]
    cx = int(round((upper_cols[0] + upper_cols[-1]) / 2.0)) if len(upper_cols) else 256
    yearless.paste(maj_crop, (cx - maj_crop.width // 2, y0), maj_crop)

    # Locate the 4 individual digits inside 2024:
    # '2' (white), ornate '0' (white+orange emblem), '2' (orange), '4' (orange)
    digits = find_x_tokens(arr[y0:y1 + 1, yr_x0:yr_x1 + 1, 3], min_gap=4)
    digits = [(yr_x0 + a, yr_x0 + b) for a, b in digits]
    print(f"[shanghai] 2024 digit boxes={digits}")

    # Sample exact orange from last 2 digits
    or_slice = arr[y0:y1 + 1, digits[-2][0]:yr_x1 + 1]
    vis_o = or_slice[(or_slice[:, :, 3] > 200) & (or_slice[:, :, 0] > 180) & (or_slice[:, :, 2] < 100)]
    orange = tuple(int(np.median(vis_o[:, c])) for c in range(3)) + (255,) if len(vis_o) else (241, 144, 27, 255)

    # Keep original '2' + ornate '0' (digits[0], digits[1]) 100% UNTOUCHED!
    # Also extract exact original orange '2' and '4' glyphs for reuse!
    orig_orange = {}
    if len(digits) == 4:
        orig_orange["2"] = im.crop((digits[2][0], y0, digits[2][1] + 1, y1 + 1))
        orig_orange["4"] = im.crop((digits[3][0], y0, digits[3][1] + 1, y1 + 1))
        erase_x0 = digits[2][0] - 2
        d2_cx = (digits[2][0] + digits[2][1]) // 2
        d3_cx = (digits[3][0] + digits[3][1]) // 2
        slot_w = digits[3][0] - digits[2][0]
    else:
        erase_x0 = 398
        d2_cx, d3_cx, slot_w = 420, 463, 43

    # Also build an orange-recolored copy of the ornate '0' for 2020 / 2030!
    if len(digits) >= 2:
        orn0 = im.crop((digits[1][0], y0, digits[1][1] + 1, y1 + 1)).copy()
        o_arr = np.array(orn0)
        # Recolor white pixels of ornate '0' to orange while keeping the inner highlight contrast!
        white_px = (o_arr[:, :, 3] > 30) & (o_arr[:, :, 2] > 140)
        o_arr[white_px, 0] = orange[0]
        o_arr[white_px, 1] = orange[1]
        o_arr[white_px, 2] = orange[2]
        orig_orange["0"] = Image.fromarray(o_arr, "RGBA")

    base_20_arr = arr.copy()
    base_20_arr[max(0, y0 - 2):min(512, y1 + 3), erase_x0:min(512, yr_x1 + 4), :] = 0
    base_20 = Image.fromarray(base_20_arr, "RGBA")

    font = pick_font(["segoeuib.ttf", "arialbd.ttf", "bahnschrift.ttf"], 96)
    target_h = y1 - y0 + 1
    yearly = {}
    for yr in YEARS:
        s = str(yr)
        if s == "2024":
            yearly[yr] = im.copy()
            continue
        out = base_20.copy()
        for ch, center_x in ((s[2], d2_cx), (s[3], d3_cx)):
            if ch in orig_orange:
                g = orig_orange[ch]
            else:
                g = render_digit_tight(ch, font, orange, target_h=target_h, x_scale=1.50)
                if g.width > slot_w - 4:
                    g = g.resize((slot_w - 4, target_h), Image.Resampling.LANCZOS)
            out.paste(g, (center_x - g.width // 2, y0), g)
        yearly[yr] = out

    save_both("shanghai", yearless, yearly)
    print(f"[OK] shanghai: kept ornate '20' + reused orange glyphs {list(orig_orange.keys())}")


# ---------------------------------------------------------------------------
# 3. StarLadder Berlin Major (2019) — preserve 2019, keep 'BERLIN 20' untouched!
# ---------------------------------------------------------------------------
def process_berlin():
    im = load_orig("berlin")
    im.save(ASSETS / "major_berlin_2019.png", "PNG")  # preserve pre-2020 original!
    arr = np.array(im)
    r, g, b, a = arr[:, :, 0].astype(int), arr[:, :, 1].astype(int), arr[:, :, 2].astype(int), arr[:, :, 3]

    red_mask = np.zeros((512, 512), dtype=bool)
    red_mask[265:335, :] = (a[265:335, :] > 180) & (r[265:335, :] > 120) & (g[265:335, :] < 75) & (b[265:335, :] < 75)

    def ribbon_mid_y(x_pos):
        col_red = np.where(red_mask[:, x_pos])[0]
        return (col_red.min() + col_red.max()) / 2.0 if len(col_red) else 300.0

    def erase_ribbon_range(src_arr, x_from, x_to):
        white_m = np.zeros_like(red_mask)
        for x in range(x_from, x_to):
            col_red = np.where(red_mask[:, x])[0]
            if len(col_red) < 10:
                continue
            cy0, cy1 = col_red.min() + 3, col_red.max() - 3
            for y in range(cy0, cy1 + 1):
                if a[y, x] > 180 and g[y, x] > 85 and b[y, x] > 85:
                    white_m[y, x] = True
        dil = white_m.copy()
        for dy in (-2, -1, 0, 1, 2):
            for dx in (-2, -1, 0, 1, 2):
                dil |= np.roll(np.roll(white_m, dy, axis=0), dx, axis=1)
        out = src_arr.copy()
        for x in range(x_from - 2, x_to + 2):
            col_red = np.where(red_mask[:, x])[0]
            if len(col_red) < 10:
                continue
            cy0, cy1 = col_red.min() + 2, col_red.max() - 2
            dirty = np.where(dil[cy0:cy1 + 1, x])[0] + cy0
            if len(dirty) == 0:
                continue
            clean = [y for y in range(cy0, cy1 + 1) if not dil[y, x] and red_mask[y, x]]
            if not clean:
                continue
            for y in dirty:
                above = [cy for cy in clean if cy < y]
                below = [cy for cy in clean if cy > y]
                if above and below:
                    ya, yb = above[-1], below[0]
                    t = (y - ya) / float(yb - ya)
                    out[y, x] = np.clip((1 - t) * src_arr[ya, x] + t * src_arr[yb, x], 0, 255).astype(np.uint8)
                elif above:
                    out[y, x] = src_arr[above[-1], x]
                elif below:
                    out[y, x] = src_arr[below[0], x]
        return out, white_m, dil

    # Build yearless: erase entire 150..360, then re-center BERLIN (157..258)
    clean_all, white_all, dil_all = erase_ribbon_range(arr, 150, 360)
    words = find_x_tokens(white_all.astype(np.uint8) * 255, min_gap=10)
    bx0, bx1 = words[0]
    shift_x = 256 - int(round((bx0 + bx1) / 2.0))
    yl_arr = clean_all.copy()
    for x in range(bx0 - 2, bx1 + 3):
        nx = x + shift_x
        if not (0 <= nx < 512):
            continue
        dy_arch = int(round(ribbon_mid_y(nx) - ribbon_mid_y(x)))
        col_red = np.where(red_mask[:, x])[0]
        if len(col_red) < 10:
            continue
        for y in range(col_red.min() + 2, col_red.max() - 1):
            if dil_all[y, x]:
                orig_px = arr[y, x].astype(float)
                bg_px = clean_all[y, x].astype(float)
                aw = np.clip((orig_px[1] - bg_px[1]) / max(1.0, 235.0 - bg_px[1]), 0.0, 1.0)
                if aw > 0.03:
                    ny = y + dy_arch
                    if 0 <= ny < 512:
                        dst_bg = clean_all[ny, nx].astype(float)
                        yl_arr[ny, nx] = np.clip(dst_bg * (1 - aw) + np.array([255, 255, 255, 255]) * aw, 0, 255).astype(np.uint8)
    yearless = Image.fromarray(yl_arr, "RGBA")

    # Build yearly: keep BERLIN + '20' untouched, erase only '19' (x=312..355)!
    yr_x0, yr_x1 = words[1]
    yr_digits = find_x_tokens(white_all[:, yr_x0:yr_x1 + 1].astype(np.uint8) * 255, min_gap=2)
    yr_digits = [(yr_x0 + a, yr_x0 + b) for a, b in yr_digits]
    if len(yr_digits) >= 4:
        erase_from = yr_digits[2][0] - 2
        d2_cx = (yr_digits[2][0] + yr_digits[2][1]) // 2
        d3_cx = (yr_digits[3][0] + yr_digits[3][1]) // 2
    else:
        erase_from = 311
        d2_cx, d3_cx = 321, 339

    base_20_arr, white_19, _ = erase_ribbon_range(arr, erase_from, 356)
    base_20 = Image.fromarray(base_20_arr, "RGBA")
    yr_ys = np.where(white_19)[0]
    target_h = int(yr_ys.max() - yr_ys.min() + 1) if len(yr_ys) else 22
    font = pick_font(["impact.ttf", "arialbd.ttf", "segoeuib.ttf"], 84)

    yearly = {}
    for yr in YEARS:
        out = base_20.copy()
        s = str(yr)
        for ch, cx in ((s[2], d2_cx), (s[3], d3_cx)):
            glyph = render_digit_tight(ch, font, (250, 250, 252, 255), target_h=target_h, x_scale=0.90, italic_shear=0.10)
            cy = int(round(ribbon_mid_y(cx)))
            out.paste(glyph, (cx - glyph.width // 2, cy - glyph.height // 2), glyph)
        yearly[yr] = out

    save_both("berlin", yearless, yearly)
    print("[OK] berlin: preserved 2019 + kept 'BERLIN 20' untouched")


# ---------------------------------------------------------------------------
# 4. StarLadder Budapest Major (2025) — gold shield bottom '2 0 2 5'
# ---------------------------------------------------------------------------
def process_budapest():
    im = load_orig("budapest")
    arr = np.array(im)
    # In major_budapest.png, '2 0 2 5' sits on the gold facet at y=406..444, x=212..302
    r, g, b, a = arr[:, :, 0].astype(int), arr[:, :, 1].astype(int), arr[:, :, 2].astype(int), arr[:, :, 3]
    dark_txt = np.zeros((512, 512), dtype=bool)
    dark_txt[406:444, 212:302] = (a[406:444, 212:302] > 180) & (r[406:444, 212:302] < 130)
    dil = dark_txt.copy()
    for dy in (-1, 0, 1):
        for dx in (-1, 0, 1):
            dil |= np.roll(np.roll(dark_txt, dy, axis=0), dx, axis=1)

    clean_arr = arr.copy()
    for x in range(210, 304):
        dirty = np.where(dil[404:446, x])[0] + 404
        if len(dirty) == 0:
            continue
        clean = [y for y in range(400, 452) if not dil[y, x] and a[y, x] > 180 and r[y, x] > 140]
        if not clean:
            continue
        for y in dirty:
            above = [cy for cy in clean if cy < y]
            below = [cy for cy in clean if cy > y]
            if above and below:
                ya, yb = above[-1], below[0]
                t = (y - ya) / float(yb - ya)
                clean_arr[y, x] = np.clip((1 - t) * arr[ya, x] + t * arr[yb, x], 0, 255).astype(np.uint8)
            elif above:
                clean_arr[y, x] = arr[above[-1], x]
            elif below:
                clean_arr[y, x] = arr[below[0], x]

    yearless = Image.fromarray(clean_arr, "RGBA")
    ys_t, xs_t = np.where(dark_txt)
    if len(ys_t):
        y_mid = int(round((ys_t.min() + ys_t.max()) / 2.0))
        th = max(12, min(18, int(ys_t.max() - ys_t.min() + 1)))
        x0, x1 = int(xs_t.min()), int(xs_t.max())
    else:
        y_mid, th, x0, x1 = 431, 14, 224, 288

    font = pick_font(["bahnschrift.ttf", "segoeuib.ttf", "arialbd.ttf"], 72)
    slot = (x1 - x0) / 4.0
    yearly = {}
    for yr in YEARS:
        if yr == 2025:
            yearly[yr] = im.copy()
            continue
        out = yearless.copy()
        for i, ch in enumerate(str(yr)):
            g_im = render_digit_tight(ch, font, (22, 26, 36, 255), target_h=th, x_scale=0.90)
            cx = int(round(x0 + (i + 0.5) * slot))
            out.paste(g_im, (cx - g_im.width // 2, y_mid - g_im.height // 2), g_im)
        yearly[yr] = out

    save_both("budapest", yearless, yearly)
    print("[OK] budapest")


# ---------------------------------------------------------------------------
# 5. PGL Antwerp ('22) & PGL Singapore ('26) — 2-digit 'YY inside box
# ---------------------------------------------------------------------------
def process_short_yy_box(cid: str, orig_yy: str, box_y0: int, box_y1: int, yr_x0: int, yr_x1: int,
                         fg_rgb, full_text_x0: int):
    im = load_orig(cid)
    arr = np.array(im)

    # Erase 'YY region transparently (box interior is transparent dark UI!)
    base_arr = arr.copy()
    base_arr[box_y0:box_y1, yr_x0:yr_x1, :] = 0
    base_clean = Image.fromarray(base_arr, "RGBA")

    # Yearless: center the left text inside [full_text_x0..yr_x1]
    left_crop = im.crop((full_text_x0, box_y0, yr_x0 - 1, box_y1))
    lbb = left_crop.getbbox()
    if lbb:
        left_crop = left_crop.crop(lbb)
        paste_y = box_y0 + lbb[1]
    else:
        paste_y = box_y0
    yl_arr = base_arr.copy()
    yl_arr[box_y0:box_y1, full_text_x0:yr_x1, :] = 0
    yearless = Image.fromarray(yl_arr, "RGBA")
    box_cx = (full_text_x0 + yr_x1) // 2
    yearless.paste(left_crop, (box_cx - left_crop.width // 2, paste_y), left_crop)

    font = pick_font(["bahnschrift.ttf", "arialbd.ttf", "segoeuib.ttf"], 72)
    th = max(12, int((box_y1 - box_y0) * 0.68))
    y_mid = (box_y0 + box_y1) // 2
    yearly = {}
    for yr in YEARS:
        yy = f"'{str(yr)[2:]}"
        if yy == orig_yy:
            yearly[yr] = im.copy()
            continue
        out = base_clean.copy()
        glyphs = [render_digit_tight(c, font, fg_rgb + (255,), target_h=th if c != "'" else int(th * 0.45), x_scale=0.80) for c in yy]
        total_w = sum(g.width for g in glyphs) + 4
        cur_x = (yr_x0 + yr_x1) // 2 - total_w // 2
        for c, g in zip(yy, glyphs):
            gy = (y_mid - th // 2) if c == "'" else (y_mid - g.height // 2)
            out.paste(g, (cur_x, gy), g)
            cur_x += g.width + 2
        yearly[yr] = out

    save_both(cid, yearless, yearly)
    print(f"[OK] {cid}")


# ---------------------------------------------------------------------------
# 6. DreamHack Cluj-Napoca (2015) — preserve 2015, keep orange '20' untouched!
# ---------------------------------------------------------------------------
def process_cluj():
    im = load_orig("cluj-napoca")
    im.save(ASSETS / "major_cluj-napoca_2015.png", "PNG")  # preserve pre-2020 original!
    arr = np.array(im)
    # In DreamHack Open 2015, '2015' is orange on transparent bg at x=321..482, y=240..292
    r, g, b, a = arr[:, :, 0].astype(int), arr[:, :, 1].astype(int), arr[:, :, 2].astype(int), arr[:, :, 3]
    or_mask = np.zeros((512, 512), dtype=bool)
    or_mask[238:294, 320:486] = (a[238:294, 320:486] > 40) & (r[238:294, 320:486] > 140) & (b[238:294, 320:486] < 100)
    ys, xs = np.where(or_mask)
    if len(ys):
        y0, y1 = int(ys.min()), int(ys.max())
        x0, x1 = int(xs.min()), int(xs.max())
    else:
        y0, y1, x0, x1 = 240, 292, 321, 482

    vis = arr[or_mask]
    orange = tuple(int(np.median(vis[:, c])) for c in range(3)) + (255,) if len(vis) else (238, 108, 28, 255)

    yl_arr = arr.copy()
    yl_arr[y0 - 2:y1 + 3, x0 - 2:x1 + 4, :] = 0
    yearless = Image.fromarray(yl_arr, "RGBA")

    mid_x = x0 + (x1 - x0) // 2
    base_20_arr = arr.copy()
    base_20_arr[y0 - 2:y1 + 3, mid_x - 1:x1 + 4, :] = 0
    base_20 = Image.fromarray(base_20_arr, "RGBA")

    font = pick_font(["segoeuib.ttf", "arialbd.ttf", "bahnschrift.ttf"], 96)
    th = y1 - y0 + 1
    slot = (x1 - x0) / 4.0
    d2_cx = int(round(x0 + 2.5 * slot))
    d3_cx = int(round(x0 + 3.5 * slot))

    yearly = {}
    for yr in YEARS:
        out = base_20.copy()
        s = str(yr)
        for ch, cx in ((s[2], d2_cx), (s[3], d3_cx)):
            g_im = render_digit_tight(ch, font, orange, target_h=th, x_scale=1.10)
            out.paste(g_im, (cx - g_im.width // 2, y0), g_im)
        yearly[yr] = out

    save_both("cluj-napoca", yearless, yearly)
    print("[OK] cluj-napoca: preserved 2015 + kept orange '20'")


# ---------------------------------------------------------------------------
# 7. FACEIT London (2018) — preserve 2018, replace tiny 'LONDON 2018' text
# ---------------------------------------------------------------------------
def process_london():
    im = load_orig("london")
    im.save(ASSETS / "major_london_2018.png", "PNG")  # preserve pre-2020 original!
    arr = np.array(im)
    # 'LONDON 2018' sits at y=360..373, x=190..324
    bg_slice = arr[358:374, 180:190]
    bg = tuple(int(np.median(bg_slice[:, :, c])) for c in range(3))
    base_arr = arr.copy()
    base_arr[358:374, 188:326, :3] = bg
    base_arr[358:374, 188:326, 3] = 255
    base_clean = Image.fromarray(base_arr, "RGBA")

    f_sm = pick_font(["bahnschrift.ttf", "segoeuib.ttf"], 14)
    yearless = base_clean.copy()
    ImageDraw.Draw(yearless).text((256, 366), "LONDON", fill=(235, 235, 240, 255), font=f_sm, anchor="mm")

    yearly = {}
    for yr in YEARS:
        out = base_clean.copy()
        ImageDraw.Draw(out).text((256, 366), f"LONDON {yr}", fill=(235, 235, 240, 255), font=f_sm, anchor="mm")
        yearly[yr] = out

    save_both("london", yearless, yearly)
    print("[OK] london: preserved 2018")


# ---------------------------------------------------------------------------
# 8. PGL Stockholm (2021) — drop bottom '2021', render matching silver year
# ---------------------------------------------------------------------------
def process_stockholm():
    im = load_orig("stockholm")
    arr = np.array(im)
    # Bottom '2021' is at y=406..478, x=190..322
    yl_arr = arr.copy()
    yl_arr[405:488, :, :] = 0
    yearless = Image.fromarray(yl_arr, "RGBA")

    font = pick_font(["bahnschrift.ttf", "arialnb.ttf", "impact.ttf"], 96)
    yearly = {}
    for yr in YEARS:
        if yr == 2021:
            yearly[yr] = im.copy()
            continue
        out = yearless.copy()
        s = str(yr)
        glyphs = [render_digit_tight(c, font, (205, 218, 232, 255), target_h=56, x_scale=0.68) for c in s]
        tw = sum(g.width for g in glyphs) + 18
        cx = 256 - tw // 2
        for g in glyphs:
            out.paste(g, (cx, 414), g)
            cx += g.width + 6
        yearly[yr] = out

    save_both("stockholm", yearless, yearly)
    print("[OK] stockholm")


# ---------------------------------------------------------------------------
# 9. Buenos Aires (clean up 'ASTANA 26' from badge & stamp BUENOS AIRES + year)
# ---------------------------------------------------------------------------
def process_buenos_aires():
    im = load_orig("buenos-aires")
    arr = np.array(im)
    # Erase ONLY "ASTANA '26" under "PGL" (y=184..232, x=284..468), keeping PGL intact!
    clean_arr = arr.copy()
    clean_arr[184:232, 284:468, :] = 0
    yearless = Image.fromarray(clean_arr, "RGBA")

    font = pick_font(["segoeuib.ttf", "bahnschrift.ttf"], 34)
    yearly = {}
    for yr in YEARS:
        out = yearless.copy()
        oa = np.array(out)
        oa[422:472, :, :] = 0
        out = Image.fromarray(oa, "RGBA")
        ImageDraw.Draw(out).text((256, 444), f"CS MAJOR {yr}", fill=(245, 196, 81, 255), font=font, anchor="mm")
        yearly[yr] = out

    save_both("buenos-aires", yearless, yearly)
    print("[OK] buenos-aires")


# ---------------------------------------------------------------------------
# 10. All 10 originally-yearless logos -> keep original as yearless fallback,
#     and stamp clean color-matched year for 2020..2036!
# ---------------------------------------------------------------------------
YEARLESS_NATIVE_STYLES = {
    "atlanta":    ((235, 238, 245), "bottom"),
    "austin":     ((245, 245, 250), "bottom"),
    "boston":     ((235, 238, 245), "bottom"),
    "columbus":   ((245, 196, 81),  "replace_bottom"),
    "copenhagen": ((236, 134, 34),  "bottom"),
    "jonkoping":  ((140, 210, 255), "bottom"),
    "krakow":     ((245, 196, 81),  "replace_bottom"),
    "las-vegas":  ((245, 196, 81),  "replace_bottom"),
    "paris":      ((242, 242, 34),  "bottom"),
    "rio":        ((255, 255, 0),   "bottom"),
}


def process_native_yearless(cid: str, accent_rgb, mode: str):
    im = load_orig(cid)
    yearless = im.copy()
    font_sub = pick_font(["segoeuib.ttf", "bahnschrift.ttf"], 34)
    font_yr = pick_font(["bahnschrift.ttf", "segoeuib.ttf"], 40)

    yearly = {}
    if mode == "replace_bottom":
        # Columbus has "CS MAJOR" at y=405..428; Krakow/Las Vegas at y=422..470
        ey0, ey1, ty = (396, 444, 417) if cid == "columbus" else (422, 472, 444)
        base_arr = np.array(im)
        base_arr[ey0:ey1, :, :] = 0
        base_clean = Image.fromarray(base_arr, "RGBA")
        for yr in YEARS:
            out = base_clean.copy()
            d = ImageDraw.Draw(out)
            d.text((256, ty), f"CS MAJOR {yr}", fill=accent_rgb + (255,), font=font_sub, anchor="mm")
            yearly[yr] = out
    else:
        # Lift original artwork slightly (into top 430px) and place sleek centered year underneath
        bb = im.getbbox()
        cropped = im.crop(bb) if bb else im
        sc = min(440.0 / cropped.width, 395.0 / cropped.height)
        nw, nh = max(1, int(cropped.width * sc)), max(1, int(cropped.height * sc))
        resized = cropped.resize((nw, nh), Image.Resampling.LANCZOS)
        base_lifted = Image.new("RGBA", (512, 512), (0, 0, 0, 0))
        base_lifted.paste(resized, ((512 - nw) // 2, 18 + (395 - nh) // 2), resized)
        for yr in YEARS:
            out = base_lifted.copy()
            d = ImageDraw.Draw(out)
            d.text((256, 456), str(yr), fill=accent_rgb + (255,), font=font_yr, anchor="mm")
            yearly[yr] = out

    save_both(cid, yearless, yearly)
    print(f"[OK] {cid} ({mode})")


def build_sheets():
    for tag, suffix in (("yearless_all_21.png", ""), ("yearly_2026_all_21.png", "_2026")):
        cols, rows = 7, 3
        cw, ch = 220, 240
        sheet = Image.new("RGB", (cols * cw, rows * ch), (23, 34, 58))
        draw = ImageDraw.Draw(sheet)
        font = ImageFont.truetype(str(FONTS_DIR / "segoeui.ttf"), 15)
        for idx, cid in enumerate(ALL_CITIES):
            r, c = divmod(idx, cols)
            x0, y0 = c * cw, r * ch
            draw.rectangle([x0 + 6, y0 + 6, x0 + cw - 6, y0 + ch - 6], outline=(55, 72, 106), width=1)
            f = ASSETS / f"major_{cid}{suffix}.png"
            im = Image.open(f).convert("RGBA")
            im.thumbnail((180, 180), Image.Resampling.LANCZOS)
            sheet.paste(im, (x0 + (cw - im.width) // 2, y0 + 16 + (180 - im.height) // 2), im)
            draw.text((x0 + cw // 2, y0 + ch - 22), f"major_{cid}{suffix}", fill=(220, 230, 245), font=font, anchor="mm")
        sheet.save(PREVIEW_DIR / tag)
        print("Saved sheet:", PREVIEW_DIR / tag)


def main():
    ensure_backups()
    process_iem_bottom_year("cologne", "2026")
    process_iem_bottom_year("katowice", "2022")
    process_shanghai()
    process_berlin()
    process_budapest()
    # Antwerp '22 box: bottom-right dark box (y=295..324, ANTWERP x=268..424, '22 x=428..474)
    process_short_yy_box("antwerp", "'22", 295, 324, 428, 474, (240, 242, 246), 268)
    # Singapore '26 box: top bar (y=118..146, SINGAPORE x=122..326, '26 x=334..394)
    process_short_yy_box("singapore", "'26", 118, 146, 334, 394, (242, 232, 206), 122)
    process_cluj()
    process_london()
    process_stockholm()
    process_buenos_aires()
    for cid, (col, mode) in YEARLESS_NATIVE_STYLES.items():
        process_native_yearless(cid, col, mode)

    build_sheets()
    total = len(list(ASSETS.glob("major_*.png")))
    print(f"DONE! Total major_*.png in assets/tournaments_png: {total}")


if __name__ == "__main__":
    main()
