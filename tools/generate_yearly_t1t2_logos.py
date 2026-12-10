"""Generate yearless fallback + 2020..2036 yearly logos for all T1 & T2 tournaments
whose original artwork has a baked-in year.

Outputs 512x512 RGBA transparent PNGs to assets/tournaments_png/:
  <LogoKey>.png              (yearless fallback for years outside 2020..2036)
  <LogoKey>_2020.png .. 2036 (exact year-matched tournament logos)
"""

from pathlib import Path
import shutil
import numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(r"c:\AI A\EM2026-ModSuite")
ASSETS = ROOT / "assets" / "tournaments_png"
BAK = Path(r"C:\Users\CUFA01\.gemini\antigravity\brain\281d7c26-e4c0-442a-b146-fb727a7c8e65\scratch\t1t2_originals_backup")
PREVIEW = Path(r"C:\Users\CUFA01\.gemini\antigravity\brain\281d7c26-e4c0-442a-b146-fb727a7c8e65\scratch\t1t2_yearly_preview")
FONTS = Path(r"C:\Windows\Fonts")

YEARS = list(range(2020, 2037))


def pick_font(names, size):
    for n in names:
        p = FONTS / n
        if p.exists():
            return ImageFont.truetype(str(p), size)
    return ImageFont.truetype(str(FONTS / "segoeuib.ttf"), size)


FONT_COND = ["bahnschrift.ttf", "impact.ttf", "arialbd.ttf"]
FONT_IMPACT = ["impact.ttf", "bahnschrift.ttf", "arialbd.ttf"]
FONT_BOLD = ["arialbd.ttf", "segoeuib.ttf", "bahnschrift.ttf"]
FONT_WIDE = ["ariblk.ttf", "arialbd.ttf", "segoeuib.ttf"]


def load_bak(name: str) -> Image.Image:
    return Image.open(BAK / f"{name}.png").convert("RGBA")


def sample_median_rgba(im: Image.Image, box, min_alpha=180):
    arr = np.array(im.crop(box))
    mask = arr[:, :, 3] >= min_alpha
    if not mask.any():
        return (255, 255, 255, 255)
    vals = np.median(arr[mask], axis=0).astype(int)
    return tuple(int(v) for v in vals)


def clear_rect(im: Image.Image, box, fill=(0, 0, 0, 0)):
    d = ImageDraw.Draw(im)
    d.rectangle(box, fill=fill)


def render_text_tight(text, font_list, color_rgba, target_h, x_scale=1.0, tracking=0, stroke_w=0, stroke_fill=None):
    font = pick_font(font_list, 140)
    tmp = Image.new("RGBA", (1400, 300), (0, 0, 0, 0))
    d = ImageDraw.Draw(tmp)
    if tracking == 0:
        d.text((700, 150), text, fill=color_rgba, font=font, anchor="mm",
               stroke_width=stroke_w, stroke_fill=stroke_fill)
    else:
        cx = 100
        for ch in text:
            bb = d.textbbox((0, 0), ch, font=font)
            cw = bb[2] - bb[0]
            d.text((cx, 150), ch, fill=color_rgba, font=font, anchor="lm",
                   stroke_width=stroke_w, stroke_fill=stroke_fill)
            cx += cw + tracking
    bb = tmp.getbbox()
    if not bb:
        return Image.new("RGBA", (1, max(1, int(target_h))), (0, 0, 0, 0))
    crop = tmp.crop(bb)
    w, h = crop.size
    nh = max(1, int(round(target_h)))
    nw = max(1, int(round(w * (nh / float(h)) * x_scale)))
    return crop.resize((nw, nh), Image.Resampling.LANCZOS)


def paste_centered(im: Image.Image, fg: Image.Image, cx: int, cy: int):
    x = int(round(cx - fg.width / 2.0))
    y = int(round(cy - fg.height / 2.0))
    im.alpha_composite(fg, (x, y))


def fit_and_paste(im: Image.Image, fg: Image.Image, box):
    x0, y0, x1, y1 = box
    bw, bh = max(1, x1 - x0), max(1, y1 - y0)
    if fg.width > bw or fg.height > bh:
        scale = min(bw / float(fg.width), bh / float(fg.height))
        fg = fg.resize((max(1, int(round(fg.width * scale))), max(1, int(round(fg.height * scale)))),
                       Image.Resampling.LANCZOS)
    paste_centered(im, fg, (x0 + x1) // 2, (y0 + y1) // 2)


def save_set(key: str, yearless: Image.Image, yearly: dict, registry: list):
    yearless.save(ASSETS / f"{key}.png", "PNG")
    for yr, img in yearly.items():
        img.save(ASSETS / f"{key}_{yr}.png", "PNG")
    registry.append((key, yearless, yearly))


# =========================================================================
# PER-TOURNAMENT GENERATORS
# =========================================================================

def gen_iem_cologne(reg):
    """Clean T1 IEM Cologne (removes MAJOR) -> IEM Cologne & Intel Extreme Masters Cologne."""
    orig = load_bak("IEM Cologne Major")
    yellow = sample_median_rgba(orig, (390, 336, 480, 376))
    # Clear bottom line (y=328..388)
    base = orig.copy()
    clear_rect(base, (0, 328, 512, 392))

    # Yearless: "COLOGNE"
    yl = base.copy()
    fg_yl = render_text_tight("COLOGNE", FONT_COND, yellow, target_h=34, x_scale=0.88, tracking=14)
    paste_centered(yl, fg_yl, 256, 354)

    yearly = {}
    for yr in YEARS:
        im = base.copy()
        fg = render_text_tight(f"COLOGNE {yr}", FONT_COND, yellow, target_h=34, x_scale=0.88, tracking=12)
        fit_and_paste(im, fg, (40, 334, 472, 376))
        yearly[yr] = im

    save_set("IEM Cologne", yl, yearly, reg)
    save_set("Intel Extreme Masters Cologne", yl, yearly, reg)


def gen_iem_dallas(reg):
    orig = load_bak("IEM Dallas")
    yellow = sample_median_rgba(orig, (295, 338, 392, 374))
    base = orig.copy()
    clear_rect(base, (0, 328, 512, 392))

    yl = base.copy()
    fg_yl = render_text_tight("DALLAS", FONT_COND, yellow, target_h=34, x_scale=0.88, tracking=14)
    paste_centered(yl, fg_yl, 256, 354)

    yearly = {}
    for yr in YEARS:
        im = base.copy()
        fg = render_text_tight(f"DALLAS {yr}", FONT_COND, yellow, target_h=34, x_scale=0.88, tracking=12)
        fit_and_paste(im, fg, (60, 334, 452, 376))
        yearly[yr] = im
    save_set("IEM Dallas", yl, yearly, reg)


def gen_blast_vertical(name, box, reg):
    """BLAST Open/Rivals: tiny vertical 4-digit year punched out of solid top-left bar of A."""
    orig = load_bak(name)
    x0, y0, x1, y1 = box
    # Sample solid bar color just below/right of the cutout
    col = sample_median_rgba(orig, (x0, y1 + 4, x1, y1 + 24), min_alpha=220)
    # Yearless: fill cutout with solid bar color
    yl = orig.copy()
    clear_rect(yl, box, fill=col)

    yearly = {}
    for yr in YEARS:
        im = yl.copy()
        # Render text as alpha mask rotated 90 deg CCW and punch it out to transparent!
        fg = render_text_tight(str(yr), FONT_BOLD, (255, 255, 255, 255), target_h=max(7, int((x1 - x0) * 0.72)), x_scale=0.95, tracking=10)
        rot = fg.rotate(90, expand=True)
        bw, bh = x1 - x0, y1 - y0
        if rot.width > bw or rot.height > bh:
            sc = min(bw / float(rot.width), bh / float(rot.height))
            rot = rot.resize((max(1, int(rot.width * sc)), max(1, int(rot.height * sc))), Image.Resampling.LANCZOS)
        px = x0 + (bw - rot.width) // 2
        py = y0 + (bh - rot.height) // 2
        arr = np.array(im)
        rarr = np.array(rot)[:, :, 3].astype(np.float32) / 255.0
        sub = arr[py:py + rot.height, px:px + rot.width]
        sub[:, :, 3] = np.clip(sub[:, :, 3].astype(np.float32) * (1.0 - rarr), 0, 255).astype(np.uint8)
        arr[py:py + rot.height, px:px + rot.width] = sub
        yearly[yr] = Image.fromarray(arr)
    save_set(name, yl, yearly, reg)


def gen_pgl_cluj(reg):
    orig = load_bak("PGL Cluj-Napoca")
    gold = sample_median_rgba(orig, (382, 218, 480, 248))
    yl = orig.copy()
    clear_rect(yl, (378, 208, 492, 252))

    yearly = {}
    for yr in YEARS:
        im = yl.copy()
        fg = render_text_tight(str(yr), FONT_WIDE, gold, target_h=30, x_scale=1.02, tracking=2)
        fit_and_paste(im, fg, (380, 214, 486, 250))
        yearly[yr] = im
    save_set("PGL Cluj-Napoca", yl, yearly, reg)


def _build_pgl_stacked_digits(orig: Image.Image, box_rect, top_d1_box, top_d2_box, bot_d1_box, bot_d2_box,
                              bg_rgba, fg_rgba, fold_polygon, corner_overlay: Image.Image, yr: int) -> Image.Image:
    """Pixel-exact PGL Bucharest / Belgrade stacked 20/XX badge builder:
    - Preserves outer border, top '20', and bottom-right folded page corner 100% intact.
    - For 2025 returns untouched original.
    - Reuses native '2' and '0' glyphs directly from top row for identical stroke & color.
    - Renders other digits with Bahnschrift condensed bold matched to exact glyph height/width/color.
    - Composites the original folded page corner cleanly on top.
    """
    if yr == 2025:
        return orig.copy()

    im = orig.copy()
    # Fill ONLY the bottom digit interior (inside box_rect) with exact badge background
    clear_rect(im, box_rect, fill=bg_rgba)

    # Extract exact native '2' and '0' glyphs from top row
    native_2 = orig.crop(top_d1_box)
    native_0 = orig.crop(top_d2_box)

    yy = str(yr)[2:]
    d1, d2 = yy[0], yy[1]

    def draw_digit(ch: str, target_box):
        tx0, ty0, tx1, ty1 = target_box
        tw, th = tx1 - tx0, ty1 - ty0
        if ch == "2":
            g = native_2.resize((tw, th), Image.Resampling.LANCZOS)
            im.paste(g, (tx0, ty0))
        elif ch == "0":
            g = native_0.resize((tw, th), Image.Resampling.LANCZOS)
            im.paste(g, (tx0, ty0))
        else:
            # Render condensed digit matching PGL tall geometric style (Bahnschrift Condensed Bold)
            # Use tight render and stretch to exact native glyph bounding box
            fg = render_text_tight(ch, ["bahnschrift.ttf", "arialbd.ttf", "impact.ttf"], fg_rgba, target_h=th * 2, x_scale=1.0,
                                   stroke_w=3, stroke_fill=fg_rgba)
            # Resize directly to exact native digit (tw, th) so height, width, alignment match 20 identically
            fg = fg.resize((tw, th), Image.Resampling.LANCZOS)
            im.alpha_composite(fg, (tx0, ty0))

    draw_digit(d1, bot_d1_box)
    draw_digit(d2, bot_d2_box)

    # Mask out anything below the diagonal fold line with bg/transparent, then paste original folded corner on top!
    if fold_polygon is not None and corner_overlay is not None:
        mask = Image.new("L", im.size, 0)
        ImageDraw.Draw(mask).polygon(fold_polygon, fill=255)
        im.paste(corner_overlay, (0, 0), mask)

    return im


def gen_pgl_bucharest(reg):
    orig = load_bak("PGL Bucharest")
    # Exact 512-space coordinates measured from 4x zoom (offset x=420, y=270):
    # Dark charcoal interior: RGB(35, 31, 32, 255)
    # Bright ice-white digits: RGB(216, 236, 236, 255)
    bg_dark = sample_median_rgba(orig, (430, 310, 435, 345), min_alpha=240)
    arr = np.array(orig.crop((435, 294, 480, 355)))
    bright = arr[(arr[:, :, 3] > 220) & (arr[:, :, :3].mean(axis=2) > 160)]
    fg_ice = tuple(int(v) for v in np.median(bright, axis=0)) if len(bright) else (216, 236, 236, 255)

    # Yearless: remove right 20/25 badge cleanly and center orange BUCHAREST block
    yl = orig.copy()
    clear_rect(yl, (428, 272, 494, 430))
    buch_crop = yl.crop((24, 274, 428, 426))
    clear_rect(yl, (20, 272, 435, 430))
    yl.alpha_composite(buch_crop, ((512 - buch_crop.width) // 2, 274))

    # Native top '2' (436..457, 296..356), top '0' (459..479, 296..356)
    # Bottom row '2' (436..457, 358..418), bottom '5' (459..479, 358..418)
    # Folded white corner polygon (lower-right triangle + diagonal cut, preserves border & white triangle 100%)
    fold_poly = [(442, 426), (489, 381), (492, 428)]
    yearly = {}
    for yr in YEARS:
        yearly[yr] = _build_pgl_stacked_digits(
            orig=orig,
            box_rect=(433, 357, 484, 422),
            top_d1_box=(436, 296, 457, 356),
            top_d2_box=(459, 296, 479, 356),
            bot_d1_box=(436, 358, 457, 418),
            bot_d2_box=(459, 358, 479, 418),
            bg_rgba=bg_dark,
            fg_rgba=fg_ice,
            fold_polygon=fold_poly,
            corner_overlay=orig,
            yr=yr,
        )
    save_set("PGL Bucharest", yl, yearly, reg)


def gen_pgl_astana(reg):
    orig = load_bak("PGL Astana")
    # Exact 512-space rounded gradient badge measured from 4x zoom: x=436..488, y=279..330
    bx0, by0, bx1, by1 = 436, 279, 488, 330

    # Yearless: remove the '26 gradient badge cleanly (keep ASTANA intact)
    yl = orig.copy()
    clear_rect(yl, (434, 276, 492, 334))

    # Build a spotless gradient rounded-rect base preserving the original rounded-corner silhouette!
    # Bilinearly interpolate from the 4 solid corner colors of the original badge.
    orig_arr = np.array(orig)
    c_tl = orig_arr[by0 + 2, bx0 + 3, :3].astype(np.float32)   # yellow-lime top-left
    c_tr = orig_arr[by0 + 2, bx1 - 3, :3].astype(np.float32)   # mint-cyan top-right
    c_bl = orig_arr[by1 - 2, bx0 + 3, :3].astype(np.float32)   # bright yellow bottom-left
    c_br = orig_arr[by1 - 2, bx1 - 3, :3].astype(np.float32)   # soft mint-yellow bottom-right

    # Create clean rounded-rectangle alpha mask matching original corner radius (~5px)
    badge_w, badge_h = bx1 - bx0, by1 - by0
    mask_im = Image.new("L", (badge_w * 4, badge_h * 4), 0)
    ImageDraw.Draw(mask_im).rounded_rectangle([0, 0, badge_w * 4 - 1, badge_h * 4 - 1], radius=20, fill=255)
    mask_arr = np.array(mask_im.resize((badge_w, badge_h), Image.Resampling.LANCZOS), dtype=np.uint8)

    yy_grid, xx_grid = np.mgrid[0:badge_h, 0:badge_w]
    tx = (xx_grid / max(1.0, float(badge_w - 1)))[:, :, None]
    ty = (yy_grid / max(1.0, float(badge_h - 1)))[:, :, None]
    top_rgb = c_tl * (1.0 - tx) + c_tr * tx
    bot_rgb = c_bl * (1.0 - tx) + c_br * tx
    grad_rgb = np.clip(top_rgb * (1.0 - ty) + bot_rgb * ty, 0, 255).astype(np.uint8)

    badge_base = yl.copy()
    base_arr = np.array(badge_base)
    base_arr[by0:by1, bx0:bx1, :3] = grad_rgb
    base_arr[by0:by1, bx0:bx1, 3] = mask_arr
    badge_base = Image.fromarray(base_arr)

    yearly = {}
    for yr in YEARS:
        if yr == 2026:
            yearly[yr] = orig.copy()
            continue
        im = badge_base.copy()
        yy = f"'{str(yr)[2:]}"
        # Render condensed italic-sheared digits matching original '26 slant & weight
        fg = render_text_tight(yy, FONT_IMPACT, (255, 255, 255, 255), target_h=88, x_scale=0.66, tracking=4)
        # Apply subtle italic slant (top shifted right by ~0.16 * h)
        fw, fh = fg.size
        shear = 0.16
        extra = int(fh * shear) + 6
        fg = fg.transform(
            (fw + extra, fh),
            Image.Transform.AFFINE,
            (1, shear, -extra * 0.5, 0, 1, 0),
            resample=Image.Resampling.BICUBIC,
        )
        bb = fg.getbbox()
        if bb:
            fg = fg.crop(bb)
        # Fit cleanly inside badge interior (440..484, 283..326)
        ix0, iy0, ix1, iy1 = bx0 + 4, by0 + 4, bx1 - 4, by1 - 4
        iw, ih = ix1 - ix0, iy1 - iy0
        sc = min(iw / float(fg.width), ih / float(fg.height))
        fg = fg.resize((max(1, int(round(fg.width * sc))), max(1, int(round(fg.height * sc)))), Image.Resampling.LANCZOS)
        px = ix0 + (iw - fg.width) // 2
        py = iy0 + (ih - fg.height) // 2
        arr = np.array(im)
        rarr = np.array(fg)[:, :, 3].astype(np.float32) / 255.0
        sub = arr[py:py + fg.height, px:px + fg.width]
        sub[:, :, 3] = np.clip(sub[:, :, 3].astype(np.float32) * (1.0 - rarr), 0, 255).astype(np.uint8)
        arr[py:py + fg.height, px:px + fg.width] = sub
        yearly[yr] = Image.fromarray(arr)
    save_set("PGL Astana", yl, yearly, reg)


def gen_pgl_belgrade(reg):
    orig = load_bak("PGL Belgrade")
    # Gold/beige tag at x=443..488, y=284..398 with crimson red stacked 20/25 + red folded corner
    bg_beige = sample_median_rgba(orig, (445, 310, 449, 340), min_alpha=240)
    arr = np.array(orig.crop((448, 288, 483, 336)))
    reds = arr[(arr[:, :, 3] > 220) & (arr[:, :, 0] > 180) & (arr[:, :, 1] < 80)]
    fg_red = tuple(int(v) for v in np.median(reds, axis=0)) if len(reds) else (216, 30, 43, 255)

    yl = orig.copy()
    clear_rect(yl, (441, 280, 492, 404))

    # Native top '2' (449..465, 288..335), top '0' (466..482, 288..335)
    # Bottom row '2' (449..465, 337..384), bottom '5' (466..482, 337..384)
    # Folded red corner polygon at lower-right (covers full red triangle cleanly)
    fold_poly = [(447, 391), (488, 349), (492, 396)]
    yearly = {}
    for yr in YEARS:
        yearly[yr] = _build_pgl_stacked_digits(
            orig=orig,
            box_rect=(447, 335, 485, 385),
            top_d1_box=(449, 288, 465, 335),
            top_d2_box=(466, 288, 482, 335),
            bot_d1_box=(449, 337, 465, 383),
            bot_d2_box=(466, 337, 482, 383),
            bg_rgba=bg_beige,
            fg_rgba=fg_red,
            fold_polygon=fold_poly,
            corner_overlay=orig,
            yr=yr,
        )
    save_set("PGL Belgrade", yl, yearly, reg)


def gen_cac(reg):
    orig = load_bak("CS Asia Championships")
    # White banner at bottom: 2025 is dark text on white at x=212..300, y=432..460
    yl = orig.copy()
    clear_rect(yl, (212, 431, 300, 459), fill=(255, 255, 255, 255))

    yearly = {}
    for yr in YEARS:
        im = yl.copy()
        fg = render_text_tight(str(yr), FONT_WIDE, (18, 22, 34, 255), target_h=24, x_scale=1.05, tracking=4)
        fit_and_paste(im, fg, (212, 431, 300, 459))
        yearly[yr] = im
    save_set("CS Asia Championships", yl, yearly, reg)


def gen_thunderpick(reg):
    orig = load_bak("Thunderpick World Championship")
    # 2026 at x=178..340, y=320..366 in white
    yl = orig.copy()
    clear_rect(yl, (178, 320, 340, 366))

    yearly = {}
    for yr in YEARS:
        im = yl.copy()
        fg = render_text_tight(str(yr), FONT_WIDE, (255, 255, 255, 255), target_h=34, x_scale=1.18, tracking=4)
        fit_and_paste(im, fg, (184, 323, 328, 363))
        yearly[yr] = im
    save_set("Thunderpick World Championship", yl, yearly, reg)


def gen_eleague(reg):
    orig = load_bak("ELEAGUE Premier")
    # 2017 at x=228..284, y=366..386 on dark shield interior
    bg = sample_median_rgba(orig, (210, 368, 226, 384), min_alpha=200)
    yl = orig.copy()
    clear_rect(yl, (226, 366, 286, 386), fill=bg)

    yearly = {}
    for yr in YEARS:
        im = yl.copy()
        fg = render_text_tight(str(yr), FONT_BOLD, (215, 220, 230, 255), target_h=14, x_scale=1.0, tracking=6)
        fit_and_paste(im, fg, (226, 367, 286, 385))
        yearly[yr] = im
    save_set("ELEAGUE Premier", yl, yearly, reg)


def gen_journey_spring(reg):
    orig = load_bak("Journey Spring")
    # Inside pill: x=136..376, y=278..306
    base = orig.copy()
    clear_rect(base, (136, 279, 376, 305))

    yl = base.copy()
    fg_yl = render_text_tight("SPRING", FONT_BOLD, (255, 255, 255, 255), target_h=18, x_scale=1.15, tracking=10)
    fit_and_paste(yl, fg_yl, (144, 280, 368, 304))

    yearly = {}
    for yr in YEARS:
        im = base.copy()
        fg = render_text_tight(f"SPRING {yr}", FONT_BOLD, (255, 255, 255, 255), target_h=18, x_scale=1.08, tracking=6)
        fit_and_paste(im, fg, (144, 280, 368, 304))
        yearly[yr] = im
    save_set("Journey Spring", yl, yearly, reg)


def gen_elisa_espoo(reg):
    orig = load_bak("Elisa Masters Espoo")
    # ESPOO 2024 at x=166..346, y=338..372
    base = orig.copy()
    clear_rect(base, (166, 336, 346, 374))

    yl = base.copy()
    fg_yl = render_text_tight("ESPOO", FONT_WIDE, (255, 255, 255, 255), target_h=22, x_scale=1.0, tracking=8)
    fit_and_paste(yl, fg_yl, (170, 342, 342, 368))

    yearly = {}
    for yr in YEARS:
        im = base.copy()
        fg = render_text_tight(f"ESPOO {yr}", FONT_WIDE, (255, 255, 255, 255), target_h=22, x_scale=0.95, tracking=4)
        fit_and_paste(im, fg, (168, 342, 344, 368))
        yearly[yr] = im
    save_set("Elisa Masters Espoo", yl, yearly, reg)


def gen_yalla_compass(reg):
    orig = load_bak("YaLLa Compass")
    # Pink hollow 2024 at y=378..454
    pink = sample_median_rgba(orig, (40, 385, 140, 445), min_alpha=180)
    yl = orig.copy()
    clear_rect(yl, (0, 377, 512, 460))

    yearly = {}
    for yr in YEARS:
        im = yl.copy()
        # Hollow pink outline style: draw stroke only (transparent fill!)
        fg = render_text_tight(str(yr), FONT_WIDE, (0, 0, 0, 0), target_h=68, x_scale=1.42, tracking=14,
                               stroke_w=8, stroke_fill=pink)
        fit_and_paste(im, fg, (26, 380, 486, 452))
        yearly[yr] = im
    save_set("YaLLa Compass", yl, yearly, reg)


def gen_skyesports(reg):
    orig = load_bak("Skyesports Championship")
    # 2024 inside purple ribbon x=192..320, y=325..362
    bg = sample_median_rgba(orig, (176, 336, 188, 352), min_alpha=200)
    yl = orig.copy()
    clear_rect(yl, (192, 325, 320, 362), fill=bg)

    yearly = {}
    for yr in YEARS:
        im = yl.copy()
        fg = render_text_tight(str(yr), FONT_WIDE, (255, 255, 255, 255), target_h=24, x_scale=1.05, tracking=6)
        fit_and_paste(im, fg, (196, 328, 316, 358))
        yearly[yr] = im
    save_set("Skyesports Championship", yl, yearly, reg)


def gen_iesf(reg):
    orig = load_bak("IESF World Esports Championship")
    # WEC24 -> "24" at x=322..490, y=174..254 in dark green
    green = sample_median_rgba(orig, (40, 185, 140, 240), min_alpha=200)
    yl = orig.copy()
    clear_rect(yl, (322, 174, 492, 254))
    # Center "WEC" in yearless
    wec_crop = yl.crop((24, 174, 321, 254))
    clear_rect(yl, (20, 174, 330, 254))
    yl.alpha_composite(wec_crop, ((512 - wec_crop.width) // 2, 174))

    base = orig.copy()
    clear_rect(base, (322, 174, 492, 254))
    yearly = {}
    for yr in YEARS:
        im = base.copy()
        yy = str(yr)[2:]
        fg = render_text_tight(yy, FONT_WIDE, green, target_h=68, x_scale=1.18, tracking=8)
        fit_and_paste(im, fg, (332, 178, 486, 250))
        yearly[yr] = im
    save_set("IESF World Esports Championship", yl, yearly, reg)


def gen_ibuypower(reg):
    orig = load_bak("iBUYPOWER Masters")
    # 2017 at x=222..290, y=138..178 in black on white
    yl = orig.copy()
    clear_rect(yl, (222, 138, 290, 178), fill=(255, 255, 255, 255))

    yearly = {}
    for yr in YEARS:
        im = yl.copy()
        fg = render_text_tight(str(yr), FONT_COND, (22, 24, 32, 255), target_h=22, x_scale=0.85, tracking=4)
        fit_and_paste(im, fg, (226, 145, 286, 175))
        yearly[yr] = im
    save_set("iBUYPOWER Masters", yl, yearly, reg)


def gen_toyota_bangkok(reg):
    orig = load_bak("Toyota Master Bangkok")
    # 2018 at x=222..290, y=384..408 in white on red (below BANGKOK!)
    red = sample_median_rgba(orig, (196, 384, 218, 404), min_alpha=220)
    yl = orig.copy()
    clear_rect(yl, (222, 384, 290, 408), fill=red)

    yearly = {}
    for yr in YEARS:
        im = yl.copy()
        fg = render_text_tight(str(yr), FONT_BOLD, (255, 255, 255, 255), target_h=17, x_scale=1.0, tracking=4)
        fit_and_paste(im, fg, (224, 385, 288, 407))
        yearly[yr] = im
    save_set("Toyota Master Bangkok", yl, yearly, reg)


def gen_wca(reg):
    orig = load_bak("WCA")
    # 2016 at x=68..314, y=292..398
    yl = orig.copy()
    clear_rect(yl, (68, 292, 314, 398))

    yearly = {}
    for yr in YEARS:
        im = yl.copy()
        fg = render_text_tight(str(yr), FONT_WIDE, (210, 215, 225, 255), target_h=72, x_scale=1.05, tracking=10,
                               stroke_w=3, stroke_fill=(80, 88, 105, 255))
        fit_and_paste(im, fg, (76, 304, 310, 388))
        yearly[yr] = im
    save_set("WCA", yl, yearly, reg)


def gen_weplay_academy(reg):
    orig = load_bak("WePlay Academy League")
    # 2021 at x=212..300, y=354..382 in dark navy on lime
    lime = sample_median_rgba(orig, (186, 356, 208, 380), min_alpha=220)
    yl = orig.copy()
    clear_rect(yl, (210, 354, 302, 382), fill=lime)

    yearly = {}
    for yr in YEARS:
        im = yl.copy()
        fg = render_text_tight(str(yr), FONT_WIDE, (20, 24, 36, 255), target_h=20, x_scale=1.0, tracking=12)
        fit_and_paste(im, fg, (210, 356, 302, 380))
        yearly[yr] = im
    save_set("WePlay Academy League", yl, yearly, reg)


def gen_malta_vibes(reg):
    orig = load_bak("Malta Vibes")
    # Curved 2 0 2 1 at x=168..344, y=420..462 in white on red
    red = sample_median_rgba(orig, (148, 412, 168, 434), min_alpha=220)
    yl = orig.copy()
    clear_rect(yl, (168, 420, 344, 462), fill=red)

    yearly = {}
    for yr in YEARS:
        im = yl.copy()
        fg = render_text_tight(str(yr), FONT_WIDE, (255, 255, 255, 255), target_h=21, x_scale=1.05, tracking=26)
        fit_and_paste(im, fg, (176, 426, 336, 456))
        yearly[yr] = im
    save_set("Malta Vibes", yl, yearly, reg)


def gen_mesa_pro(reg):
    orig = load_bak("MESA Pro Series")
    # 2024 at x=206..306, y=346..374 in pink on transparent interior
    pink = sample_median_rgba(orig, (216, 348, 296, 370), min_alpha=180)
    yl = orig.copy()
    clear_rect(yl, (206, 345, 306, 374), fill=(0, 0, 0, 0))

    yearly = {}
    for yr in YEARS:
        im = yl.copy()
        fg = render_text_tight(str(yr), FONT_WIDE, pink, target_h=20, x_scale=1.05, tracking=4)
        fit_and_paste(im, fg, (210, 347, 302, 372))
        yearly[yr] = im
    save_set("MESA Pro Series", yl, yearly, reg)


def build_preview_sheets(registry):
    PREVIEW.mkdir(parents=True, exist_ok=True)
    font = pick_font(FONT_BOLD, 14)
    # 4 columns per item: Yearless | 2024 | 2030 | 2036, 9 items per sheet
    per_sheet = 9
    cell = 180
    for si in range(0, len(registry), per_sheet):
        sub = registry[si:si + per_sheet]
        sheet = Image.new("RGBA", (4 * cell + 220, len(sub) * cell), (22, 24, 38, 255))
        draw = ImageDraw.Draw(sheet)
        for ri, (key, yl, yearly) in enumerate(sub):
            y0 = ri * cell
            draw.line([(0, y0), (sheet.width, y0)], fill=(65, 70, 110, 255))
            draw.text((10, y0 + cell // 2 - 10), key[:26], fill=(240, 240, 255, 255), font=font)
            samples = [("Yearless", yl), ("2024", yearly[2024]), ("2030", yearly[2030]), ("2036", yearly[2036])]
            for ci, (lbl, im) in enumerate(samples):
                x0 = 220 + ci * cell
                thumb = im.copy()
                thumb.thumbnail((cell - 16, cell - 26), Image.Resampling.LANCZOS)
                sheet.alpha_composite(thumb, (x0 + (cell - thumb.width) // 2, y0 + 4 + (cell - 26 - thumb.height) // 2))
                draw.text((x0 + 6, y0 + cell - 20), lbl, fill=(160, 210, 255, 255), font=font)
        out_p = PREVIEW / f"preview_{si // per_sheet + 1}.png"
        sheet.save(out_p)
        print(f"Saved preview {out_p}")


def main():
    reg = []
    gen_iem_cologne(reg)
    gen_iem_dallas(reg)
    gen_blast_vertical("BLAST Open Lisbon", (161, 92, 182, 152), reg)
    gen_blast_vertical("BLAST Open Rotterdam", (166, 72, 188, 132), reg)
    gen_blast_vertical("BLAST Open Fall", (166, 106, 184, 154), reg)
    gen_blast_vertical("BLAST Rivals", (184, 134, 198, 174), reg)
    gen_blast_vertical("BLAST Rivals Fall", (188, 139, 202, 177), reg)
    gen_pgl_cluj(reg)
    gen_pgl_bucharest(reg)
    gen_pgl_astana(reg)
    gen_pgl_belgrade(reg)
    gen_cac(reg)
    gen_thunderpick(reg)
    gen_eleague(reg)
    gen_journey_spring(reg)
    gen_elisa_espoo(reg)
    gen_yalla_compass(reg)
    gen_skyesports(reg)
    gen_iesf(reg)
    gen_ibuypower(reg)
    gen_toyota_bangkok(reg)
    gen_wca(reg)
    gen_weplay_academy(reg)
    gen_malta_vibes(reg)
    gen_mesa_pro(reg)

    total_files = len(reg) * (1 + len(YEARS))
    print(f"Generated {len(reg)} T1/T2 logo families x {1 + len(YEARS)} = {total_files} PNGs in {ASSETS}")
    build_preview_sheets(reg)


if __name__ == "__main__":
    main()
