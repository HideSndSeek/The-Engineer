#!/usr/bin/env python3
"""
Production pipeline for installing The Engineer's dedicated Vanilla-StS2-parity character poses
(Rest Site seated 3-state + shadow + firelight rim mask, 3-frame Death collapse, 3-4 frame Attack
cleave, Cast/Block/Hit/Victory, and Merchant idle) into godot_project/.

Guarantees:
1. Clean flood-fill chroma/white background matting with dark-plum edge decontamination (zero halo).
2. Unified 1024x1024 floor-anchored canonical RGBA canvas (floor/log baseline at y=1024, standing
   height = 800px matching EngineerVisualsAnimator.CanonicalPoseCanvasHeight = 864f -> 675px in
   Visuals local space = 100% 1:1 anatomical scale with the 15-part idle rig, zero vertical jump!).
3. Auto-derived painterly dry-brush seated shadow (`eng_rest_shadow.png`) and right-side campfire
   rim mask (`eng_rest_rim_mask.png`) aligned to the exact pixel grid of `eng_rest_seated.png`.
4. Valid Godot 4 `.png.import` generation so `scripts/build_pck.py` compiles crisp GST2 `.ctex`
   textures into `TheEngineer.pck` automatically without requiring the Godot GUI.
5. Renders a visual QA alignment contact sheet showing floor line (y=1024), crown line (y=224),
   and center axis (x=512) across all installed poses.

Usage:
  python3 scripts/install_character_poses.py --self-test
  python3 scripts/install_character_poses.py --input-dir /path/to/raw_poses --qa-out /path/to/qa.png
"""
from __future__ import annotations

import argparse
import hashlib
import os
import tempfile
from collections import deque
from typing import Dict, Tuple

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
GPROJ = os.path.join(ROOT, "godot_project")

CANVAS_SIZE = 1024
# Target height (in canonical 1024px canvas) for each pose slot so head & body scale stay 100% locked
# with standing height = 800px (maps via CanonicalPoseCanvasHeight=864f -> 675px in Visuals local space).
POSE_SPECS: Dict[str, Tuple[str, int]] = {
    # Rest Site dedicated curled-up catgirl campfire poses (lower compact silhouette beside the fire, keeping 1:1 head scale!)
    "eng_rest_seated.png": ("images/characters/engineer/rest_site/eng_rest_seated.png", 540),
    "eng_rest_sleep.png": ("images/characters/engineer/rest_site/eng_rest_sleep.png", 350),
    "eng_rest_poke.png": ("images/characters/engineer/rest_site/eng_rest_poke.png", 570),
    # 3-frame Death collapse (gradually drops height while preserving head/body scale!)
    "eng_pose_death_1.png": ("images/characters/engineer/poses/eng_pose_death_1.png", 610),
    "eng_pose_death_2.png": ("images/characters/engineer/poses/eng_pose_death_2.png", 470),
    "eng_pose_death_3.png": ("images/characters/engineer/poses/eng_pose_death_3.png", 330),
    # 3-4 frame Attack heavy wrench cleave
    "eng_pose_atk_1.png": ("images/characters/engineer/poses/eng_pose_atk_1.png", 820),
    "eng_pose_atk_2.png": ("images/characters/engineer/poses/eng_pose_atk_2.png", 830),
    "eng_pose_atk_3.png": ("images/characters/engineer/poses/eng_pose_atk_3.png", 780),
    "eng_pose_atk_4.png": ("images/characters/engineer/poses/eng_pose_atk_4.png", 800),
    # Combat actions
    "eng_pose_cast_1.png": ("images/characters/engineer/poses/eng_pose_cast_1.png", 800),
    "eng_pose_cast_2.png": ("images/characters/engineer/poses/eng_pose_cast_2.png", 820),
    "eng_pose_block_1.png": ("images/characters/engineer/poses/eng_pose_block_1.png", 770),
    "eng_pose_hit_1.png": ("images/characters/engineer/poses/eng_pose_hit_1.png", 785),
    "eng_pose_victory_1.png": ("images/characters/engineer/poses/eng_pose_victory_1.png", 830),
    # Merchant idle
    "eng_merchant_idle.png": ("images/characters/engineer/merchant/eng_merchant_idle.png", 800),
}


def matte_background(im: Image.Image, tol: float = 34.0) -> Image.Image:
    """
    Removes solid corner background (white / light gray / magenta chroma) via edge-seeded
    flood-fill + soft anti-aliased edge feathering + dark-plum fringe decontamination.
    If the image already has meaningful transparency (>5% alpha==0), preserves existing alpha.
    """
    rgba = im.convert("RGBA")
    arr = np.array(rgba, dtype=np.float32)
    h, w, _ = arr.shape
    if (arr[:, :, 3] < 10).mean() > 0.05:
        return rgba

    # Sample background color from all 4 corners (3x3 median)
    corners = np.concatenate([
        arr[0:3, 0:3, :3].reshape(-1, 3),
        arr[0:3, w - 3:w, :3].reshape(-1, 3),
        arr[h - 3:h, 0:3, :3].reshape(-1, 3),
        arr[h - 3:h, w - 3:w, :3].reshape(-1, 3),
    ], axis=0)
    bg = np.median(corners, axis=0)
    dist = np.sqrt(np.sum((arr[:, :, :3] - bg) ** 2, axis=-1))

    visited = np.zeros((h, w), dtype=bool)
    q = deque()
    for x in range(w):
        for y in (0, h - 1):
            if dist[y, x] <= tol and not visited[y, x]:
                visited[y, x] = True
                q.append((y, x))
    for y in range(h):
        for x in (0, w - 1):
            if dist[y, x] <= tol and not visited[y, x]:
                visited[y, x] = True
                q.append((y, x))

    while q:
        cy, cx = q.popleft()
        for ny, nx in ((cy - 1, cx), (cy + 1, cx), (cy, cx - 1), (cy, cx + 1)):
            if 0 <= ny < h and 0 <= nx < w and not visited[ny, nx] and dist[ny, nx] <= tol:
                visited[ny, nx] = True
                q.append((ny, nx))

    alpha = np.where(visited, 0.0, 255.0).astype(np.float32)

    # Soft feather 1px fringe right next to removed background and pull RGB away from bg color
    bg_dilated = np.array(Image.fromarray(visited.astype(np.uint8) * 255).filter(ImageFilter.MaxFilter(3))) > 0
    fringe = bg_dilated & (~visited) & (dist < tol * 2.0)
    if fringe.any():
        t = np.clip((dist[fringe] - tol * 0.7) / (tol * 1.3), 0.0, 1.0)
        alpha[fringe] = t * 255.0
        # Decontaminate white/chroma halo toward dark-plum ink (#221430)
        fg_rgb = arr[fringe, :3]
        ink = np.array([34.0, 20.0, 48.0], dtype=np.float32)
        arr[fringe, :3] = fg_rgb * t[:, None] + ink * (1.0 - t[:, None])

    arr[:, :, 3] = np.clip(alpha, 0.0, 255.0)
    return Image.fromarray(arr.astype(np.uint8))


def normalize_to_canonical_canvas(im: Image.Image, target_height_px: int, margin_x: int = 24, margin_top: int = 16) -> Image.Image:
    """
    Crops to non-transparent bounding box and places bottom-center anchored on a 1024x1024 RGBA
    canvas with floor contact baseline at y=1024 (bottom edge) and consistent anatomical height.
    """
    arr = np.array(im.convert("RGBA"))
    ys, xs = np.where(arr[:, :, 3] > 18)
    if len(xs) == 0:
        return Image.new("RGBA", (CANVAS_SIZE, CANVAS_SIZE), (0, 0, 0, 0))
    crop = im.crop((int(xs.min()), int(ys.min()), int(xs.max()) + 1, int(ys.max()) + 1))
    cw, ch = crop.size

    max_w = CANVAS_SIZE - margin_x * 2
    max_h = min(target_height_px, CANVAS_SIZE - margin_top)
    scale = min(max_h / float(ch), max_w / float(cw))
    nw = max(1, int(round(cw * scale)))
    nh = max(1, int(round(ch * scale)))
    resized = crop.resize((nw, nh), Image.LANCZOS)

    canvas = Image.new("RGBA", (CANVAS_SIZE, CANVAS_SIZE), (0, 0, 0, 0))
    x0 = (CANVAS_SIZE - nw) // 2
    y0 = CANVAS_SIZE - nh  # Exact floor contact line at y = 1024!
    canvas.alpha_composite(resized, (x0, y0))
    return canvas


def derive_rest_site_shadow_and_rim(seated_canvas: Image.Image) -> Tuple[Image.Image, Image.Image]:
    """
    Auto-derives:
    - eng_rest_shadow.png: Painterly dry-brush dark-plum grounded seated shadow beneath seat/boots.
    - eng_rest_rim_mask.png: Warm right-facing silhouette rim mask aligned 1:1 with eng_rest_seated.png.
    """
    arr = np.array(seated_canvas.convert("RGBA"), dtype=np.float32)
    alpha = arr[:, :, 3] / 255.0
    ys, xs = np.where(alpha > 0.15)

    # 1. Grounded curled-up oval contact shadow beneath catgirl, cloak & wrench
    shadow = np.zeros((CANVAS_SIZE, CANVAS_SIZE, 4), dtype=np.float32)
    if len(xs) > 0:
        cx = float(np.mean(xs))
        rx = max(165.0, (float(xs.max() - xs.min()) * 0.54))
        cy = CANVAS_SIZE - 24.0
        ry = 44.0
        yy, xx = np.mgrid[0:CANVAS_SIZE, 0:CANVAS_SIZE].astype(np.float32)
        d = np.sqrt(((xx - cx) / rx) ** 2 + ((yy - cy) / ry) ** 2)
        # Organic dry-brush edge ripple
        ang = np.arctan2(yy - cy, xx - cx)
        wobble = 0.05 * np.sin(ang * 7.0) + 0.03 * np.cos(ang * 13.0)
        mask = np.clip(1.0 - np.clip((d - 0.55 + wobble) / 0.45, 0.0, 1.0), 0.0, 1.0) ** 1.6
        shadow[:, :, 0] = 24.0
        shadow[:, :, 1] = 14.0
        shadow[:, :, 2] = 36.0
        shadow[:, :, 3] = mask * 185.0
    shadow_im = Image.fromarray(shadow.astype(np.uint8))

    # 2. Right-side warm firelight rim silhouette mask (erosion shifted left reveals right-facing edge!)
    shift_px = 14
    shifted = np.zeros_like(alpha)
    shifted[:, shift_px:] = alpha[:, :-shift_px]
    # Edge where current pixel is inside character but pixel 14px to the right is outside -> right rim!
    right_outer = np.zeros_like(alpha)
    right_outer[:, :-shift_px] = alpha[:, shift_px:]
    rim_edge = np.clip(alpha * (1.0 - right_outer), 0.0, 1.0)
    # Softly blur rim and mask strictly inside character alpha
    rim_blur = np.array(Image.fromarray((rim_edge * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(radius=4.5)), dtype=np.float32) / 255.0
    rim_final = np.clip(rim_blur * 1.45, 0.0, 1.0) * alpha
    rim_rgba = np.zeros((CANVAS_SIZE, CANVAS_SIZE, 4), dtype=np.float32)
    rim_rgba[:, :, 0] = 255.0
    rim_rgba[:, :, 1] = 215.0
    rim_rgba[:, :, 2] = 145.0
    rim_rgba[:, :, 3] = rim_final * 255.0
    rim_im = Image.fromarray(rim_rgba.astype(np.uint8))
    return shadow_im, rim_im


def ensure_godot_import(rel_png_path: str) -> None:
    """Writes a Godot 4 Texture2D .import file matching scripts/build_pck.py's GST2 packer contract."""
    abs_png = os.path.join(GPROJ, rel_png_path)
    imp_path = abs_png + ".import"
    if os.path.exists(imp_path):
        return
    base = os.path.basename(rel_png_path)
    h = hashlib.md5(f"res://{rel_png_path}".encode("utf-8")).hexdigest()
    uid_hex = hashlib.sha1(f"uid://{rel_png_path}".encode("utf-8")).hexdigest()[:12]
    dest_rel = f".godot/imported/{base}-{h}.ctex"
    os.makedirs(os.path.join(GPROJ, ".godot", "imported"), exist_ok=True)
    content = f"""[remap]

importer="texture"
type="CompressedTexture2D"
uid="uid://eng{uid_hex}"
path="res://{dest_rel}"
metadata={{
"vram_texture": false
}}

[deps]

source_file="res://{rel_png_path}"
dest_files=["res://{dest_rel}"]

[params]

compress/mode=0
compress/high_quality=false
compress/lossy_quality=0.7
compress/hdr_compression=1
compress/normal_map=0
compress/channel_pack=0
mipmaps/generate=true
mipmaps/limit=-1
roughness/mode=0
roughness/src_normal=""
process/fix_alpha_border=true
process/premult_alpha=false
process/normal_map_invert_y=false
process/hdr_as_srgb=false
process/hdr_clamp_exposure=false
process/size_limit=0
detect_3d/compress_to=0
"""
    with open(imp_path, "w", encoding="utf-8") as f:
        f.write(content)


def render_qa_sheet(installed: Dict[str, Image.Image], qa_out: str) -> None:
    if not installed:
        return
    names = sorted(installed.keys())
    cols = min(4, len(names))
    rows = (len(names) + cols - 1) // cols
    cell = 280
    sheet = Image.new("RGBA", (cols * cell + 40, rows * cell + 50), (28, 20, 40, 255))
    draw = ImageDraw.Draw(sheet)
    for idx, name in enumerate(names):
        r, c = divmod(idx, cols)
        x0, y0 = 20 + c * cell, 20 + r * cell
        draw.rectangle([x0 + 4, y0 + 4, x0 + cell - 4, y0 + cell - 4], fill=(44, 34, 60, 255), outline=(120, 90, 160, 255))
        # Draw reference floor line (y=1024), standing crown line (y=224 -> 224/1024), center axis (x=512)
        thumb_sz = cell - 36
        tx, ty = x0 + 18, y0 + 10
        thumb = installed[name].resize((thumb_sz, thumb_sz), Image.LANCZOS)
        sheet.alpha_composite(thumb, (tx, ty))
        crown_y = ty + int(round(thumb_sz * (224.0 / CANVAS_SIZE)))
        floor_y = ty + thumb_sz
        mid_x = tx + thumb_sz // 2
        draw.line([(tx, crown_y), (tx + thumb_sz, crown_y)], fill=(255, 210, 120, 140), width=1)
        draw.line([(tx, floor_y), (tx + thumb_sz, floor_y)], fill=(255, 110, 180, 200), width=2)
        draw.line([(mid_x, ty), (mid_x, floor_y)], fill=(180, 150, 220, 90), width=1)
        draw.text((x0 + 12, y0 + cell - 24), name, fill=(245, 235, 255, 255))
    os.makedirs(os.path.dirname(os.path.abspath(qa_out)), exist_ok=True)
    sheet.save(qa_out)


def run_self_test() -> None:
    with tempfile.TemporaryDirectory() as td:
        # Create a synthetic white-background character silhouette
        im = Image.new("RGBA", (600, 800), (255, 255, 255, 255))
        d = ImageDraw.Draw(im)
        d.ellipse([180, 80, 420, 320], fill=(180, 140, 210, 255), outline=(34, 20, 48, 255), width=6)
        d.rectangle([210, 310, 390, 740], fill=(90, 55, 130, 255), outline=(34, 20, 48, 255), width=6)
        matted = matte_background(im)
        assert matted.getpixel((5, 5))[3] == 0, "Corner background was not removed"
        assert matted.getpixel((300, 200))[3] == 255, "Subject interior was wrongly removed"
        canon = normalize_to_canonical_canvas(matted, 660)
        assert canon.size == (CANVAS_SIZE, CANVAS_SIZE)
        arr = np.array(canon)
        ys = np.where(arr[:, :, 3] > 20)[0]
        assert ys.max() == CANVAS_SIZE - 1, f"Expected bottom-anchored floor contact, got max y={ys.max()}"
        assert abs((ys.max() - ys.min() + 1) - 660) <= 3, f"Expected height ~660, got {ys.max() - ys.min() + 1}"
        sh, rim = derive_rest_site_shadow_and_rim(canon)
        assert sh.size == (CANVAS_SIZE, CANVAS_SIZE) and np.array(sh)[:, :, 3].max() > 100
        assert rim.size == (CANVAS_SIZE, CANVAS_SIZE) and np.array(rim)[:, :, 3].max() > 100
        qa_tmp = os.path.join(td, "qa.png")
        render_qa_sheet({"eng_rest_seated.png": canon, "eng_rest_shadow.png": sh, "eng_rest_rim_mask.png": rim}, qa_tmp)
        assert os.path.exists(qa_tmp)
    print("install_character_poses.py SELF-TEST PASSED 100%!")


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--input-dir", help="Directory containing raw pose PNGs named per POSE_SPECS")
    ap.add_argument("--qa-out", help="Optional path to save alignment QA sheet")
    ap.add_argument("--self-test", action="store_true", help="Run synthetic unit self-test without modifying repo")
    args = ap.parse_args()

    if args.self_test:
        run_self_test()
        return
    if not args.input_dir:
        raise SystemExit("Specify --input-dir or --self-test")

    installed: Dict[str, Image.Image] = {}
    for fname, (rel_dest, target_h) in POSE_SPECS.items():
        src = os.path.join(args.input_dir, fname)
        if not os.path.exists(src):
            continue
        raw = Image.open(src)
        matted = matte_background(raw)
        canon = normalize_to_canonical_canvas(matted, target_h)
        abs_dest = os.path.join(GPROJ, rel_dest)
        os.makedirs(os.path.dirname(abs_dest), exist_ok=True)
        canon.save(abs_dest)
        ensure_godot_import(rel_dest)
        installed[fname] = canon
        print(f"[INSTALLED] {rel_dest} (target_h={target_h}px on 1024x1024 floor-anchored canvas)")

        if fname == "eng_rest_seated.png":
            sh, rim = derive_rest_site_shadow_and_rim(canon)
            for d_name, d_im in (("eng_rest_shadow.png", sh), ("eng_rest_rim_mask.png", rim)):
                d_rel = f"images/characters/engineer/rest_site/{d_name}"
                d_im.save(os.path.join(GPROJ, d_rel))
                ensure_godot_import(d_rel)
                installed[d_name] = d_im
                print(f"[DERIVED]   {d_rel}")
        elif fname in ("eng_rest_sleep.png", "eng_rest_poke.png"):
            _, rim = derive_rest_site_shadow_and_rim(canon)
            rim_name = fname.replace(".png", "_rim_mask.png")
            d_rel = f"images/characters/engineer/rest_site/{rim_name}"
            rim.save(os.path.join(GPROJ, d_rel))
            ensure_godot_import(d_rel)
            installed[rim_name] = rim
            print(f"[DERIVED]   {d_rel}")

    if args.qa_out and installed:
        render_qa_sheet(installed, args.qa_out)
        print(f"[QA SHEET]  {args.qa_out}")
    print(f"Done: {len(installed)} pose asset(s) installed. Run scripts/build_pck.py next!")


if __name__ == "__main__":
    main()
