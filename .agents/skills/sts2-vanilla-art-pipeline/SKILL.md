---
name: sts2-vanilla-art-pipeline
description: >-
  Guides non-clashing Slay the Spire 2 mod art integration, quantitative HSV Value/Saturation
  median-IQR scene color matching, vanilla Spine/atlas kitbashing, 3-layer foreground/background
  depth occlusion (z_index = 0 safe), and flat-color LoRA vs base-model discipline. Use whenever
  harmonizing modded character sprites/poses/props into StS2 combat or rest-site lighting, building
  multi-layer form/cast VFX with foreground occlusion, kitbashing vanilla StS2 assets, or planning
  vanilla-matching skins and card sets.
---

# Slay the Spire 2 Non-Clashing Art Pipeline (`sts2-vanilla-art-pipeline`)

Synthesizes proven production techniques for making *Slay the Spire 2* modded characters, weapons, forms, and VFX blend naturally into the Spire without looking like "pasted bright stickers" or clashing with vanilla lighting (incorporating methodology from `BV1fQmgzPEhc` + empirical measurements directly from `Slay the Spire 2.pck`).

---

## Empirical Vanilla StS2 Character Lighting Benchmark (Measured from `Slay the Spire 2.pck`)

Opaque-pixel HSV Value (`V`) and Saturation (`S`) medians + interquartile ranges (IQR: 25th–75th percentile) measured directly across vanilla StS2 character textures:

| Context / Vanilla Asset | `V` Median (`IQR`) | `S` Median (`IQR`) | Integration Takeaway |
|---|---:|---:|---|
| **Combat — Defect** (`defect.png`) | **57.6%** (`29.8–76.1%`) | **60.4%** (`40.6–80.3%`) | Upper brightness ceiling for bright/metal heroes |
| **Combat — Necrobinder** (`necrobinder.png`) | **43.1%** (`16.1–63.5%`) | **26.8%** (`24.5–48.9%`) | Classic muted Spire palette anchor |
| **Combat — Silent** (`silent.png`) | **41.2%** (`33.7–49.8%`) | **38.9%** (`33.3–40.6%`) | Tight, disciplined value contrast |
| **Combat — Regent** (`regent.png`) | **36.5%** (`27.1–84.7%`) | **10.7%** (`6.6–55.5%`) | Dark robe + selective bright starlight speculars |
| **Rest Site — All 5 Vanilla** (`restsite_*.png`) | **24.3% – 37.3%** | **9.2% – 54.1%** | Campfire base sprites sit in dusk shadow so warm fire rim light pops! |

**Core Diagnostic Rule:**
- If custom combat poses exceed `V_med > 62%` (or differ by `> 3%` from the character's idle standing rig!), they flash unnaturally during pose transitions and read as pasted-on bright stickers against StS2's muted combat arenas.
- Never apply blind global `brightness > 1.02` multipliers in combat shaders unless the source textures are explicitly darker than vanilla.

---

## The 4 Non-Clashing Art Methods

### Method 01 — Card-Art Sourcing & Quantitative Median-IQR HSV Mapping
1. **Source weapons/props directly from card art** (cut out cleanly or redraw strictly referencing the card silhouette) so weapon identity stays 100% consistent between card portraits and combat sprites.
2. **Never eyeball brightness/saturation by hand.** Measure the target reference distribution (`V_p25, V_p50, V_p75` and `S_p25, S_p50, S_p75`) over opaque pixels (`alpha > 0.5`), then apply a **smooth monotone piecewise mapping** (anchored at `0 -> 0`, `src_p50 -> dst_p50`, `1 -> 1`, gently scaling IQR spread) rather than linear clipping:
   - Preserves crisp specular highlights and deep ink contours (`#221430`) without crushing blacks or blowing out whites.
   - Aligns every combat pose (`atk`, `cast`, `block`, `hit`, `victory`, `death`) to the **exact same `V_med` / `S_med` as the idle standing rig** (`±1.5%` tolerance) to eliminate pose-swap brightness pop.
   - For Rest Site sprites, target a calmer nighttime dusk base (`V_med ≈ 42%–48%` for anime styles; `25%–37%` for pure vanilla styles) so additive warm campfire rim masks glow naturally against the wooden log.
   - Reusable tool in this repo: `scripts/harmonize_spire_lighting.py` (always archives untouched originals before modifying).

### Method 02 — Vanilla Asset Kitbashing & True 3-Layer Depth Occlusion
1. **Kitbashing existing Spine/atlas parts** (warping, straightening, curving, recoloring existing vanilla/character parts like robes, staves, gears, and rings) inherits identical stroke weight and texture grain automatically.
2. **True 3-Layer Depth Occlusion (`Back Layer -> Character Body -> Foreground Occlusion Layer`)**:
   - Flat behind-character auras look like 2D wallpaper. Splitting encircling rings, branches, clockwork wings, or orbital starlight into **three strict sibling layers** creates immediate 2.5D volume:
     1. **Back Layer** (sibling BEFORE `%Visuals`, e.g., `TorqueAura` / `ClockworkWingsBack` / back half of tilted orbital rings `y <= 0`).
     2. **Middle Layer** (`%Visuals` — the articulated character rig or dedicated pose sprite).
     3. **Foreground Occlusion Layer** (sibling AFTER `%Visuals`, e.g., inside `VfxAnchor` — front half of the exact same tilted orbital ring `y > 0`, sweeping spark motes, foreground smoke/petals crossing in front of the torso/skirt).
   - **StS2 Layering Invariant**: Implement all 3 layers purely through **Godot scene-tree sibling order** (`z_index = 0` on EVERY node!) so nothing ever leaks above StS2's Shop, Map, Cards, or Overlay screens.

### Method 03 — Hybrid Assembly + Card-Extracted 4-Hex Palette + Constrained AI Parts
When authoring a new transformation/Form visual (e.g., Reaper Form / Clockwork Form):
1. Assemble major silhouettes from existing verified parts (base rig / vanilla garments / kitbashed gears).
2. Extract a strict **4-color Hex palette** directly from the signature Form card art and recolor the assembled layers onto that palette.
3. Only generate missing organic/fx sub-parts with AI, locking prompts strictly to **`大色块` (broad flat color blocks)** and **`低饱和` (controlled low saturation)** so generated sub-parts never inject noisy high-frequency texture.

### Method 04 — Base-Model Anti-Clash Rule & Style LoRA Discipline
- **Do not rely on bare base-model prompts alone** when targeting strict *vanilla StS2 flat-block art* (base models drift toward 3D specular wood/metal/oil detail even with fixed seeds).
- For **pure vanilla-matching card sets or vanilla-style alternate skins**, train or load a dedicated **flat-color Spire style LoRA** distilled from vanilla StS2 cards/atlases before batch generation.
- For **cohesive 2D anime mods** (like The Engineer's default style), pair `anime-card-art-director` (strict character bible + calm zero-blue backdrops) with **Method 01 (quantitative HSV scene harmonization)** and **Method 02 (3-layer depth occlusion)** so the anime character sits harmoniously inside the Spire arena.

---

## Verification Checklist
1. **Quantitative Table Check**: Confirm every combat pose's post-alignment `V_med` sits within `±1.5%` of the combat target (`56%–58%` for anime heroes; `40%–55%` for pure vanilla heroes), and Rest Site dusk base sits calmly below combat value.
2. **Before/After Arena Composite QA**: Visually inspect a side-by-side comparison over an actual dark StS2 combat background + numerical Value/Saturation bars before packing `.pck`.
3. **3-Layer Occlusion & `z_index = 0` Audit**: Verify Back Layer draws behind `%Visuals`, Foreground Layer crosses cleanly in front of `%Visuals`, and `scripts/audit_mod.py` passes 100% with zero `z_index != 0` violations.
