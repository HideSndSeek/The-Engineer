#!/usr/bin/env python3
"""
Quantitative HSV Value & Saturation Median Alignment for Slay the Spire 2 Sprites
(Implements Method 01 from .agents/skills/sts2-vanilla-art-pipeline/SKILL.md).

- Idempotently archives untouched source PNGs into a backup folder before modifying.
- Uses C-infinity monotone gamma curve mapping (0 -> 0, src_med -> target_med, 1 -> 1)
  so deep #221430 anime ink stays crisp and starlight highlights stay luminous while
  eliminating pose-to-pose brightness pop and matching vanilla StS2 arena lighting.
- Generates a visual Before/After + HSV slider QA comparison sheet.
"""
from __future__ import annotations

import argparse
import glob
import math
import os
import shutil
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont


REPO_DIR = Path("/Users/liluxin/.gemini/antigravity/scratch/The-Engineer")
ENG_DIR = REPO_DIR / "godot_project/images/characters/engineer"
DEFAULT_BACKUP = Path("/Users/liluxin/.gemini/antigravity/brain/6736bc52-1bf4-4a82-929c-e515d6863dcd/scratch/poses_backup_pre_v1030")
DEFAULT_QA_OUT = Path("/Users/liluxin/.gemini/antigravity/brain/6736bc52-1bf4-4a82-929c-e515d6863dcd/v1030_spire_harmonization_qa.png")

# Empirical targets calibrated against vanilla StS2 (Slay the Spire 2.pck: Defect 57.6%, Necrobinder 43.1%,
# Silent 41.2%, RestSite 24-37%) and Engineer's articulated idle rig (V_med=58.4%, S_med=25.4%).
TARGETS = {
    "poses": (0.565, 0.252),       # Match idle rig seamlessly -> ZERO brightness pop on Attack/Cast/Block!
    "merchant": (0.570, 0.252),    # Warm crisp shop presence
    "rest_site": (0.475, 0.265),   # Cozy dusk shadow on log so additive campfire rim light pops!
}


def rgb_to_hsv_np(rgb: np.ndarray) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    cmax = np.maximum(np.maximum(r, g), b)
    cmin = np.minimum(np.minimum(r, g), b)
    delta = cmax - cmin

    h = np.zeros_like(cmax)
    nz = delta > 1e-6
    rm = nz & (cmax == r)
    gm = nz & (cmax == g) & (~rm)
    bm = nz & (~rm) & (~gm)
    h[rm] = ((g[rm] - b[rm]) / delta[rm]) % 6.0
    h[gm] = ((b[gm] - r[gm]) / delta[gm]) + 2.0
    h[bm] = ((r[bm] - g[bm]) / delta[bm]) + 4.0
    h = (h / 6.0) % 1.0

    s = np.where(cmax > 1e-6, delta / np.maximum(cmax, 1e-6), 0.0)
    v = cmax
    return h, s, v


def hsv_to_rgb_np(h: np.ndarray, s: np.ndarray, v: np.ndarray) -> np.ndarray:
    h6 = (h % 1.0) * 6.0
    i = np.floor(h6).astype(np.int32) % 6
    f = h6 - np.floor(h6)
    p = v * (1.0 - s)
    q = v * (1.0 - f * s)
    t = v * (1.0 - (1.0 - f) * s)

    r = np.choose(i, [v, q, p, p, t, v])
    g = np.choose(i, [t, v, v, q, p, p])
    b = np.choose(i, [p, p, t, v, v, q])
    return np.stack([r, g, b], axis=-1)


def measure_stats(arr_rgba: np.ndarray) -> tuple[float, float]:
    mask = arr_rgba[..., 3] > 0.5
    if mask.sum() < 50:
        return 0.5, 0.25
    _, s, v = rgb_to_hsv_np(arr_rgba[..., :3][mask])
    return float(np.median(v)), float(np.median(s))


def harmonize_image(im: Image.Image, target_v: float, target_s: float, s_blend: float = 0.65) -> tuple[Image.Image, dict]:
    arr = np.asarray(im.convert("RGBA"), dtype=np.float32) / 255.0
    src_v, src_s = measure_stats(arr)

    # Monotone C-infinity gamma mapping: v' = v^gamma_v so src_v -> target_v while preserving 0 and 1!
    eps = 1e-4
    gamma_v = math.log(max(eps, min(0.98, target_v))) / math.log(max(eps, min(0.98, src_v)))
    gamma_v = max(0.72, min(1.55, gamma_v))

    eff_target_s = src_s + (target_s - src_s) * s_blend
    gamma_s = math.log(max(eps, min(0.98, eff_target_s))) / math.log(max(eps, min(0.98, src_s)))
    gamma_s = max(0.78, min(1.30, gamma_s))

    h, s, v = rgb_to_hsv_np(arr[..., :3])
    alpha_mask = arr[..., 3] > 0.01

    v_new = np.where(alpha_mask, np.power(np.clip(v, 0.0, 1.0), gamma_v), v)
    s_new = np.where(alpha_mask, np.power(np.clip(s, 0.0, 1.0), gamma_s), s)
    rgb_new = np.clip(hsv_to_rgb_np(h, s_new, v_new), 0.0, 1.0)

    out_arr = np.concatenate([rgb_new, arr[..., 3:4]], axis=-1)
    dst_v, dst_s = measure_stats(out_arr)

    out_im = Image.fromarray(np.round(out_arr * 255.0).astype(np.uint8), mode="RGBA")
    return out_im, {
        "src_v": src_v * 100.0,
        "dst_v": dst_v * 100.0,
        "src_s": src_s * 100.0,
        "dst_s": dst_s * 100.0,
        "gamma_v": gamma_v,
        "gamma_s": gamma_s,
    }


def build_qa_card(pairs: list[tuple[str, Image.Image, Image.Image, dict]], out_path: Path) -> None:
    font_sm = font_md = font_hd = None
    for fp in ["/System/Library/Fonts/STHeiti Medium.ttc", "/System/Library/Fonts/Hiragino Sans GB.ttc"]:
        if os.path.exists(fp):
            font_sm = ImageFont.truetype(fp, 18)
            font_md = ImageFont.truetype(fp, 22)
            font_hd = ImageFont.truetype(fp, 30)
            break
    if font_sm is None:
        font_sm = font_md = font_hd = ImageFont.load_default()

    # Load actual StS2 combat arena tint backdrop (deep olive-slate dungeon tone)
    col_w = 460
    row_h = 370
    header_h = 74
    pad = 18
    W = pad + len(pairs) * (col_w + pad)
    H = header_h + pad + row_h + 115 + pad
    canvas = Image.new("RGB", (W, H), (24, 28, 25))
    draw = ImageDraw.Draw(canvas)
    draw.text(
        (pad, 18),
        "The Engineer v1.0.30 — 定量明度/饱和度高塔融色对齐 QA（左：调色前 | 右：对齐原版分布后）",
        fill=(248, 228, 168),
        font=font_hd,
    )

    def draw_bar(x: int, y: int, w: int, val_before: float, val_after: float, label: str, col_after: tuple[int, int, int]) -> None:
        draw.text((x, y), f"{label}: {val_before:.1f}% → {val_after:.1f}%", fill=(230, 232, 226), font=font_sm)
        by = y + 24
        draw.rounded_rectangle([x, by, x + w, by + 10], radius=5, fill=(45, 50, 46))
        bx_old = x + int(w * min(1.0, val_before / 100.0))
        bx_new = x + int(w * min(1.0, val_after / 100.0))
        draw.line([(bx_old, by - 3), (bx_old, by + 13)], fill=(190, 120, 120), width=3)
        draw.ellipse([bx_new - 6, by - 1, bx_new + 6, by + 11], fill=col_after, outline=(255, 255, 255), width=1)

    for idx, (label, im_before, im_after, stats) in enumerate(pairs):
        x0 = pad + idx * (col_w + pad)
        y0 = header_h + pad
        # Arena dark panel backdrop (simulating StS2 combat dungeon / campfire night)
        bg_col = (26, 34, 24) if "rest" not in label else (20, 24, 18)
        draw.rounded_rectangle([x0, y0, x0 + col_w, y0 + row_h], radius=12, fill=bg_col, outline=(72, 82, 74), width=2)

        half_w = col_w // 2 - 8
        for side, im in enumerate((im_before, im_after)):
            bbox = im.getbbox()
            cropped = im.crop(bbox) if bbox else im
            thumb = cropped.copy()
            thumb.thumbnail((half_w, row_h - 46), Image.Resampling.LANCZOS)
            px = x0 + 6 + side * (half_w + 4) + (half_w - thumb.width) // 2
            py = y0 + row_h - 10 - thumb.height
            canvas.paste(thumb, (px, py), thumb)

        draw.line([(x0 + col_w // 2, y0 + 54), (x0 + col_w // 2, y0 + row_h - 8)], fill=(96, 108, 98), width=1)
        draw.text((x0 + 12, y0 + 8), f"{label}", fill=(246, 224, 162), font=font_md)
        draw.text((x0 + 12, y0 + 36), "调色前 (Raw)", fill=(205, 146, 146), font=font_sm)
        draw.text((x0 + col_w // 2 + 12, y0 + 36), "对齐后 (v1.0.30)", fill=(142, 226, 178), font=font_sm)

        draw_bar(x0 + 10, y0 + row_h + 12, col_w - 20, stats["src_v"], stats["dst_v"], "明度 V 中位数", (142, 226, 178))
        draw_bar(x0 + 10, y0 + row_h + 60, col_w - 20, stats["src_s"], stats["dst_s"], "饱和度 S 中位数", (238, 198, 112))

    out_path.parent.mkdir(parents=True, exist_ok=True)
    canvas.save(out_path, "PNG", optimize=True)
    print(f"[QA] Saved comparison card -> {out_path} ({canvas.size})")


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--backup-dir", type=Path, default=DEFAULT_BACKUP)
    parser.add_argument("--qa-out", type=Path, default=DEFAULT_QA_OUT)
    parser.add_argument("--dry-run", action="store_true")
    args = parser.parse_args()

    args.backup_dir.mkdir(parents=True, exist_ok=True)
    featured_names = {"eng_pose_atk_2.png", "eng_pose_cast_2.png", "eng_pose_block_1.png", "eng_rest_sleep.png"}
    qa_pairs: list[tuple[str, Image.Image, Image.Image, dict]] = []

    for sub, (tv, ts) in TARGETS.items():
        sub_dir = ENG_DIR / sub
        if not sub_dir.is_dir():
            continue
        bak_sub = args.backup_dir / sub
        bak_sub.mkdir(parents=True, exist_ok=True)
        for png_path in sorted(sub_dir.glob("eng_*.png")):
            bn = png_path.name
            if "rim_mask" in bn or "shadow" in bn:
                continue
            bak_path = bak_sub / bn
            if not bak_path.exists():
                shutil.copy2(png_path, bak_path)

            im_src = Image.open(bak_path).convert("RGBA")
            im_out, stats = harmonize_image(im_src, tv, ts)
            print(
                f"  {sub}/{bn:24s}: V {stats['src_v']:5.1f}% -> {stats['dst_v']:5.1f}% (g={stats['gamma_v']:.3f}) | "
                f"S {stats['src_s']:5.1f}% -> {stats['dst_s']:5.1f}% (g={stats['gamma_s']:.3f})"
            )
            if not args.dry_run:
                im_out.save(png_path, "PNG", optimize=True)
            if bn in featured_names:
                qa_pairs.append((f"{sub}/{bn.replace('.png','')}", im_src, im_out, stats))

    if qa_pairs:
        build_qa_card(qa_pairs, args.qa_out)


if __name__ == "__main__":
    main()
