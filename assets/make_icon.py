#!/usr/bin/env python3
"""Generate the original "Battery Charge Limit" application icon.

The artwork is drawn entirely procedurally with Pillow: a deep-navy squircle,
a mint-to-green battery with a navy lightning cut-out, and a young leaf
sprouting from the positive terminal (battery care / healthy charging).

Usage (from the repository root):
    python -m pip install pillow
    python assets/make_icon.py

Outputs (next to this script):
    app.ico        16, 20, 24, 32, 40, 48, 64, 128, 256 px, 32-bit RGBA
                   (uncompressed BMP/DIB frames; most compatible with Windows,
                   .NET System.Drawing and resource compilers)
    app-512.png    512 x 512 master, RGBA, transparent corners
    app-256.png    256 x 256 export, RGBA, transparent corners

Tested with Python 3.15 and Pillow 13.0.0.
"""

from __future__ import annotations

import math
import struct
import sys
from dataclasses import dataclass, replace
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageFilter

BASE = 512
ASSET_DIR = Path(__file__).resolve().parent
ICO_SIZES = (16, 20, 24, 32, 40, 48, 64, 128, 256)
PNG_FILES = {512: "app-512.png", 256: "app-256.png"}

# --------------------------------------------------------------------------- #
# Colour utilities
# --------------------------------------------------------------------------- #


def rgb(value: str) -> tuple[int, int, int]:
    value = value.lstrip("#")
    return tuple(int(value[i : i + 2], 16) for i in (0, 2, 4))  # type: ignore[return-value]


def clamp(value: float, lo: float = 0.0, hi: float = 1.0) -> float:
    return lo if value < lo else hi if value > hi else value


# --------------------------------------------------------------------------- #
# Procedural textures (rendered once in the 512-unit design space)
# --------------------------------------------------------------------------- #


def linear_gradient(stops, start, end) -> Image.Image:
    """RGB gradient across the 512 x 512 design square."""
    stops = [(pos, rgb(col)) for pos, col in stops]
    img = Image.new("RGB", (BASE, BASE))
    px = img.load()
    dx, dy = end[0] - start[0], end[1] - start[1]
    denom = dx * dx + dy * dy
    for y in range(BASE):
        for x in range(BASE):
            t = clamp(((x + 0.5 - start[0]) * dx + (y + 0.5 - start[1]) * dy) / denom)
            for i in range(len(stops) - 1):
                pa, ca = stops[i]
                pb, cb = stops[i + 1]
                if t <= pb or i == len(stops) - 2:
                    k = clamp((t - pa) / (pb - pa)) if pb > pa else 0.0
                    px[x, y] = tuple(round(ca[j] + (cb[j] - ca[j]) * k) for j in range(3))
                    break
    return img


def build_background() -> Image.Image:
    """Deep navy gradient with two soft ambient colour glows."""
    bg = linear_gradient(
        [(0.0, "#162D4C"), (0.42, "#12233C"), (1.0, "#0B1220")],
        start=(58, 22),
        end=(456, 500),
    )
    glows = (
        ((174, 132), 304, rgb("#2DD4BF"), 0.27),
        ((392, 432), 252, rgb("#22C55E"), 0.14),
    )
    px = bg.load()
    for y in range(BASE):
        for x in range(BASE):
            r, g, b = px[x, y]
            for (cx, cy), rad, col, peak in glows:
                d = math.hypot(x - cx, y - cy) / rad
                if d < 1.0:
                    a = peak * (1.0 - d) ** 2.1
                    r += (col[0] - r) * a
                    g += (col[1] - g) * a
                    b += (col[2] - b) * a
            px[x, y] = (round(r), round(g), round(b))
    return bg


BG_TEXTURE = build_background()
BODY_TEXTURE = linear_gradient(
    [(0.0, "#8FF5E4"), (0.26, "#55E4CF"), (0.54, "#2DD4BF"), (0.80, "#34D399"), (1.0, "#22C55E")],
    start=(126, 208),
    end=(338, 386),
)
NUB_TEXTURE = linear_gradient(
    [(0.0, "#5FEBD7"), (0.5, "#2DD4BF"), (1.0, "#22C55E")],
    start=(362, 262),
    end=(416, 336),
)
LEAF_TEXTURE = linear_gradient(
    [(0.0, "#C6FAEC"), (0.28, "#8CEFD7"), (0.58, "#52DFB4"), (0.82, "#2DD49A"), (1.0, "#1FC77E")],
    start=(456, 88),
    end=(382, 284),
)


def fit_texture(texture: Image.Image, n: int) -> Image.Image:
    if texture.size == (n, n):
        return texture.copy()
    resample = Image.Resampling.LANCZOS if n < texture.width else Image.Resampling.BICUBIC
    return texture.resize((n, n), resample)


def vertical_ramp(n: int, y0: float, y1: float, a0: float, a1: float, power: float = 1.0) -> Image.Image:
    """Alpha ramp (L mask, full canvas) along the y axis, in design units."""
    strip = Image.new("L", (1, BASE))
    px = strip.load()
    for y in range(BASE):
        t = clamp(((y + 0.5) - y0) / (y1 - y0))
        px[0, y] = round(255 * clamp(a0 + (a1 - a0) * (t**power)))
    ramp = strip.resize((n, n), Image.Resampling.BICUBIC)
    return ramp


def color_layer(n: int, color, alpha_mask: Image.Image) -> Image.Image:
    layer = Image.new("RGBA", (n, n), tuple(color) + (0,))
    layer.putalpha(alpha_mask)
    return layer


def gradient_layer(n: int, texture: Image.Image, alpha_mask: Image.Image) -> Image.Image:
    layer = fit_texture(texture, n).convert("RGBA")
    layer.putalpha(alpha_mask)
    return layer


# --------------------------------------------------------------------------- #
# Shape helpers (all coordinates in the 512-unit design space)
# --------------------------------------------------------------------------- #


def squircle_points(a: float, exp: float = 4.6, steps: int = 720):
    pts = []
    for i in range(steps):
        ang = 2.0 * math.pi * i / steps
        c, s = math.cos(ang), math.sin(ang)
        pts.append(
            (
                BASE / 2 + a * math.copysign(abs(c) ** (2.0 / exp), c),
                BASE / 2 + a * math.copysign(abs(s) ** (2.0 / exp), s),
            )
        )
    return pts


def squircle_mask(n: int, inset: float = 0.0) -> Image.Image:
    """Continuous-corner (superellipse) rounded square, transparent outside."""
    m = Image.new("L", (n, n), 0)
    d = ImageDraw.Draw(m)
    s = n / BASE
    d.polygon([(x * s, y * s) for x, y in squircle_points(236.0 - inset)], fill=255)
    return m


def rounded_rect_mask(n: int, box, radius: float) -> Image.Image:
    m = Image.new("L", (n, n), 0)
    d = ImageDraw.Draw(m)
    s = n / BASE
    x0, y0, x1, y1 = box
    d.rounded_rectangle([x0 * s, y0 * s, x1 * s, y1 * s], radius=max(0.2, radius) * s, fill=255)
    return m


def rounded_polygon(points, radii, steps: int = 12):
    """Polygon with quadratic-Bezier rounded corners; radii in design units."""
    out = []
    count = len(points)
    for i, (bx, by) in enumerate(points):
        ax, ay = points[(i - 1) % count]
        cx, cy = points[(i + 1) % count]
        r = radii[i]
        uax, uay = ax - bx, ay - by
        ucx, ucy = cx - bx, cy - by
        la, lc = math.hypot(uax, uay), math.hypot(ucx, ucy)
        uax, uay, ucx, ucy = uax / la, uay / la, ucx / lc, ucy / lc
        cosang = clamp(uax * ucx + uay * ucy, -1.0, 1.0)
        angle = math.acos(cosang)
        if angle < 1e-4:
            out.append((bx, by))
            continue
        d = r / math.tan(angle / 2.0)
        d = min(d, 0.45 * la, 0.45 * lc)
        p0 = (bx + uax * d, by + uay * d)
        p1 = (bx + ucx * d, by + ucy * d)
        for k in range(steps + 1):
            t = k / steps
            mt = 1.0 - t
            out.append(
                (
                    mt * mt * p0[0] + 2 * mt * t * bx + t * t * p1[0],
                    mt * mt * p0[1] + 2 * mt * t * by + t * t * p1[1],
                )
            )
    return out


# Bolt outline in local units, centred on (0, 0). Points run clockwise.
BOLT_SHAPE = ((36.0, -86.0), (-50.0, 12.0), (-6.0, 12.0), (-36.0, 86.0), (50.0, -16.0), (4.0, -16.0))
BOLT_RADII = (4.2, 8.5, 3.6, 4.2, 8.5, 3.6)


def _round_stroke(draw: ImageDraw.ImageDraw, p0, p1, width: float, fill: int = 255):
    w = max(1, round(width))
    r = w / 2.0
    draw.line([p0, p1], fill=fill, width=w)
    for x, y in (p0, p1):
        draw.ellipse([x - r, y - r, x + r, y + r], fill=fill)


# --------------------------------------------------------------------------- #
# Optical profiles and geometry
# --------------------------------------------------------------------------- #


@dataclass(frozen=True)
class MasterGeometry:
    body: tuple = (80.0, 206.0, 366.0, 394.0)  # x0, y0, x1, y1
    body_r: float = 54.0
    nub: tuple = (360.0, 258.0, 412.0, 342.0)
    nub_r: float = 21.0
    leaf_base: tuple = (396.0, 236.0)
    leaf_tip: tuple = (452.0, 106.0)
    leaf_half_w: float = 37.0
    bolt_center: tuple = (223.0, 300.0)
    bolt_scale: float = 0.93
    bolt_wide: float = 1.0
    bolt_round: float = 1.0


MASTER = MasterGeometry()

# At 16-20 px the battery is drawn slightly taller and the bolt a little wider
# so the mark survives the pixel grid. It stays the same design, just optimised.
TINY_MASTER = MasterGeometry(
    body=(78.0, 190.0, 362.0, 406.0),
    body_r=56.0,
    nub=(356.0, 256.0, 408.0, 340.0),
    nub_r=22.0,
    leaf_base=(392.0, 232.0),
    leaf_tip=(450.0, 100.0),
    bolt_center=(220.0, 298.0),
)


@dataclass(frozen=True)
class Optical:
    ss: int  # supersampling factor for rendering
    tiny: bool = False  # use the tiny-size master (taller battery, wider bolt)
    zoom: float = 1.0  # optical size boost (about the canvas centre)
    leaf_len: float = 1.0
    leaf_w: float = 1.0
    bolt: float = 1.0
    bolt_wide: float = 1.0
    bolt_round: float = 1.0
    vein: int = 2  # 0 = none, 1 = midrib, 2 = midrib + side vein
    rim: float = 1.0
    gloss: float = 1.0
    shadow: float = 1.0


# Small sizes get slightly bolder marks and a touch more fill; decorative
# details (veins) are dropped where they would turn into noise.
PROFILES: dict[int, Optical] = {
    512: Optical(ss=3, vein=2),
    256: Optical(ss=4, vein=2),
    128: Optical(ss=6, vein=2),
    64: Optical(ss=8, vein=1),
    48: Optical(ss=8, leaf_len=1.03, leaf_w=1.02, bolt=1.02, vein=0),
    40: Optical(ss=8, leaf_len=1.03, leaf_w=1.02, bolt=1.02, vein=0),
    32: Optical(ss=10, zoom=1.025, leaf_len=1.06, leaf_w=1.05, bolt=1.045, bolt_wide=1.22, bolt_round=0.5, vein=0, rim=0.9),
    24: Optical(ss=12, zoom=1.02, leaf_len=1.07, leaf_w=1.05, bolt=1.06, bolt_wide=1.28, bolt_round=0.45, vein=0, rim=0.9),
    20: Optical(ss=16, tiny=True, zoom=1.035, leaf_len=1.10, leaf_w=1.08, bolt=1.08, bolt_wide=1.28, bolt_round=0.4, vein=0, rim=0.85),
    16: Optical(ss=16, tiny=True, zoom=1.035, leaf_len=1.10, leaf_w=1.08, bolt=1.08, bolt_wide=1.28, bolt_round=0.4, vein=0, rim=0.85),
}


def geometry_for(opt: Optical) -> MasterGeometry:
    g = TINY_MASTER if opt.tiny else MASTER
    bx, by = g.leaf_base
    tx, ty = g.leaf_tip
    geo = replace(
        g,
        leaf_tip=(bx + (tx - bx) * opt.leaf_len, by + (ty - by) * opt.leaf_len),
        leaf_half_w=g.leaf_half_w * opt.leaf_w,
        bolt_scale=g.bolt_scale * opt.bolt,
        bolt_wide=g.bolt_wide * opt.bolt_wide,
        bolt_round=g.bolt_round * opt.bolt_round,
    )
    if opt.zoom != 1.0:
        z = opt.zoom
        c = BASE / 2.0

        def pt(p):
            return (c + (p[0] - c) * z, c + (p[1] - c) * z)

        def box(b):
            x0, y0 = pt((b[0], b[1]))
            x1, y1 = pt((b[2], b[3]))
            return (x0, y0, x1, y1)

        geo = replace(
            geo,
            body=box(geo.body),
            body_r=geo.body_r * z,
            nub=box(geo.nub),
            nub_r=geo.nub_r * z,
            leaf_base=pt(geo.leaf_base),
            leaf_tip=pt(geo.leaf_tip),
            leaf_half_w=geo.leaf_half_w * z,
            bolt_center=pt(geo.bolt_center),
            bolt_scale=geo.bolt_scale * z,
        )
    return geo


# --------------------------------------------------------------------------- #
# Masks for the battery, bolt and leaf
# --------------------------------------------------------------------------- #


def battery_masks(n: int, geo: MasterGeometry, inset: float = 0.0):
    def inset_box(b):
        return (b[0] + inset, b[1] + inset, b[2] - inset, b[3] - inset)

    body = rounded_rect_mask(n, inset_box(geo.body), max(0.5, geo.body_r - inset))
    nub = rounded_rect_mask(n, inset_box(geo.nub), max(0.5, geo.nub_r - inset))
    return body, nub, ImageChops.lighter(body, nub)


def bolt_mask(n: int, geo: MasterGeometry) -> Image.Image:
    cx, cy = geo.bolt_center
    scale = geo.bolt_scale
    pts = [(cx + x * geo.bolt_wide * scale, cy + y * scale) for x, y in BOLT_SHAPE]
    outline = rounded_polygon(pts, [r * geo.bolt_round * scale for r in BOLT_RADII])
    m = Image.new("L", (n, n), 0)
    d = ImageDraw.Draw(m)
    s = n / BASE
    d.polygon([(x * s, y * s) for x, y in outline], fill=255)
    return m


def _leaf_frame(geo: MasterGeometry):
    bx, by = geo.leaf_base
    tx, ty = geo.leaf_tip
    dx, dy = tx - bx, ty - by
    length = math.hypot(dx, dy)
    ux, uy = dx / length, dy / length
    nx, ny = -uy, ux  # points to the lower-right / narrower side for an up-right leaf
    return bx, by, length, ux, uy, nx, ny


def leaf_outline_mask(n: int, geo: MasterGeometry) -> Image.Image:
    """Asymmetric leaf blade plus a short round stem, as one mask."""
    s = n / BASE
    bx, by, length, ux, uy, nx, ny = _leaf_frame(geo)
    hw = geo.leaf_half_w

    def P(t, side):
        return (
            (bx + ux * t * length + nx * side * hw) * s,
            (by + uy * t * length + ny * side * hw) * s,
        )

    def bez(p0, p1, p2, p3, t):
        mt = 1.0 - t
        return (
            mt**3 * p0[0] + 3 * mt**2 * t * p1[0] + 3 * mt * t**2 * p2[0] + t**3 * p3[0],
            mt**3 * p0[1] + 3 * mt**2 * t * p1[1] + 3 * mt * t**2 * p2[1] + t**3 * p3[1],
        )

    B, T = P(0.0, 0.0), P(1.0, 0.0)
    cw_neg, cw_pos = 1.42, 1.17  # fuller upper-left flank, slimmer lower-right flank
    samples = 96
    pts = []
    for i in range(samples + 1):
        pts.append(bez(B, P(0.19, -cw_neg), P(0.68, -cw_neg), T, i / samples))
    for i in range(1, samples):
        pts.append(bez(T, P(0.72, cw_pos), P(0.22, cw_pos), B, i / samples))

    m = Image.new("L", (n, n), 0)
    d = ImageDraw.Draw(m)
    # stem: rounded stroke reaching back into the battery terminal
    stem_len = 0.22 * length
    stem_w = 0.105 * length
    stem_end = ((bx - ux * stem_len) * s, (by - uy * stem_len) * s)
    _round_stroke(d, B, stem_end, stem_w * s)
    _round_stroke(d, B, P(0.07, 0.0), stem_w * s)
    d.polygon(pts, fill=255)
    return m


def leaf_vein_mask(n: int, geo: MasterGeometry, style: int) -> Image.Image | None:
    if style <= 0:
        return None
    s = n / BASE
    bx, by, length, ux, uy, nx, ny = _leaf_frame(geo)
    hw = geo.leaf_half_w

    def P(t, side=0.0):
        return (
            (bx + ux * t * length + nx * side * hw) * s,
            (by + uy * t * length + ny * side * hw) * s,
        )

    carve = Image.new("L", (n, n), 0)
    d = ImageDraw.Draw(carve)
    # main rib, following the blade axis
    _round_stroke(d, P(0.075, -0.01), P(0.735, -0.045), 0.052 * length * s)
    if style >= 2:
        # one curved-feeling side vein on the fuller flank
        _round_stroke(d, P(0.355, -0.03), P(0.535, -0.505), 0.043 * length * s)
    return carve


def leaf_mask(n: int, geo: MasterGeometry, style: int) -> Image.Image:
    outline = leaf_outline_mask(n, geo)
    veins = leaf_vein_mask(n, geo, style)
    if veins is not None:
        outline = ImageChops.subtract(outline, veins)
    return outline


# --------------------------------------------------------------------------- #
# Compositing and rendering
# --------------------------------------------------------------------------- #


def render_icon(size: int) -> Image.Image:
    """Render one icon frame at `size` px, using its optical profile."""
    opt = PROFILES[size]
    geo = geometry_for(opt)
    n = size * opt.ss
    s = n / BASE

    sq = squircle_mask(n)

    # --- deep navy squircle with rim light ---------------------------------
    background = fit_texture(BG_TEXTURE, n).convert("RGBA")
    background.putalpha(sq)
    canvas = background

    rim_mask = ImageChops.subtract(sq, squircle_mask(n, inset=2.8))
    rim_ramp = vertical_ramp(n, 34, 486, 0.58 * opt.rim, 0.10 * opt.rim, 1.1)
    canvas = Image.alpha_composite(
        canvas, color_layer(n, (232, 251, 247), ImageChops.multiply(rim_mask, rim_ramp))
    )

    # --- battery silhouettes ------------------------------------------------
    body, nub, silhouette = battery_masks(n, geo)

    # soft ambient + tighter contact shadow under the battery
    for blur, dy, alpha in ((24.0, 18.0, 0.50), (7.0, 6.0, 0.30)):
        sh = silhouette.filter(ImageFilter.GaussianBlur(blur * s))
        sh = ImageChops.offset(sh, 0, round(dy * s))
        sh = ImageChops.multiply(sh, sq).point(lambda v, a=alpha * opt.shadow: round(v * a))
        canvas = Image.alpha_composite(canvas, color_layer(n, (2, 8, 20), sh))

    # --- battery body -------------------------------------------------------
    grp = Image.new("RGBA", (n, n), (0, 0, 0, 0))
    grp = Image.alpha_composite(grp, gradient_layer(n, BODY_TEXTURE, body))
    grp = Image.alpha_composite(grp, gradient_layer(n, NUB_TEXTURE, nub))

    h = geo.body[3] - geo.body[1]
    gloss = vertical_ramp(n, geo.body[1] + 2, geo.body[1] + h * 0.55, 0.18 * opt.gloss, 0.0, 1.25)
    grp = Image.alpha_composite(
        grp, color_layer(n, (255, 255, 255), ImageChops.multiply(silhouette, gloss))
    )
    shade = vertical_ramp(n, geo.body[3] - h * 0.40, geo.body[3], 0.0, 0.18 * opt.gloss, 1.5)
    grp = Image.alpha_composite(
        grp, color_layer(n, (2, 48, 40), ImageChops.multiply(silhouette, shade))
    )

    # crisp specular rim around the whole silhouette
    _, _, inner_sil = battery_masks(n, geo, inset=2.6)
    rim = ImageChops.subtract(silhouette, inner_sil)
    rim_a = vertical_ramp(n, geo.body[1], geo.body[3], 0.86 * opt.rim, 0.22 * opt.rim, 1.0)
    grp = Image.alpha_composite(
        grp, color_layer(n, (240, 255, 251), ImageChops.multiply(rim, rim_a))
    )

    # --- lightning cut-out ---------------------------------------------------
    bolt = bolt_mask(n, geo)
    gs = bolt.filter(ImageFilter.GaussianBlur(3.0 * s))
    gs = ImageChops.offset(gs, 0, round(3.0 * s))
    gs = ImageChops.multiply(gs, silhouette).point(lambda v: round(v * 0.34))
    grp = Image.alpha_composite(grp, color_layer(n, (2, 40, 34), gs))
    grp = Image.alpha_composite(
        grp, color_layer(n, rgb("#0A1B2D"), bolt.point(lambda v: round(v * 0.96)))
    )

    canvas = Image.alpha_composite(canvas, grp)

    # --- leaf sprout ---------------------------------------------------------
    leaf = leaf_mask(n, geo, opt.vein)

    lsh = leaf.filter(ImageFilter.GaussianBlur(11.0 * s))
    lsh = ImageChops.offset(lsh, round(4.0 * s), round(12.0 * s))
    lsh = ImageChops.multiply(lsh, sq).point(lambda v: round(v * 0.55 * opt.shadow))
    canvas = Image.alpha_composite(canvas, color_layer(n, (2, 8, 20), lsh))

    lgrp = gradient_layer(n, LEAF_TEXTURE, leaf)

    # soft light on the tip and a little depth toward the stem
    leaf_gloss = vertical_ramp(n, geo.leaf_tip[1] - 4, geo.leaf_base[1] + 6, 0.28 * opt.gloss, 0.0, 1.35)
    lgrp = Image.alpha_composite(
        lgrp, color_layer(n, (255, 255, 255), ImageChops.multiply(leaf, leaf_gloss))
    )
    stem_shade = vertical_ramp(
        n,
        max(geo.leaf_base[1] - 8, geo.leaf_base[1] - 0.02 * math.hypot(geo.leaf_tip[0] - geo.leaf_base[0], geo.leaf_tip[1] - geo.leaf_base[1])),
        geo.leaf_base[1] + 46,
        0.0,
        0.16 * opt.gloss,
        1.4,
    )
    lgrp = Image.alpha_composite(
        lgrp, color_layer(n, (3, 70, 52), ImageChops.multiply(leaf, stem_shade))
    )
    canvas = Image.alpha_composite(canvas, lgrp)

    # --- clip to squircle, resample with premultiplied alpha ----------------
    canvas.putalpha(ImageChops.multiply(canvas.getchannel("A"), sq))
    return resample_rgba(canvas, size)


def resample_rgba(img: Image.Image, size: int) -> Image.Image:
    """High-quality downsample using premultiplied alpha to avoid dark fringes."""
    if img.size == (size, size):
        return img
    r, g, b, a = img.split()
    prem = [ImageChops.multiply(ch, a) for ch in (r, g, b)]
    prem = [ch.resize((size, size), Image.Resampling.LANCZOS) for ch in prem]
    alpha = a.resize((size, size), Image.Resampling.LANCZOS)
    out = Image.new("RGBA", (size, size))
    po = out.load()
    ap = alpha.load()
    rp, gp, bp = (ch.load() for ch in prem)
    for y in range(size):
        for x in range(size):
            av = ap[x, y]
            if av == 0:
                po[x, y] = (0, 0, 0, 0)
            else:
                po[x, y] = (
                    min(255, round(rp[x, y] * 255 / av)),
                    min(255, round(gp[x, y] * 255 / av)),
                    min(255, round(bp[x, y] * 255 / av)),
                    av,
                )
    return out


# --------------------------------------------------------------------------- #
# ICO writing and validation
# --------------------------------------------------------------------------- #


def dib_frame(image: Image.Image) -> bytes:
    """Encode one RGBA icon frame as a 32-bit BMP/DIB icon resource.

    Layout expected inside an ICO: BITMAPINFOHEADER (biHeight = 2 * height),
    bottom-up BGRA XOR pixels, then a 1-bit AND mask for legacy fallback.
    Using DIB frames (rather than PNG frames) keeps the ICO readable by
    .NET Framework's System.Drawing.Icon as well as the Windows shell.
    """
    if image.mode != "RGBA" or image.width != image.height:
        raise ValueError("ICO frames must be square RGBA images")
    w = h = image.width
    px = image.load()

    xor = bytearray(w * h * 4)
    for y in range(h):
        row = (h - 1 - y) * w * 4
        for x in range(w):
            r, g, b, a = px[x, y]
            i = row + x * 4
            xor[i : i + 4] = bytes((b, g, r, a))  # bottom-up BGRA

    stride = ((w + 31) // 32) * 4
    and_mask = bytearray(stride * h)
    for y in range(h):
        mrow = (h - 1 - y) * stride
        for x in range(w):
            if px[x, y][3] == 0:
                and_mask[mrow + (x // 8)] |= 1 << (7 - (x % 8))

    size_image = len(xor) + len(and_mask)
    header = struct.pack("<IiiHHIIiiII", 40, w, h * 2, 1, 32, 0, size_image, 0, 0, 0, 0)
    return header + bytes(xor) + bytes(and_mask)


def write_ico(path: Path, frames: dict[int, bytes]) -> None:
    """Write an ICO whose frames are 32-bit BGRA DIB resources."""
    sizes = sorted(frames)
    header = struct.pack("<HHH", 0, 1, len(sizes))
    entries = []
    payload = b""
    offset = 6 + 16 * len(sizes)
    for size in sizes:
        data = frames[size]
        w = 0 if size >= 256 else size
        entries.append(struct.pack("<BBBBHHII", w, w, 0, 0, 1, 32, len(data), offset))
        payload += data
        offset += len(data)
    path.write_bytes(header + b"".join(entries) + payload)


def parse_ico(path: Path):
    data = path.read_bytes()
    reserved, kind, count = struct.unpack_from("<HHH", data, 0)
    if reserved != 0 or kind != 1:
        raise ValueError("Not a valid ICONDIR header")
    entries = []
    for i in range(count):
        w, h, colors, res, planes, bpp, nbytes, off = struct.unpack_from("<BBBBHHII", data, 6 + 16 * i)
        chunk = data[off : off + nbytes]
        size = w or 256
        if colors != 0 or res != 0 or planes != 1 or bpp != 32 or size != (h or 256):
            raise ValueError(f"Entry {i} has an invalid ICONDIRENTRY")
        if len(chunk) < 40:
            raise ValueError(f"Entry {i} is truncated")
        (bi_size, bi_w, bi_h, bi_planes, bi_bpp, bi_comp, bi_img, _, _, _, _) = struct.unpack_from(
            "<IiiHHIIiiII", chunk, 0
        )
        stride = ((size + 31) // 32) * 4
        expected = 40 + size * size * 4 + stride * size
        if (bi_size, bi_w, bi_h, bi_planes, bi_bpp, bi_comp) != (40, size, size * 2, 1, 32, 0):
            raise ValueError(f"Entry {i} has an invalid BITMAPINFOHEADER")
        # biSizeImage conventionally covers only the XOR bitmap; the AND mask
        # follows it. Some encoders set it to the full payload, so accept both.
        if nbytes != expected or bi_img not in (size * size * 4, expected - 40):
            raise ValueError(f"Entry {i} has an unexpected frame size")
        entries.append(
            {"size": size, "width": size, "height": size, "colors": colors, "reserved": res,
             "planes": planes, "bpp": bpp, "bytes": nbytes, "offset": off, "format": "DIB 32-bit BGRA"}
        )
    pos = 6 + 16 * count
    for entry in sorted(entries, key=lambda e: e["offset"]):
        if entry["offset"] != pos:
            raise ValueError("ICO frame offsets are not contiguous")
        pos += entry["bytes"]
    if pos != len(data):
        raise ValueError("ICO byte count mismatch")
    return entries


def validate_ico(path: Path, expected: dict[int, Image.Image]) -> list[dict]:
    entries = parse_ico(path)
    got = sorted(e["size"] for e in entries)
    if got != sorted(ICO_SIZES):
        raise ValueError(f"ICO sizes mismatch: {got}")
    with Image.open(path) as im:
        if im.format != "ICO":
            raise ValueError("Pillow did not recognize the ICO")
        for size in ICO_SIZES:
            frame = im.ico.getimage((size, size))
            frame.load()
            if frame.size != (size, size) or frame.mode != "RGBA":
                raise ValueError(f"Bad frame {size}: {frame.size} {frame.mode}")
            if frame.tobytes() != expected[size].tobytes():
                raise ValueError(f"Frame {size} does not round-trip pixel-exactly")
            alpha = frame.getchannel("A").getextrema()
            if alpha[0] != 0 or alpha[1] != 255:
                raise ValueError(f"Frame {size} has unexpected alpha extrema {alpha}")
    return entries


# --------------------------------------------------------------------------- #
# Entry point
# --------------------------------------------------------------------------- #


def main(argv=None) -> int:
    if hasattr(sys.stdout, "reconfigure"):
        try:
            sys.stdout.reconfigure(encoding="utf-8", errors="replace")
        except Exception:
            pass

    ASSET_DIR.mkdir(parents=True, exist_ok=True)

    # PNG exports
    for size, name in PNG_FILES.items():
        image = render_icon(size)
        dest = ASSET_DIR / name
        image.save(dest, format="PNG", optimize=True)
        print(f"wrote {dest.name}: {size}x{size} {image.mode}, {dest.stat().st_size} bytes")

    # ICO frames: each size is rendered from scratch at its own supersampling
    # factor and stored as an uncompressed 32-bit BGRA DIB entry.
    frames = {}
    renders = {}
    for size in ICO_SIZES:
        image = render_icon(size)
        assert image.size == (size, size) and image.mode == "RGBA"
        renders[size] = image
        frames[size] = dib_frame(image)
    ico_path = ASSET_DIR / "app.ico"
    write_ico(ico_path, frames)

    entries = validate_ico(ico_path, renders)
    print(f"wrote {ico_path.name}: {len(entries)} frames, {ico_path.stat().st_size} bytes")
    for e in entries:
        print(f"  {e['size']:>3} x {e['size']:<3}  {e['bpp']}-bit RGBA  {e['bytes']:>6} bytes DIB")
    print("ICO validation passed: all required sizes present, pixel-exact, and decodable.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
