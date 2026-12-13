#!/usr/bin/env python3
"""
Generates The Engineer's hero sprites, character select backdrop, UI icons,
5-layer rotating energy orb, 9 relics (+ outlines), 3 potions (+ outlines),
24 power icons, and 2 full-art Ancient card illustrations (606x852).
Uses rsvg-convert (librsvg/Cairo) + Pillow/NumPy painterly post-processing +
our AI-painted Hero Engineer combat sprite.
"""
import math
import os
import subprocess
import tempfile
from collections import deque
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageEnhance, ImageOps

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
IMG_ROOT = os.path.join(ROOT, "godot_project", "images")
HERO_RAW = os.environ.get(
    "ENGINEER_HERO_RAW",
    os.path.join(ROOT, "assets_src", "engineer_combat_raw.jpg"),
)

# Shared SVG defs for rich dark-fantasy verdigris + brass metalwork
SVG_DEFS = """
<defs>
  <linearGradient id="brass" x1="0" y1="0" x2="1" y2="1">
    <stop offset="0%" stop-color="#f7d57c"/>
    <stop offset="35%" stop-color="#d49b38"/>
    <stop offset="75%" stop-color="#8c5a18"/>
    <stop offset="100%" stop-color="#4a2c0a"/>
  </linearGradient>
  <linearGradient id="brassH" x1="0" y1="0" x2="1" y2="0">
    <stop offset="0%" stop-color="#6e4410"/>
    <stop offset="30%" stop-color="#e8b84c"/>
    <stop offset="55%" stop-color="#fbe08c"/>
    <stop offset="100%" stop-color="#5c360c"/>
  </linearGradient>
  <linearGradient id="goldGlow" x1="0" y1="0" x2="1" y2="1">
    <stop offset="0%" stop-color="#fff4b8"/>
    <stop offset="40%" stop-color="#f2b830"/>
    <stop offset="100%" stop-color="#a8620c"/>
  </linearGradient>
  <linearGradient id="tealMetal" x1="0" y1="0" x2="1" y2="1">
    <stop offset="0%" stop-color="#5cd6c8"/>
    <stop offset="40%" stop-color="#268c80"/>
    <stop offset="80%" stop-color="#144d48"/>
    <stop offset="100%" stop-color="#0b2626"/>
  </linearGradient>
  <linearGradient id="iron" x1="0" y1="0" x2="1" y2="1">
    <stop offset="0%" stop-color="#8c9ba0"/>
    <stop offset="40%" stop-color="#4e5c63"/>
    <stop offset="85%" stop-color="#283238"/>
    <stop offset="100%" stop-color="#141a1e"/>
  </linearGradient>
  <linearGradient id="copper" x1="0" y1="0" x2="1" y2="1">
    <stop offset="0%" stop-color="#f0a875"/>
    <stop offset="45%" stop-color="#b86032"/>
    <stop offset="100%" stop-color="#54230e"/>
  </linearGradient>
  <radialGradient id="amberCore" cx="50%" cy="50%" r="50%">
    <stop offset="0%" stop-color="#fff8d6"/>
    <stop offset="35%" stop-color="#ffbe3b"/>
    <stop offset="70%" stop-color="#d96514" stop-opacity="0.85"/>
    <stop offset="100%" stop-color="#521600" stop-opacity="0"/>
  </radialGradient>
  <radialGradient id="tealCore" cx="50%" cy="50%" r="50%">
    <stop offset="0%" stop-color="#c4fff5"/>
    <stop offset="35%" stop-color="#2aebbe"/>
    <stop offset="72%" stop-color="#0d6b63" stop-opacity="0.75"/>
    <stop offset="100%" stop-color="#062124" stop-opacity="0"/>
  </radialGradient>
  <radialGradient id="darkBg" cx="50%" cy="45%" r="65%">
    <stop offset="0%" stop-color="#1f3b3c"/>
    <stop offset="60%" stop-color="#102124"/>
    <stop offset="100%" stop-color="#070e12"/>
  </radialGradient>
  <filter id="glow" x="-30%" y="-30%" width="160%" height="160%">
    <feGaussianBlur stdDeviation="4" result="b"/>
    <feMerge><feMergeNode in="b"/><feMergeNode in="SourceGraphic"/></feMerge>
  </filter>
  <filter id="softGlow" x="-40%" y="-40%" width="180%" height="180%">
    <feGaussianBlur stdDeviation="9" result="b"/>
    <feMerge><feMergeNode in="b"/><feMergeNode in="SourceGraphic"/></feMerge>
  </filter>
  <filter id="inkShadow" x="-15%" y="-15%" width="130%" height="130%">
    <feDropShadow dx="0" dy="3" stdDeviation="3" flood-color="#04080a" flood-opacity="0.8"/>
  </filter>
</defs>
"""

def gear_path(cx, cy, r_out, r_in, teeth, r_hole=0, rot=0.0):
    pts = []
    step = 2 * math.pi / teeth
    for i in range(teeth):
        a0 = rot + i * step
        a1 = a0 + step * 0.18
        a2 = a0 + step * 0.32
        a3 = a0 + step * 0.68
        a4 = a0 + step * 0.82
        pts.append((cx + r_in * math.cos(a0), cy + r_in * math.sin(a0)))
        pts.append((cx + r_out * math.cos(a1), cy + r_out * math.sin(a1)))
        pts.append((cx + r_out * math.cos(a2), cy + r_out * math.sin(a2)))
        pts.append((cx + r_in * math.cos(a3), cy + r_in * math.sin(a3)))
        pts.append((cx + r_in * math.cos(a4), cy + r_in * math.sin(a4)))
    d = "M " + " L ".join(f"{x:.1f},{y:.1f}" for x, y in pts) + " Z"
    if r_hole > 0:
        d += f" M {cx+r_hole:.1f},{cy:.1f} A {r_hole:.1f},{r_hole:.1f} 0 1,0 {cx-r_hole:.1f},{cy:.1f} A {r_hole:.1f},{r_hole:.1f} 0 1,0 {cx+r_hole:.1f},{cy:.1f} Z"
    return d

def render_svg(svg_str, width, height, out_path=None):
    with tempfile.NamedTemporaryFile("w", suffix=".svg", delete=False, encoding="utf-8") as f:
        f.write(svg_str)
        svg_path = f.name
    png_path = out_path if out_path else svg_path + ".png"
    os.makedirs(os.path.dirname(png_path), exist_ok=True)
    subprocess.run(["rsvg-convert", "-w", str(width), "-h", str(height), "-o", png_path, svg_path], check=True)
    os.unlink(svg_path)
    if out_path is None:
        img = Image.open(png_path).convert("RGBA")
        os.unlink(png_path)
        return img
    return Image.open(png_path).convert("RGBA")

def apply_painterly_finish(img, grain=9.0, vignette=0.28):
    """Adds subtle painterly canvas grain & atmospheric dark-fantasy vignette."""
    arr = np.array(img.convert("RGBA"), dtype=np.float32)
    h, w, _ = arr.shape
    rng = np.random.default_rng(abs(hash((w, h, int(arr[h//2, w//2, 0])))) % (2**31))
    noise = rng.normal(0, grain, (h // 2 + 1, w // 2 + 1, 1))
    noise_img = Image.fromarray(np.clip(noise[:, :, 0] + 128, 0, 255).astype(np.uint8)).resize((w, h), Image.BILINEAR)
    n_arr = (np.array(noise_img, dtype=np.float32) - 128.0)[:, :, None]
    arr[:, :, :3] = np.clip(arr[:, :, :3] + n_arr, 0, 255)
    if vignette > 0:
        yy, xx = np.mgrid[0:h, 0:w]
        nx = (xx - w * 0.5) / (w * 0.5)
        ny = (yy - h * 0.5) / (h * 0.5)
        dist = np.sqrt(nx * nx + ny * ny)
        vig = np.clip(1.0 - vignette * np.maximum(0.0, dist - 0.55) ** 1.6, 0.35, 1.0)
        arr[:, :, :3] *= vig[:, :, None]
    return Image.fromarray(arr.astype(np.uint8), "RGBA")

def make_outline_from_rgba(img, color=(255, 255, 255), thickness=4):
    """Creates a clean white glow/outline silhouette PNG for StS2 relics/potions/icons."""
    alpha = img.split()[3]
    dilated = alpha.filter(ImageFilter.MaxFilter(thickness * 2 + 1))
    soft = dilated.filter(ImageFilter.GaussianBlur(1.5))
    out = Image.new("RGBA", img.size, (*color, 0))
    out.putalpha(soft)
    return out

def cutout_hero_sprite():
    """Cleanly removes pure white background from AI-painted Engineer combat sprite."""
    print("[ART] Cutting out Hero Engineer combat sprite...")
    img = Image.open(HERO_RAW).convert("RGBA")
    arr = np.array(img, dtype=np.int32)
    h, w, _ = arr.shape

    # Flood-fill from image edges through near-white pixels (preserving interior white eyes/steam carefully)
    is_bg_cand = (arr[:, :, 0] > 236) & (arr[:, :, 1] > 236) & (arr[:, :, 2] > 236)
    visited = np.zeros((h, w), dtype=bool)
    q = deque()
    for x in range(w):
        for y in (0, h - 1):
            if is_bg_cand[y, x] and not visited[y, x]:
                visited[y, x] = True
                q.append((y, x))
    for y in range(h):
        for x in (0, w - 1):
            if is_bg_cand[y, x] and not visited[y, x]:
                visited[y, x] = True
                q.append((y, x))
    while q:
        cy, cx = q.popleft()
        for ny, nx in ((cy-1, cx), (cy+1, cx), (cy, cx-1), (cy, cx+1)):
            if 0 <= ny < h and 0 <= nx < w and not visited[ny, nx] and is_bg_cand[ny, nx]:
                visited[ny, nx] = True
                q.append((ny, nx))

    # Also clear closed white holes inside wrench handle / between legs using stricter threshold (>246)
    # Only for regions whose border neighbors dark ink and have very high pure whiteness
    arr_u8 = np.array(img, dtype=np.uint8)
    alpha = np.where(visited, 0, 255).astype(np.uint8)

    # Anti-alias fringe: pixels adjacent to background that are very light become semi-transparent
    bg_mask = Image.fromarray(np.where(visited, 255, 0).astype(np.uint8))
    near_bg = np.array(bg_mask.filter(ImageFilter.MaxFilter(5))) > 0
    lum = (0.299 * arr[:, :, 0] + 0.587 * arr[:, :, 1] + 0.114 * arr[:, :, 2])
    fringe = near_bg & (~visited) & (lum > 205)
    alpha[fringe] = np.clip((245 - lum[fringe]) * 6.0, 0, 255).astype(np.uint8)

    # Remove tiny inner white holes between legs/arms (bright > 248 and low saturation)
    sat = arr[:, :, :3].max(axis=2) - arr[:, :, :3].min(axis=2)
    pure_white = (lum > 248) & (sat < 8)
    # Protect tiny specular dots by only removing connected components > 180 px
    pw_vis = visited.copy()
    for y in range(0, h, 2):
        for x in range(0, w, 2):
            if pure_white[y, x] and not pw_vis[y, x]:
                comp = []
                cq = deque([(y, x)])
                pw_vis[y, x] = True
                while cq:
                    ry, rx = cq.popleft()
                    comp.append((ry, rx))
                    for ny, nx in ((ry-1, rx), (ry+1, rx), (ry, rx-1), (ry, rx+1)):
                        if 0 <= ny < h and 0 <= nx < w and not pw_vis[ny, nx] and pure_white[ny, nx]:
                            pw_vis[ny, nx] = True
                            cq.append((ny, nx))
                if len(comp) > 150:
                    for ry, rx in comp:
                        alpha[ry, rx] = 0

    arr_u8[:, :, 3] = alpha
    cutout = Image.fromarray(arr_u8, "RGBA")

    # Crop tight around non-transparent pixels, then center on 768x768 grounded near bottom
    bbox = cutout.getbbox()
    cropped = cutout.crop(bbox)
    cw, ch = cropped.size
    target = 700
    scale = min(target / cw, target / ch)
    nw, nh = int(cw * scale), int(ch * scale)
    resized = cropped.resize((nw, nh), Image.LANCZOS)

    canvas = Image.new("RGBA", (768, 768), (0, 0, 0, 0))
    canvas.paste(resized, ((768 - nw) // 2, 768 - nh - 16), resized)

    out_combat = os.path.join(IMG_ROOT, "characters", "engineer", "engineer_combat.png")
    os.makedirs(os.path.dirname(out_combat), exist_ok=True)
    canvas.save(out_combat)
    print(f"  Saved {out_combat}")
    return canvas, cropped

def build_select_backdrop_and_portraits(hero_cropped):
    print("[ART] Building Character Select Backdrop & Portrait Icons...")
    # 1. Full 1920x1080 Spire Clockwork Underworks painted backdrop SVG
    g1 = gear_path(1480, 420, 440, 385, 20, 260, 0.1)
    g2 = gear_path(960, 170, 260, 222, 14, 145, 0.35)
    g3 = gear_path(1760, 860, 310, 268, 16, 170, 0.2)
    g4 = gear_path(420, 840, 280, 240, 14, 160, 0.5)
    g5 = gear_path(1220, 680, 180, 152, 12, 95, 0.15)
    svg = f"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1920 1080">
    {SVG_DEFS}
    <defs>
      <radialGradient id="bgAtmos" cx="68%" cy="48%" r="72%">
        <stop offset="0%" stop-color="#224c4a"/>
        <stop offset="38%" stop-color="#11292d"/>
        <stop offset="75%" stop-color="#09151a"/>
        <stop offset="100%" stop-color="#04080c"/>
      </radialGradient>
      <radialGradient id="forgeFloor" cx="72%" cy="98%" r="55%">
        <stop offset="0%" stop-color="#e87e24" stop-opacity="0.55"/>
        <stop offset="45%" stop-color="#8a3d10" stop-opacity="0.22"/>
        <stop offset="100%" stop-color="#000000" stop-opacity="0"/>
      </radialGradient>
      <radialGradient id="blueprintGlow" cx="62%" cy="62%" r="36%">
        <stop offset="0%" stop-color="#2aebbe" stop-opacity="0.32"/>
        <stop offset="60%" stop-color="#14736c" stop-opacity="0.1"/>
        <stop offset="100%" stop-color="#000000" stop-opacity="0"/>
      </radialGradient>
      <linearGradient id="shaft" x1="0" y1="0" x2="0.4" y2="1">
        <stop offset="0%" stop-color="#5cf2db" stop-opacity="0.14"/>
        <stop offset="100%" stop-color="#5cf2db" stop-opacity="0"/>
      </linearGradient>
    </defs>
    <rect width="1920" height="1080" fill="url(#bgAtmos)"/>
    <!-- Vaulted Spire stone arches -->
    <g opacity="0.45" fill="none" stroke="#0c1c20" stroke-width="26">
      <path d="M 100,1080 L 100,260 Q 100,40 420,40 L 1920,40"/>
      <path d="M 560,1080 L 560,220 Q 560,80 960,80 Q 1360,80 1360,220 L 1360,1080"/>
    </g>
    <!-- Monumental Spire Gears -->
    <g fill="#122b2d" stroke="#235452" stroke-width="5" opacity="0.65">
      <path d="{g4}" fill-rule="evenodd"/>
      <path d="{g2}" fill-rule="evenodd"/>
    </g>
    <g fill="#183536" stroke="#3b7a72" stroke-width="6" opacity="0.78">
      <path d="{g1}" fill-rule="evenodd"/>
      <circle cx="1480" cy="420" r="220" fill="none" stroke="#8c6228" stroke-width="10" stroke-dasharray="28 18" opacity="0.5"/>
    </g>
    <g fill="#261f18" stroke="#9e6d2b" stroke-width="5" opacity="0.75">
      <path d="{g3}" fill-rule="evenodd"/>
      <path d="{g5}" fill-rule="evenodd"/>
    </g>
    <!-- Diagonal Blueprint Grid Glow in Right-Center -->
    <g opacity="0.22" stroke="#3ff2d6" stroke-width="1.5" fill="none">
      <circle cx="1320" cy="520" r="340" stroke-dasharray="10 8"/>
      <circle cx="1320" cy="520" r="250"/>
      <line x1="940" y1="520" x2="1700" y2="520"/>
      <line x1="1320" y1="140" x2="1320" y2="900"/>
      <path d="M 1080,280 L 1560,760 M 1560,280 L 1080,760" stroke-dasharray="6 10"/>
    </g>
    <!-- Volumetric Light Shafts -->
    <polygon points="820,0 1160,0 1580,1080 1120,1080" fill="url(#shaft)"/>
    <polygon points="1280,0 1520,0 1880,1080 1560,1080" fill="url(#shaft)" opacity="0.7"/>
    <!-- Forge Floor & Catwalk -->
    <rect x="0" y="885" width="1920" height="195" fill="#091215"/>
    <rect x="0" y="882" width="1920" height="8" fill="#3a6662" opacity="0.6"/>
    <rect width="1920" height="1080" fill="url(#forgeFloor)"/>
    <rect width="1920" height="1080" fill="url(#blueprintGlow)"/>
    <!-- Floating warm embers -->
    <g filter="url(#glow)" fill="#ffd26e" opacity="0.85">
      <circle cx="1040" cy="780" r="4"/><circle cx="1180" cy="640" r="3"/>
      <circle cx="1590" cy="710" r="5"/><circle cx="1680" cy="490" r="3.5"/>
      <circle cx="1440" cy="290" r="3"/><circle cx="910" cy="510" r="2.5"/>
      <circle cx="1740" cy="650" r="4"/><circle cx="1110" cy="360" r="3"/>
    </g>
    <!-- Subtle left-side dark scrim for crisp UI text legibility -->
    <linearGradient id="leftScrim" x1="0" y1="0" x2="1" y2="0">
      <stop offset="0%" stop-color="#03070a" stop-opacity="0.78"/>
      <stop offset="38%" stop-color="#04090d" stop-opacity="0.45"/>
      <stop offset="62%" stop-color="#04090d" stop-opacity="0"/>
    </linearGradient>
    <rect width="1920" height="1080" fill="url(#leftScrim)"/>
    </svg>"""
    bg = render_svg(svg, 1920, 1080)

    # Composite our AI-painted Engineer hero seamlessly into right-center foreground
    hw, hh = hero_cropped.size
    target_h = 840
    scale = target_h / hh
    hero_big = hero_cropped.resize((int(hw * scale), target_h), Image.LANCZOS)

    # Subtle ground shadow beneath boots
    shadow = Image.new("RGBA", (1920, 1080), (0, 0, 0, 0))
    sd = ImageDraw.Draw(shadow)
    hx = 1290 - hero_big.width // 2
    hy = 965 - hero_big.height
    sd.ellipse([hx + 70, 915, hx + hero_big.width - 110, 985], fill=(3, 7, 9, 175))
    shadow = shadow.filter(ImageFilter.GaussianBlur(22))
    bg = Image.alpha_composite(bg, shadow)

    # Warm amber + teal rim aura behind hero
    aura = Image.new("RGBA", (1920, 1080), (0, 0, 0, 0))
    ad = ImageDraw.Draw(aura)
    ad.ellipse([hx + 40, hy + 60, hx + hero_big.width - 40, hy + hero_big.height - 40], fill=(42, 235, 190, 42))
    aura = aura.filter(ImageFilter.GaussianBlur(65))
    bg = Image.alpha_composite(bg, aura)

    # Slight contrast/saturation match on hero so he blends into the dark Spire lighting
    hero_graded = ImageEnhance.Brightness(hero_big).enhance(0.95)
    hero_graded = ImageEnhance.Contrast(hero_graded).enhance(1.06)
    bg.paste(hero_graded, (hx, hy), hero_graded)

    bg = apply_painterly_finish(bg, grain=6.0, vignette=0.22)
    out_bg = os.path.join(IMG_ROOT, "characters", "engineer", "engineer_select_bg.png")
    bg.save(out_bg)
    print(f"  Saved {out_bg}")

    # 2. Character Select Button Portrait (132x195) & Locked version
    # Crop bust/upper body of Hero Engineer nicely
    bw, bh = hero_cropped.size
    bust = hero_cropped.crop((int(bw * 0.16), int(bh * 0.01), int(bw * 0.88), int(bh * 0.68)))
    btn_bg = render_svg(f"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 132 195">
      {SVG_DEFS}
      <rect width="132" height="195" rx="14" fill="url(#darkBg)"/>
      <path d="{gear_path(95, 55, 62, 52, 10, 30, 0.2)}" fill="#1b4342" stroke="#3aa89a" stroke-width="2" fill-rule="evenodd" opacity="0.65"/>
      <circle cx="66" cy="95" r="72" fill="url(#tealCore)" opacity="0.28"/>
    </svg>""", 132, 195)
    bust_res = bust.resize((136, 148), Image.LANCZOS)
    btn_bg.paste(bust_res, (-2, 34), bust_res)
    # Clip cleanly to rounded card shape before drawing gold brass border
    mask = Image.new("L", (132, 195), 0)
    ImageDraw.Draw(mask).rounded_rectangle([3, 3, 129, 192], radius=12, fill=255)
    btn_bg.putalpha(mask)
    border = render_svg(f"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 132 195">
      {SVG_DEFS}
      <rect x="3" y="3" width="126" height="189" rx="12" fill="none" stroke="url(#brass)" stroke-width="5"/>
      <rect x="8" y="8" width="116" height="179" rx="9" fill="none" stroke="#183d3b" stroke-width="2"/>
    </svg>""", 132, 195)
    btn = Image.alpha_composite(btn_bg, border)
    out_btn = os.path.join(IMG_ROOT, "packed", "character_select", "char_select_engineer.png")
    os.makedirs(os.path.dirname(out_btn), exist_ok=True)
    btn.save(out_btn)

    # Locked version
    locked = ImageOps.grayscale(btn).convert("RGBA")
    locked = ImageEnhance.Brightness(locked).enhance(0.45)
    locked.putalpha(btn.split()[3])
    locked.save(os.path.join(IMG_ROOT, "packed", "character_select", "char_select_engineer_locked.png"))
    print("  Saved char_select_engineer.png & locked")

def build_ui_and_energy_orb():
    print("[ART] Building UI Icons, Energy Orb Layers, and Transition Mask...")
    # 1. Top Panel Character Crest Icon (128x128) + Outline
    g_outer = gear_path(64, 64, 54, 43, 10, 32, 0.15)
    icon_svg = f"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 128 128">
      {SVG_DEFS}
      <circle cx="64" cy="64" r="40" fill="url(#tealMetal)" stroke="#08181a" stroke-width="4"/>
      <path d="{g_outer}" fill="url(#brass)" stroke="#1a1208" stroke-width="3.5" fill-rule="evenodd" filter="url(#inkShadow)"/>
      <circle cx="64" cy="64" r="26" fill="url(#darkBg)" stroke="url(#brass)" stroke-width="3"/>
      <!-- Crossed Wrench Silhouette -->
      <g transform="translate(64,64) rotate(-42)">
        <rect x="-6" y="-12" width="12" height="36" rx="3" fill="url(#goldGlow)" stroke="#1a1208" stroke-width="2.5"/>
        <path d="M -14,-30 L -6,-30 L -6,-18 L 6,-18 L 6,-30 L 14,-30 L 16,-14 C 16,-6 10,-2 0,-2 C -10,-2 -16,-6 -16,-14 Z" fill="url(#goldGlow)" stroke="#1a1208" stroke-width="2.5"/>
        <circle cx="0" cy="24" r="8" fill="url(#goldGlow)" stroke="#1a1208" stroke-width="2.5"/>
        <circle cx="0" cy="24" r="3" fill="#13292a"/>
      </g>
      <circle cx="64" cy="64" r="6" fill="#2aebbe" filter="url(#glow)"/>
    </svg>"""
    icon = render_svg(icon_svg, 128, 128)
    os.makedirs(os.path.join(IMG_ROOT, "ui", "top_panel"), exist_ok=True)
    icon.save(os.path.join(IMG_ROOT, "ui", "top_panel", "character_icon_engineer.png"))
    make_outline_from_rgba(icon, (255, 255, 255), 3).save(os.path.join(IMG_ROOT, "ui", "top_panel", "character_icon_engineer_outline.png"))

    # 2. Map Marker (38x58)
    map_svg = f"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 76 116">
      {SVG_DEFS}
      <path d="M 38,110 C 38,110 8,66 8,40 A 30,30 0 1,1 68,40 C 68,66 38,110 38,110 Z" fill="url(#tealMetal)" stroke="#0d1e20" stroke-width="5"/>
      <path d="{gear_path(38, 40, 22, 16, 8, 8, 0.2)}" fill="url(#brass)" stroke="#1a1208" stroke-width="2.5" fill-rule="evenodd"/>
      <circle cx="38" cy="40" r="6" fill="#ffd86b"/>
    </svg>"""
    os.makedirs(os.path.join(IMG_ROOT, "packed", "map", "icons"), exist_ok=True)
    render_svg(map_svg, 38, 58, os.path.join(IMG_ROOT, "packed", "map", "icons", "map_marker_engineer.png"))

    # 3. Card Corner Energy Orb (128x128) & Inline Text Sprite Font Energy Icon (48x48)
    card_orb_svg = f"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 128 128">
      {SVG_DEFS}
      <path d="{gear_path(64, 64, 60, 50, 12, 0, 0.12)}" fill="url(#brass)" stroke="#1a1208" stroke-width="3.5"/>
      <circle cx="64" cy="64" r="45" fill="url(#tealMetal)" stroke="#241608" stroke-width="3"/>
      <circle cx="64" cy="64" r="36" fill="url(#tealCore)"/>
      <circle cx="64" cy="64" r="24" fill="url(#amberCore)" opacity="0.72"/>
      <circle cx="64" cy="64" r="44" fill="none" stroke="#f7d57c" stroke-width="2.5" stroke-dasharray="12 8" opacity="0.7"/>
    </svg>"""
    os.makedirs(os.path.join(IMG_ROOT, "packed", "common_ui", "card"), exist_ok=True)
    os.makedirs(os.path.join(IMG_ROOT, "packed", "sprite_fonts"), exist_ok=True)
    render_svg(card_orb_svg, 128, 128, os.path.join(IMG_ROOT, "packed", "common_ui", "card", "energy_engineer.png"))
    render_svg(card_orb_svg, 48, 48, os.path.join(IMG_ROOT, "packed", "sprite_fonts", "engineer_energy_icon.png"))

    # 4. 5-Layer Rotating Combat Energy Counter (256x256 each)
    orb_dir = os.path.join(IMG_ROOT, "ui", "combat", "energy_counters", "engineer")
    os.makedirs(orb_dir, exist_ok=True)
    # Layer 1: Deep verdigris furnace base
    render_svg(f"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256">
      {SVG_DEFS}
      <circle cx="128" cy="128" r="106" fill="url(#darkBg)" stroke="#0d2626" stroke-width="8"/>
      <circle cx="128" cy="128" r="98" fill="url(#tealCore)" opacity="0.82"/>
    </svg>""", 256, 256, os.path.join(orb_dir, "engineer_orb_layer_1.png"))
    # Layer 2 (Rotates): Pierced outer brass gear
    render_svg(f"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256">
      {SVG_DEFS}
      <path d="{gear_path(128, 128, 118, 98, 14, 72, 0.0)}" fill="url(#brass)" stroke="#1f1408" stroke-width="4" fill-rule="evenodd"/>
    </svg>""", 256, 256, os.path.join(orb_dir, "engineer_orb_layer_2.png"))
    # Layer 3 (Counter-rotates): Inner teal-gold spoke gear
    render_svg(f"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256">
      {SVG_DEFS}
      <path d="{gear_path(128, 128, 86, 72, 10, 44, 0.25)}" fill="url(#tealMetal)" stroke="#f5d073" stroke-width="3" fill-rule="evenodd" opacity="0.9"/>
      <g stroke="#f5d073" stroke-width="6" opacity="0.7">
        <line x1="128" y1="54" x2="128" y2="202"/><line x1="54" y1="128" x2="202" y2="128"/>
      </g>
    </svg>""", 256, 256, os.path.join(orb_dir, "engineer_orb_layer_3.png"))
    # Layer 4: Radiant warm amber pressure core + blueprint reticle
    render_svg(f"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256">
      {SVG_DEFS}
      <circle cx="128" cy="128" r="68" fill="url(#amberCore)" opacity="0.88"/>
      <circle cx="128" cy="128" r="56" fill="none" stroke="#85fff0" stroke-width="2.5" stroke-dasharray="10 7" opacity="0.75"/>
    </svg>""", 256, 256, os.path.join(orb_dir, "engineer_orb_layer_4.png"))
    # Layer 5: Riveted copper bezel ring
    rivets = "".join(
        f'<circle cx="{128 + 104*math.cos(i*math.pi/4):.1f}" cy="{128 + 104*math.sin(i*math.pi/4):.1f}" r="6.5" fill="url(#goldGlow)" stroke="#241608" stroke-width="2"/>'
        for i in range(8)
    )
    render_svg(f"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256">
      {SVG_DEFS}
      <circle cx="128" cy="128" r="104" fill="none" stroke="url(#copper)" stroke-width="14"/>
      <circle cx="128" cy="128" r="111" fill="none" stroke="#1c1108" stroke-width="3"/>
      <circle cx="128" cy="128" r="97" fill="none" stroke="#1c1108" stroke-width="3"/>
      {rivets}
    </svg>""", 256, 256, os.path.join(orb_dir, "engineer_orb_layer_5.png"))

    # 5. Transition wipe grayscale texture (512x512 gear burst radial gradient)
    yy, xx = np.mgrid[0:512, 0:512]
    dx = (xx - 256.0) / 256.0
    dy = (yy - 256.0) / 256.0
    r = np.sqrt(dx * dx + dy * dy)
    ang = np.arctan2(dy, dx)
    teeth = 0.08 * np.sin(ang * 12.0)
    val = np.clip((1.0 - (r + teeth) / 1.35) * 255.0, 0, 255).astype(np.uint8)
    os.makedirs(os.path.join(IMG_ROOT, "ui", "transitions"), exist_ok=True)
    Image.fromarray(val, "L").convert("RGBA").save(os.path.join(IMG_ROOT, "ui", "transitions", "engineer_transition.png"))
    print("  Saved UI icons, 5-layer Energy Orb, and transition mask.")

def build_relics():
    print("[ART] Building 9 Class & Ancient Relics (+ outlines)...")
    rdir = os.path.join(IMG_ROOT, "relics")
    odir = os.path.join(rdir, "outline")
    os.makedirs(odir, exist_ok=True)

    relic_svgs = {
        "pocket_wrench": f"""
          <g transform="translate(132,132) rotate(-38) scale(0.86)" filter="url(#inkShadow)">
            <rect x="-18" y="-22" width="36" height="106" rx="10" fill="url(#iron)" stroke="#10161a" stroke-width="6"/>
            <rect x="-11" y="6" width="22" height="58" rx="6" fill="url(#tealMetal)" stroke="#0c2624" stroke-width="3"/>
            <path d="M -38,-96 L -16,-96 L -16,-56 L 16,-56 L 16,-96 L 38,-96 L 44,-54 C 44,-26 24,-14 0,-14 C -24,-14 -44,-26 -44,-54 Z" fill="url(#brass)" stroke="#1a1208" stroke-width="6" stroke-linejoin="round"/>
            <rect x="-24" y="-36" width="48" height="14" rx="4" fill="url(#iron)" stroke="#10161a" stroke-width="4"/>
            <circle cx="0" cy="84" r="22" fill="url(#brass)" stroke="#1a1208" stroke-width="6"/>
            <circle cx="0" cy="84" r="9" fill="#0d1c1e"/>
          </g>""",
        "masterwork_wrench": f"""
          <circle cx="128" cy="128" r="95" fill="url(#amberCore)" opacity="0.48"/>
          <path d="{gear_path(128, 128, 92, 78, 12, 62, 0.2)}" fill="url(#tealMetal)" stroke="#f7d57c" stroke-width="3" fill-rule="evenodd" opacity="0.88"/>
          <g transform="translate(132,132) rotate(-38) scale(0.86)" filter="url(#inkShadow)">
            <rect x="-19" y="-22" width="38" height="108" rx="10" fill="url(#goldGlow)" stroke="#241505" stroke-width="6"/>
            <rect x="-11" y="2" width="22" height="62" rx="6" fill="url(#tealCore)" stroke="#0d3b38" stroke-width="3"/>
            <path d="M -40,-98 L -17,-98 L -17,-56 L 17,-56 L 17,-98 L 40,-98 L 46,-54 C 46,-24 25,-12 0,-12 C -25,-12 -46,-24 -46,-54 Z" fill="url(#goldGlow)" stroke="#241505" stroke-width="6" stroke-linejoin="round"/>
            <circle cx="0" cy="86" r="24" fill="url(#goldGlow)" stroke="#241505" stroke-width="6"/>
            <circle cx="0" cy="86" r="10" fill="#2aebbe" filter="url(#glow)"/>
          </g>""",
        "grease_can": f"""
          <g filter="url(#inkShadow)">
            <path d="M 140,86 L 204,42 L 210,50 L 154,102 Z" fill="url(#brassH)" stroke="#1a1208" stroke-width="5"/>
            <ellipse cx="212" cy="64" rx="7" ry="12" fill="#2aebbe" stroke="#0b2e2b" stroke-width="3"/>
            <path d="M 62,196 L 86,98 L 166,98 L 190,196 Z" fill="url(#copper)" stroke="#1c0d06" stroke-width="6"/>
            <ellipse cx="126" cy="196" rx="64" ry="16" fill="url(#brass)" stroke="#1a1208" stroke-width="6"/>
            <rect x="96" y="76" width="60" height="24" rx="6" fill="url(#brass)" stroke="#1a1208" stroke-width="5"/>
            <path d="M 76,120 C 32,120 32,182 72,182" fill="none" stroke="url(#brass)" stroke-width="14" stroke-linecap="round"/>
            <circle cx="126" cy="146" r="18" fill="url(#darkBg)" stroke="#f7d57c" stroke-width="4"/>
            <path d="M 126,134 C 134,145 135,155 126,158 C 117,155 118,145 126,134 Z" fill="#ffd25e"/>
          </g>""",
        "tension_spring": f"""
          <circle cx="128" cy="128" r="92" fill="url(#amberCore)" opacity="0.35"/>
          <g fill="none" stroke-linecap="round" filter="url(#inkShadow)">
            <path d="M 128,128 C 128,112 146,112 146,128 C 146,154 106,154 106,126 C 106,90 166,90 166,130 C 166,178 86,178 86,124 C 86,66 190,66 190,132 C 190,204 62,204 62,122 C 62,48 168,36 206,82" stroke="#180e04" stroke-width="24"/>
            <path d="M 128,128 C 128,112 146,112 146,128 C 146,154 106,154 106,126 C 106,90 166,90 166,130 C 166,178 86,178 86,124 C 86,66 190,66 190,132 C 190,204 62,204 62,122 C 62,48 168,36 206,82" stroke="url(#brass)" stroke-width="14"/>
            <path d="M 128,128 C 128,112 146,112 146,128 C 146,154 106,154 106,126 C 106,90 166,90 166,130 C 166,178 86,178 86,124 C 86,66 190,66 190,132" stroke="#fff0a6" stroke-width="4" opacity="0.8"/>
          </g>
          <circle cx="128" cy="128" r="14" fill="url(#tealMetal)" stroke="#12282a" stroke-width="4"/>""",
        "blueprint_tube": f"""
          <g transform="translate(128,128) rotate(-32)" filter="url(#inkShadow)">
            <rect x="-36" y="-88" width="72" height="44" rx="8" fill="#186066" stroke="#80fff0" stroke-width="3.5"/>
            <line x1="-22" y1="-76" x2="22" y2="-76" stroke="#80fff0" stroke-width="2.5"/>
            <line x1="-22" y1="-64" x2="10" y2="-64" stroke="#80fff0" stroke-width="2.5"/>
            <circle cx="14" cy="-62" r="9" fill="none" stroke="#80fff0" stroke-width="2.5"/>
            <rect x="-42" y="-52" width="84" height="142" rx="16" fill="url(#tealMetal)" stroke="#0c1c1e" stroke-width="6"/>
            <rect x="-45" y="-20" width="90" height="22" rx="5" fill="url(#brass)" stroke="#1a1208" stroke-width="4"/>
            <rect x="-45" y="42" width="90" height="22" rx="5" fill="url(#brass)" stroke="#1a1208" stroke-width="4"/>
            <rect x="-12" y="-24" width="24" height="30" rx="4" fill="url(#copper)" stroke="#1a1208" stroke-width="3.5"/>
          </g>""",
        "pressure_valve": f"""
          <g filter="url(#inkShadow)">
            <rect x="112" y="158" width="32" height="52" rx="6" fill="url(#copper)" stroke="#1a1008" stroke-width="5"/>
            <circle cx="128" cy="112" r="68" fill="url(#brass)" stroke="#1a1208" stroke-width="6"/>
            <circle cx="128" cy="112" r="52" fill="#f2ead3" stroke="#362410" stroke-width="4"/>
            <path d="M 88,128 A 42,42 0 1,1 168,128" fill="none" stroke="#243a3c" stroke-width="6" stroke-dasharray="6 7"/>
            <path d="M 152,82 A 42,42 0 0,1 168,126" fill="none" stroke="#d93829" stroke-width="8"/>
            <line x1="128" y1="112" x2="160" y2="86" stroke="#c92418" stroke-width="7" stroke-linecap="round"/>
            <circle cx="128" cy="112" r="10" fill="url(#iron)" stroke="#111" stroke-width="3"/>
            <rect x="76" y="182" width="104" height="20" rx="8" fill="#c93628" stroke="#290c08" stroke-width="5"/>
          </g>""",
        "anvil_stamp": f"""
          <g filter="url(#inkShadow)">
            <path d="M 38,108 L 218,108 L 196,144 L 166,144 L 180,192 L 76,192 L 90,144 L 60,144 Z" fill="url(#iron)" stroke="#0e1418" stroke-width="6"/>
            <rect x="64" y="186" width="128" height="22" rx="6" fill="url(#iron)" stroke="#0e1418" stroke-width="6"/>
            <rect x="96" y="42" width="64" height="66" rx="8" fill="url(#brass)" stroke="#1a1208" stroke-width="6"/>
            <path d="{gear_path(128, 75, 22, 16, 8, 7, 0.1)}" fill="#2aebbe" stroke="#0c2d2b" stroke-width="2.5" fill-rule="evenodd" filter="url(#glow)"/>
          </g>""",
        "clockwork_escapement": f"""
          <g filter="url(#inkShadow)">
            <path d="{gear_path(128, 140, 74, 54, 11, 34, 0.15)}" fill="url(#brass)" stroke="#1c1206" stroke-width="5.5" fill-rule="evenodd"/>
            <circle cx="128" cy="140" r="18" fill="url(#tealMetal)" stroke="#122626" stroke-width="4"/>
            <path d="M 68,78 C 90,46 166,46 188,78 L 172,94 C 154,70 102,70 84,94 Z" fill="url(#iron)" stroke="#0e1418" stroke-width="5.5"/>
            <circle cx="128" cy="60" r="14" fill="url(#goldGlow)" stroke="#1c1206" stroke-width="4.5"/>
            <circle cx="128" cy="60" r="5" fill="#2aebbe"/>
          </g>""",
        "salvage_magnet": f"""
          <g filter="url(#inkShadow)">
            <path d="M 70,54 L 70,138 A 58,58 0 0,0 186,138 L 186,54 L 154,54 L 154,138 A 26,26 0 0,1 102,138 L 102,54 Z" fill="url(#copper)" stroke="#1c0e06" stroke-width="6"/>
            <rect x="66" y="48" width="40" height="34" rx="4" fill="url(#iron)" stroke="#0e1418" stroke-width="5"/>
            <rect x="150" y="48" width="40" height="34" rx="4" fill="url(#iron)" stroke="#0e1418" stroke-width="5"/>
            <path d="M 106,62 L 122,48 L 134,68 L 150,56" fill="none" stroke="#62ffea" stroke-width="6" stroke-linecap="round" filter="url(#glow)"/>
            <path d="{gear_path(128, 108, 18, 13, 6, 5, 0.3)}" fill="url(#brass)" stroke="#1a1208" stroke-width="2.5" fill-rule="evenodd"/>
          </g>""",
    }
    for name, body in relic_svgs.items():
        svg = f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256">{SVG_DEFS}{body}</svg>'
        img = render_svg(svg, 256, 256)
        img.save(os.path.join(rdir, f"{name}.png"))
        make_outline_from_rgba(img, (255, 255, 255), 4).save(os.path.join(odir, f"{name}.png"))
    print("  Saved 9 relics + 9 outlines.")

def build_potions():
    print("[ART] Building 3 Class Potions (+ outlines)...")
    pdir = os.path.join(IMG_ROOT, "potions")
    odir = os.path.join(pdir, "outline")
    os.makedirs(odir, exist_ok=True)
    potions = {
        "torque_oil": ("#ffbe3b", "#c96a0e", "#fff2a8", "M 54,36 L 74,36 L 74,52 C 94,60 104,78 100,98 C 96,116 80,122 64,122 C 48,122 32,116 28,98 C 24,78 34,60 54,52 Z"),
        "tinkers_flask": ("#2aebbe", "#0e756b", "#b8fff2", "M 54,34 L 74,34 L 74,50 L 98,84 L 84,120 L 44,120 L 30,84 L 54,50 Z"),
        "liquid_brass": ("#f7d57c", "#9c6214", "#fff7cc", "M 56,30 L 72,30 L 76,56 C 94,76 96,104 82,118 C 72,124 56,124 46,118 C 32,104 34,76 52,56 Z"),
    }
    for name, (c1, c2, c3, bottle) in potions.items():
        svg = f"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 128 128">
          {SVG_DEFS}
          <defs>
            <linearGradient id="liq" x1="0" y1="0" x2="1" y2="1">
              <stop offset="0%" stop-color="{c3}"/><stop offset="45%" stop-color="{c1}"/><stop offset="100%" stop-color="{c2}"/>
            </linearGradient>
          </defs>
          <g filter="url(#inkShadow)">
            <rect x="52" y="16" width="24" height="18" rx="4" fill="url(#brass)" stroke="#1a1208" stroke-width="4"/>
            <path d="{bottle}" fill="url(#liq)" stroke="#101a1e" stroke-width="5.5"/>
            <path d="M 46,72 Q 52,60 58,76" fill="none" stroke="#ffffff" stroke-width="5" stroke-linecap="round" opacity="0.65"/>
            <circle cx="72" cy="96" r="5" fill="{c3}" opacity="0.8"/>
            <circle cx="56" cy="104" r="3.5" fill="{c3}" opacity="0.7"/>
          </g>
        </svg>"""
        img = render_svg(svg, 80, 80)
        img.save(os.path.join(pdir, f"{name}.png"))
        make_outline_from_rgba(img, (255, 255, 255), 2).save(os.path.join(odir, f"{name}.png"))
    print("  Saved 3 potions + outlines.")

def build_powers():
    print("[ART] Building 24 Power Icons...")
    pdir = os.path.join(IMG_ROOT, "powers")
    os.makedirs(pdir, exist_ok=True)
    icons = {
        "torque_power": f'<path d="M 64,64 C 64,50 80,50 80,64 C 80,86 46,86 46,62 C 46,34 94,34 94,66 C 94,98 34,98 34,62" fill="none" stroke="url(#goldGlow)" stroke-width="11" stroke-linecap="round" filter="url(#glow)"/><polygon points="94,28 108,50 82,46" fill="#fff0a6"/>',
        "perpetual_engine_power": f'<path d="{gear_path(64,64,46,36,12,24,0.1)}" fill="url(#goldGlow)" fill-rule="evenodd" filter="url(#glow)"/><circle cx="64" cy="64" r="18" fill="none" stroke="#2aebbe" stroke-width="5"/><circle cx="64" cy="64" r="8" fill="#fff8d6"/>',
        "auto_turret_power": f'<rect x="28" y="54" width="52" height="22" rx="6" fill="url(#brass)" stroke="#141008" stroke-width="4"/><rect x="74" y="58" width="28" height="12" rx="3" fill="url(#iron)"/><path d="M 46,76 L 34,104 M 64,76 L 76,104" stroke="url(#brass)" stroke-width="7" stroke-linecap="round"/><circle cx="106" cy="64" r="9" fill="#ffd25e" filter="url(#glow)"/>',
        "flywheel_power": f'<circle cx="64" cy="64" r="42" fill="none" stroke="url(#brass)" stroke-width="13"/><line x1="64" y1="24" x2="64" y2="104" stroke="url(#brass)" stroke-width="7"/><line x1="24" y1="64" x2="104" y2="64" stroke="url(#brass)" stroke-width="7"/><circle cx="64" cy="64" r="12" fill="#2aebbe" filter="url(#glow)"/>',
        "assembly_line_power": f'<rect x="18" y="78" width="92" height="16" rx="8" fill="url(#iron)" stroke="#2aebbe" stroke-width="3"/><path d="{gear_path(38,54,18,13,6,5,0)}" fill="url(#brass)" fill-rule="evenodd"/><path d="{gear_path(72,54,18,13,6,5,0.4)}" fill="url(#goldGlow)" fill-rule="evenodd"/><path d="{gear_path(98,54,14,10,6,4,0.2)}" fill="url(#tealMetal)" fill-rule="evenodd"/>',
        "precision_lathe_power": f'<rect x="24" y="46" width="80" height="24" rx="6" fill="url(#brass)" stroke="#1a1208" stroke-width="3"/><polygon points="64,104 54,68 74,68" fill="#2aebbe" filter="url(#glow)"/><circle cx="64" cy="66" r="6" fill="#fff4b8"/>',
        "quality_control_power": f'<circle cx="56" cy="56" r="28" fill="none" stroke="url(#goldGlow)" stroke-width="8"/><line x1="76" y1="76" x2="102" y2="102" stroke="url(#brass)" stroke-width="11" stroke-linecap="round"/><path d="M 44,56 L 53,66 L 70,46" fill="none" stroke="#2aebbe" stroke-width="7" stroke-linecap="round" stroke-linejoin="round" filter="url(#glow)"/>',
        "scrap_compactor_power": f'<rect x="24" y="24" width="80" height="22" rx="4" fill="url(#iron)" stroke="#0c1215" stroke-width="3"/><rect x="24" y="82" width="80" height="22" rx="4" fill="url(#iron)" stroke="#0c1215" stroke-width="3"/><polygon points="44,56 84,56 76,72 52,72" fill="#ffbe3b" filter="url(#glow)"/>',
        "ratchet_power": f'<path d="{gear_path(62,70,38,27,9,14,0.2)}" fill="url(#brass)" fill-rule="evenodd"/><path d="M 32,26 L 78,26 L 86,44 L 68,46" fill="none" stroke="#2aebbe" stroke-width="9" stroke-linecap="round" stroke-linejoin="round" filter="url(#glow)"/>',
        "piston_shield_power": f'<path d="M 28,28 L 82,28 L 82,66 C 82,92 55,106 55,106 C 55,106 28,92 28,66 Z" fill="url(#tealMetal)" stroke="url(#brass)" stroke-width="5"/><rect x="64" y="54" width="38" height="20" rx="5" fill="url(#goldGlow)" filter="url(#glow)"/>',
        "lubrication_power": f'<path d="M 64,22 C 88,58 94,76 86,92 C 78,106 50,106 42,92 C 34,76 40,58 64,22 Z" fill="url(#goldGlow)" stroke="#4a2c0a" stroke-width="4" filter="url(#glow)"/><path d="M 52,72 Q 56,56 62,74" fill="none" stroke="#fff8d6" stroke-width="4" stroke-linecap="round"/>',
        "synchronized_gears_power": f'<path d="{gear_path(46,52,26,19,8,8,0.1)}" fill="url(#tealMetal)" fill-rule="evenodd"/><path d="{gear_path(84,78,26,19,8,8,0.45)}" fill="url(#brass)" fill-rule="evenodd"/>',
        "clockwork_form_power": f'<path d="{gear_path(64,64,50,40,12,28,0.1)}" fill="url(#goldGlow)" fill-rule="evenodd" opacity="0.88" filter="url(#glow)"/><circle cx="64" cy="54" r="14" fill="#2aebbe"/><path d="M 42,98 C 42,74 86,74 86,98 Z" fill="#2aebbe"/>',
        "overclock_engine_power": f'<circle cx="64" cy="64" r="40" fill="url(#amberCore)"/><polygon points="72,20 42,68 62,68 54,108 88,58 66,58" fill="#80fff0" stroke="#0c3a3a" stroke-width="3" filter="url(#glow)"/>',
        "mainspring_power": f'<circle cx="64" cy="64" r="44" fill="none" stroke="url(#copper)" stroke-width="8"/><path d="M 64,64 C 64,54 76,54 76,64 C 76,80 50,80 50,62 C 50,42 86,42 86,66 C 86,90 42,90 42,60" fill="none" stroke="#ffd86b" stroke-width="6" stroke-linecap="round"/>',
        "iron_fortress_power": f'<path d="M 26,34 L 44,34 L 44,48 L 56,48 L 56,34 L 72,34 L 72,48 L 84,48 L 84,34 L 102,34 L 102,102 L 26,102 Z" fill="url(#iron)" stroke="url(#brass)" stroke-width="5"/><rect x="54" y="68" width="20" height="34" rx="8" fill="#ffbe3b" filter="url(#glow)"/>',
        "production_surge_power": f'<path d="M 28,68 L 100,68 L 88,104 L 40,104 Z" fill="url(#copper)" stroke="#1c0d06" stroke-width="4"/><path d="{gear_path(50,42,16,11,6,4,0)}" fill="#ffd86b" fill-rule="evenodd" filter="url(#glow)"/><path d="{gear_path(78,36,14,10,6,4,0.3)}" fill="#2aebbe" fill-rule="evenodd" filter="url(#glow)"/>',
        "turbine_power": f'<circle cx="64" cy="64" r="42" fill="none" stroke="url(#tealMetal)" stroke-width="8"/><path d="M 64,64 Q 84,26 100,48 Q 76,62 64,64 M 64,64 Q 102,84 80,100 Q 66,76 64,64 M 64,64 Q 44,102 28,80 Q 52,66 64,64 M 64,64 Q 26,44 48,28 Q 62,52 64,64" fill="url(#goldGlow)"/>',
        "scrapyard_power": f'<polygon points="22,96 44,46 66,76 86,38 106,96" fill="url(#iron)" stroke="#2aebbe" stroke-width="3"/><path d="{gear_path(64,74,18,13,6,5,0.2)}" fill="url(#brass)" fill-rule="evenodd"/>',
        "patent_pending_power": f'<rect x="28" y="24" width="72" height="80" rx="6" fill="#16575c" stroke="#78fff0" stroke-width="4"/><line x1="40" y1="44" x2="88" y2="44" stroke="#78fff0" stroke-width="3"/><line x1="40" y1="60" x2="76" y2="60" stroke="#78fff0" stroke-width="3"/><circle cx="78" cy="82" r="14" fill="url(#goldGlow)" stroke="#5c2808" stroke-width="3"/>',
        "governor_power": f'<line x1="64" y1="24" x2="64" y2="104" stroke="url(#brass)" stroke-width="8"/><line x1="64" y1="36" x2="34" y2="68" stroke="url(#brass)" stroke-width="5"/><line x1="64" y1="36" x2="94" y2="68" stroke="url(#brass)" stroke-width="5"/><circle cx="32" cy="70" r="13" fill="url(#goldGlow)"/><circle cx="96" cy="70" r="13" fill="url(#goldGlow)"/>',
        "master_assembly_power": f'<polygon points="22,86 30,40 52,62 64,30 76,62 98,40 106,86" fill="url(#goldGlow)" stroke="#3d2206" stroke-width="4" filter="url(#glow)"/><circle cx="64" cy="72" r="9" fill="#2aebbe"/>',
        "thermal_lance_power": f'<polygon points="24,104 106,22 76,78" fill="url(#amberCore)"/><line x1="26" y1="102" x2="98" y2="30" stroke="#fff4b8" stroke-width="9" stroke-linecap="round" filter="url(#glow)"/>',
        "next_turn_torque_power": f'<path d="M 38,24 L 90,24 L 68,64 L 90,104 L 38,104 L 60,64 Z" fill="url(#tealMetal)" stroke="url(#brass)" stroke-width="5"/><circle cx="64" cy="86" r="11" fill="#ffd86b" filter="url(#glow)"/>',
    }
    for name, body in icons.items():
        svg = f"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 128 128">
          {SVG_DEFS}
          <rect x="8" y="8" width="112" height="112" rx="22" fill="url(#darkBg)" stroke="url(#brass)" stroke-width="5"/>
          {body}
        </svg>"""
        render_svg(svg, 128, 128, os.path.join(pdir, f"{name}.png"))
    print("  Saved 24 power icons.")

def build_ancient_cards():
    print("[ART] Building 2 Ancient Full-Art Card Paintings (606x852)...")
    cdir = os.path.join(IMG_ROOT, "packed", "card_portraits", "engineer")
    os.makedirs(cdir, exist_ok=True)

    # 1. Titan Rivet (606x852) — Colossal gilded-brass rivet slamming downward with shockwave
    g_bg = gear_path(303, 300, 250, 210, 14, 150, 0.2)
    svg_titan = f"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 606 852">
      {SVG_DEFS}
      <defs>
        <linearGradient id="skyT" x1="0" y1="0" x2="0" y2="1">
          <stop offset="0%" stop-color="#091a1e"/><stop offset="45%" stop-color="#17383a"/><stop offset="80%" stop-color="#291a10"/><stop offset="100%" stop-color="#0a0809"/>
        </linearGradient>
      </defs>
      <rect width="606" height="852" fill="url(#skyT)"/>
      <path d="{g_bg}" fill="#122c2e" stroke="#2c6b66" stroke-width="4" fill-rule="evenodd" opacity="0.6"/>
      <ellipse cx="303" cy="540" rx="280" ry="150" fill="url(#amberCore)" opacity="0.82"/>
      <!-- Blueprint lightning arcs -->
      <g fill="none" stroke="#62ffea" stroke-width="4" filter="url(#glow)" opacity="0.85">
        <path d="M 90,260 L 170,380 L 145,420 L 250,530"/>
        <path d="M 520,240 L 430,360 L 460,410 L 360,530"/>
        <circle cx="303" cy="520" r="195" stroke-dasharray="14 10" stroke-width="3" opacity="0.5"/>
      </g>
      <!-- Colossal Gilded Titan Rivet -->
      <g filter="url(#inkShadow)">
        <ellipse cx="303" cy="145" rx="142" ry="52" fill="url(#goldGlow)" stroke="#291605" stroke-width="8"/>
        <path d="M 161,145 L 161,195 A 142,52 0 0,0 445,195 L 445,145 Z" fill="url(#brass)" stroke="#291605" stroke-width="8"/>
        <path d="M 228,225 L 378,225 L 352,555 L 303,615 L 254,555 Z" fill="url(#brassH)" stroke="#241305" stroke-width="8"/>
        <line x1="303" y1="240" x2="303" y2="575" stroke="#fff4b8" stroke-width="6" opacity="0.75"/>
        <!-- Glowing Teal Rune Band -->
        <rect x="236" y="340" width="134" height="32" rx="6" fill="url(#tealMetal)" stroke="#18120a" stroke-width="5"/>
        <circle cx="270" cy="356" r="6" fill="#94fff2" filter="url(#glow)"/>
        <circle cx="303" cy="356" r="8" fill="#94fff2" filter="url(#glow)"/>
        <circle cx="336" cy="356" r="6" fill="#94fff2" filter="url(#glow)"/>
      </g>
      <!-- Cracked Impact Floor & Flying Shards -->
      <g stroke="#ffb938" stroke-width="5" fill="none" filter="url(#glow)">
        <path d="M 303,605 L 120,665 M 303,605 L 490,670 M 303,605 L 210,760 M 303,605 L 415,755"/>
      </g>
      <path d="{gear_path(130, 520, 38, 28, 8, 12, 0.3)}" fill="url(#copper)" stroke="#1a0d05" stroke-width="4" fill-rule="evenodd"/>
      <path d="{gear_path(475, 490, 44, 32, 9, 14, 0.6)}" fill="url(#brass)" stroke="#1a0d05" stroke-width="4" fill-rule="evenodd"/>
      <!-- Calm dark vignette lower zone for readable Ancient card text -->
      <linearGradient id="lowFade" x1="0" y1="0" x2="0" y2="1">
        <stop offset="55%" stop-color="#050b0d" stop-opacity="0"/>
        <stop offset="100%" stop-color="#04080a" stop-opacity="0.9"/>
      </linearGradient>
      <rect width="606" height="852" fill="url(#lowFade)"/>
    </svg>"""
    apply_painterly_finish(render_svg(svg_titan, 606, 852), grain=7.5, vignette=0.25).save(os.path.join(cdir, "titan_rivet.png"))

    # 2. Perpetual Engine (606x852) — Celestial golden-verdigris perpetual clockwork astrolabe
    r1 = gear_path(303, 355, 225, 195, 18, 168, 0.1)
    r2 = gear_path(303, 355, 152, 130, 14, 108, 0.35)
    r3 = gear_path(303, 355, 92, 76, 10, 54, 0.0)
    svg_perp = f"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 606 852">
      {SVG_DEFS}
      <rect width="606" height="852" fill="url(#darkBg)"/>
      <circle cx="303" cy="355" r="290" fill="url(#tealCore)" opacity="0.45"/>
      <circle cx="303" cy="355" r="190" fill="url(#amberCore)" opacity="0.65"/>
      <!-- Celestial Blueprint Rings -->
      <g fill="none" stroke="#62ffea" opacity="0.45">
        <circle cx="303" cy="355" r="265" stroke-width="2" stroke-dasharray="10 8"/>
        <ellipse cx="303" cy="355" rx="255" ry="95" transform="rotate(-24 303 355)" stroke-width="3"/>
        <ellipse cx="303" cy="355" rx="255" ry="95" transform="rotate(24 303 355)" stroke-width="3"/>
      </g>
      <!-- Nested Perpetual Clockwork Gears -->
      <path d="{r1}" fill="url(#tealMetal)" stroke="#f7d57c" stroke-width="4" fill-rule="evenodd" filter="url(#inkShadow)"/>
      <path d="{r2}" fill="url(#brass)" stroke="#241506" stroke-width="4.5" fill-rule="evenodd" filter="url(#inkShadow)"/>
      <path d="{r3}" fill="url(#goldGlow)" stroke="#241506" stroke-width="4" fill-rule="evenodd" filter="url(#glow)"/>
      <!-- White-Gold Perpetual Core -->
      <circle cx="303" cy="355" r="44" fill="url(#amberCore)" filter="url(#softGlow)"/>
      <circle cx="303" cy="355" r="24" fill="#fffdf0" filter="url(#glow)"/>
      <!-- Orbiting sparks -->
      <g fill="#fff4b8" filter="url(#glow)">
        <circle cx="115" cy="245" r="7"/><circle cx="495" cy="465" r="7"/>
        <circle cx="480" cy="230" r="6"/><circle cx="128" cy="485" r="6"/>
      </g>
      <linearGradient id="lowFade2" x1="0" y1="0" x2="0" y2="1">
        <stop offset="58%" stop-color="#050b0d" stop-opacity="0"/>
        <stop offset="100%" stop-color="#04080a" stop-opacity="0.92"/>
      </linearGradient>
      <rect width="606" height="852" fill="url(#lowFade2)"/>
    </svg>"""
    apply_painterly_finish(render_svg(svg_perp, 606, 852), grain=7.5, vignette=0.25).save(os.path.join(cdir, "perpetual_engine.png"))
    print("  Saved titan_rivet.png & perpetual_engine.png (606x852).")

if __name__ == "__main__":
    _, hero_cropped = cutout_hero_sprite()
    build_select_backdrop_and_portraits(hero_cropped)
    build_ui_and_energy_orb()
    build_relics()
    build_potions()
    build_powers()
    build_ancient_cards()
    print("[ART] Core art generation complete!")
