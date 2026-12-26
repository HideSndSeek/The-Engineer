#!/usr/bin/env python3
"""
Vanilla-StS2-Backed Wixel Post-Generation Retouch Pass (v3.2)
-------------------------------------------------------------
Transforms over-detailed / bloom-heavy 2K Wixel outputs into crisp, calm, instantly
distinguishable Slay the Spire 2 anime card portraits (1000x760 HD or 606x852 Ancient):
  1. Removes milky white-pink bloom haze & tames blown-out glare (GLARE% -> 1-4%).
  2. Suppresses 1-2px micro-confetti sparkle dust via gentle median blend.
  3. Reinforces bold dark-plum anime ink outlines (#221430) on dark ridges only (zero white halos).
  4. Calms outer background clutter via Median(5) + light 2px pass + multiplicative rich card-mood
     shadow tint (NO blurry photo bokeh, NO muddy grey fog!) around a custom focal spotlight.
  5. Clean Lanczos downscale to 1000x760 (or 606x852 for Ancient cards).

Usage:
  /usr/bin/python3 wixel_calm_retouch.py <raw_2k.png> <out.png> \
      --mood foundry|crimson|bastion|atelier|cosmos|arena \
      [--ancient] [--focal 0.50,0.45,0.36,0.42,0]
"""
import argparse
import numpy as np
from PIL import Image, ImageFilter

MOODS = {
    "cosmos":  ((0.56, 0.38, 0.88), 1.55, 1.08),  # Deep Midnight Royal-Amethyst
    "foundry": ((0.76, 0.44, 0.34), 1.50, 1.06),  # Deep Foundry Ember-Bronze
    "bastion": ((0.46, 0.44, 0.72), 1.55, 1.08),  # Deep Cool Bastion Indigo-Plum
    "crimson": ((0.80, 0.34, 0.42), 1.55, 1.07),  # Deep Crimson-Burgundy Dusk
    "atelier": ((0.68, 0.52, 0.38), 1.60, 1.08),  # Warm Deep Espresso-Sepia Workshop
    "arena":   ((0.58, 0.40, 0.56), 1.65, 1.07),  # Deep Charcoal-Plum Arena
}


def fit_crop(im, tw, th):
    w, h = im.size
    tar, car = tw / th, w / h
    if car > tar:
        nw = int(round(h * tar))
        x0 = (w - nw) // 2
        return im.crop((x0, 0, x0 + nw, h))
    nh = int(round(w / tar))
    y0 = (h - nh) // 2
    return im.crop((0, y0, w, y0 + nh))


def build_focal_mask(h, w, ellipses):
    yy, xx = np.meshgrid(np.linspace(0, 1, h, dtype=np.float32), np.linspace(0, 1, w, dtype=np.float32), indexing="ij")
    mask = np.zeros((h, w), dtype=np.float32)
    for cx, cy, rx, ry, rot_deg in ellipses:
        rad = np.deg2rad(rot_deg)
        c, s = np.cos(rad), np.sin(rad)
        dx, dy = xx - cx, yy - cy
        u = (dx * c + dy * s) / rx
        v = (-dx * s + dy * c) / ry
        d2 = u * u + v * v
        m = np.exp(-0.5 * np.maximum(0.0, d2 - 0.40) ** 1.35 * 1.40)
        m = np.where(d2 <= 0.40, 1.0, m)
        mask = np.maximum(mask, m)
    return np.clip(mask, 0.0, 1.0)


def retouch(raw_im, tw, th, ellipses, bg_mult, bg_gamma, fg_gamma):
    im = fit_crop(raw_im.convert("RGB"), tw, th)
    arr = np.asarray(im, dtype=np.float32) / 255.0
    H, W, _ = arr.shape

    luma = 0.2126 * arr[..., 0] + 0.7152 * arr[..., 1] + 0.0722 * arr[..., 2]
    p04 = float(np.percentile(luma, 4))
    floor_lift = max(0.0, (p04 - 0.105) * 0.48)
    luma_clean = np.clip((luma - floor_lift) / max(1e-4, 1.0 - floor_lift * 0.55), 0.0, 1.0)
    luma_clean = np.power(luma_clean, fg_gamma)
    hi = np.clip((luma_clean - 0.80) / 0.20, 0.0, 1.0)
    luma_clean = luma_clean - 0.08 * (hi ** 1.45)
    ratio = np.clip(luma_clean / np.maximum(luma, 1e-4), 0.0, 1.38)
    fg = np.clip(arr * ratio[..., None], 0.0, 1.0)

    fg_u8 = Image.fromarray((fg * 255.0 + 0.5).astype(np.uint8))
    fg_med = np.asarray(fg_u8.filter(ImageFilter.MedianFilter(size=3)), dtype=np.float32) / 255.0
    fg = fg * 0.68 + fg_med * 0.32

    fg_u8_2 = Image.fromarray((fg * 255.0 + 0.5).astype(np.uint8))
    l_u8 = fg_u8_2.convert("L")
    l_f = np.asarray(l_u8, dtype=np.float32) / 255.0
    b_fine = np.asarray(l_u8.filter(ImageFilter.GaussianBlur(radius=1.9)), dtype=np.float32) / 255.0
    b_med = np.asarray(l_u8.filter(ImageFilter.GaussianBlur(radius=4.2)), dtype=np.float32) / 255.0
    dark_ridge = np.maximum(0.0, (b_fine - l_f) * 0.65 + (b_med - l_f) * 0.35)
    ink_alpha = np.clip((dark_ridge - 0.017) * 4.0, 0.0, 0.56) * np.clip((0.88 - l_f) / 0.25, 0.0, 1.0)
    ink_col = np.array([34 / 255.0, 20 / 255.0, 48 / 255.0], dtype=np.float32)
    fg = fg * (1.0 - ink_alpha[..., None]) + ink_col * ink_alpha[..., None]

    bg_im = fg_u8.filter(ImageFilter.MedianFilter(size=5)).filter(ImageFilter.GaussianBlur(radius=2.0))
    bg = np.asarray(bg_im, dtype=np.float32) / 255.0
    bg = np.power(np.clip(bg, 0.0, 1.0), bg_gamma)
    mult = np.array(bg_mult, dtype=np.float32)[None, None, :]
    bg = np.clip(bg * mult, 0.0, 1.0)
    bg_l = 0.2126 * bg[..., 0] + 0.7152 * bg[..., 1] + 0.0722 * bg[..., 2]
    bg_hi = np.clip((bg_l - 0.48) / 0.52, 0.0, 1.0)
    bg = bg * (1.0 - 0.28 * bg_hi[..., None])

    focal = build_focal_mask(H, W, ellipses)
    if tw == 606:
        y_norm = np.linspace(0, 1, H, dtype=np.float32)[:, None]
        bot_calm = np.clip((y_norm - 0.72) / 0.26, 0.0, 1.0)
        focal = focal * (1.0 - 0.58 * bot_calm)

    comp = fg * focal[..., None] + bg * (1.0 - focal[..., None])
    comp_l = (0.2126 * comp[..., 0] + 0.7152 * comp[..., 1] + 0.0722 * comp[..., 2])[..., None]
    comp = np.clip(comp_l + (comp - comp_l) * (1.0 + 0.10 * focal[..., None]), 0.0, 1.0)

    hd = Image.fromarray((comp * 255.0 + 0.5).astype(np.uint8)).resize((tw, th), Image.Resampling.LANCZOS)
    return hd.filter(ImageFilter.UnsharpMask(radius=0.85, percent=48, threshold=3))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("src")
    ap.add_argument("dst")
    ap.add_argument("--mood", choices=list(MOODS.keys()), default="cosmos")
    ap.add_argument("--ancient", action="store_true")
    ap.add_argument("--focal", action="append", default=None, help="cx,cy,rx,ry,rot_deg (repeatable)")
    args = ap.parse_args()

    tw, th = (606, 852) if args.ancient else (1000, 760)
    ellipses = [tuple(float(v) for v in s.split(",")) for s in args.focal] if args.focal else [(0.50, 0.46, 0.36, 0.40, 0.0)]
    bg_mult, bg_gamma, fg_gamma = MOODS[args.mood]
    out = retouch(Image.open(args.src), tw, th, ellipses, bg_mult, bg_gamma, fg_gamma)
    out.save(args.dst, optimize=True)
    print(f"Saved retouched {tw}x{th} ({args.mood}) -> {args.dst}")


if __name__ == "__main__":
    main()
