# Japanese 2D Anime Style Clamps & Prompt Recipes

> Copy the invariant style block verbatim into every image-generation prompt. Keep the closing `EVERYTHING ...` clamp intact — removing it causes machinery and backgrounds to drift back into Western dark heavy-metal oil paint.

## Default Style Block — Clean High-Readability Japanese Anime Game Card (Vanilla StS2 Discipline)

Use this for all standard (`1000×760`) and Ancient (`606×852`) Engineer cards so characters, tools, and backgrounds read cleanly at `250×190` card size with ZERO gacha-SSR clutter:

```text
2D Japanese anime game card illustration (Slay the Spire 2 card-icon readability style), clean bold dark-plum ink outlines (#221430), crisp flat 2-tone cel shading with strong dark shadow shapes, ONE dominant medium-close focal silhouette filling ~55% of the frame, simple uncluttered calm dark background with broad clean shapes and generous visual resting space (65%+ calm background), focused single warm/luminous highlight strictly on the central action point, zero milky pink bloom haze, zero tiny floating sparkle confetti, zero cluttered gothic castle/gear wallpaper. Character keeps exact amethyst-lavender hair with pink tips, purple coat, silver mechanical left gauntlet, and zero blue/cyan/teal colors. EVERYTHING including machinery, metal planes, steam, fire, shadows, and backgrounds MUST be clean hand-drawn 2D Japanese anime cel-shading with bold ink outlines — NO photorealism, NO Western oil painting, NO gritty rust noise, NO PBR shaders, NO 3D render, NO film grain, NO camera bokeh, NO gacha-poster visual clutter.
```

## Distinct Per-Card Background Mood Plates (Pick ONE Distinct Mood Per Card So Cards Never Blend Together!)

> Vanilla StS2 uses 9–12 distinct calm backdrop colors within a single character class so fanned cards separate instantaneously. Keep the Engineer's character palette identical, and rotate across these 6 clean zero-blue backdrop moods:

### 1. Foundry Charcoal & Molten Amber (Heavy Slams / Forging: `rivet`, `hydraulic_press`, `hammer_down`, `demolish`, `smelt`)
```text
Simple dark charcoal-soot workshop backdrop (#1D1720) with calm deep shadows around all four corners, single concentrated warm molten amber-orange glow strictly on the anvil/piston/impact point, bold clean silhouette separation.
```

### 2. Crimson-Burgundy Battlefield Dusk (Artillery / Explosives: `siege_engine`, `scrap_cannon`, `shrapnel_blast`, `prototype_cannon`, `prototype_mortar`)
```text
Clean calm deep crimson-burgundy dusk sky backdrop (#2A1118) with broad flat graphic clouds, dark dramatic framing around edges, bold champagne-brass cannon/barrel silhouette cutting diagonally across the center.
```

### 3. Cool Dark Slate-Plum Bastion (Armor / Defense / Shields: `iron_fortress`, `defend_engineer`, `bulkhead`, `piston_shield`, `prototype_shield`, `emergency_bulkhead`)
```text
Calm deep muted slate-plum night backdrop (#1F1B2E) with clean architectural silhouette, strong bold champagne-gold shield/rampart foreground, crisp rim light, uncluttered sky behind the barrier.
```

### 4. Warm Sepia-Parchment Atelier (Blueprints / Calibration / Upgrades: `reverse_engineer`, `drafting`, `blueprint`, `fine_tune`, `precision_lathe`, `calibrate`, `master_blueprint`)
```text
Calm warm deep espresso-sepia workshop shadow backdrop (#241B15) framing a clean sunlit cream-parchment drafting surface or brass precision tool centerpiece, tidy uncluttered studio clarity.
```

### 5. Velvet Midnight-Violet Cosmos (Ancient / Arcane Powers / Torque Engines: `clockwork_form`, `perpetual_engine`, `titan_rivet`, `overclock_engine`, `overdrive`, `turbine`)
```text
Rich calm deep velvet midnight-violet night backdrop (#1A0E2E) with large quiet dark outer space (ZERO dense pink fog or confetti clutter), ONE bold radiant champagne-gold and sakura-pink celestial mechanism glowing in the center.
```

### 6. Warm Stone / Cobblestone Floor (Tactical Tools / Traps / Utility: `jackhammer`, `oil_slick`, `scrapyard`, `wrench_toss`, `gear_grind`, `clamp`, `ratchet`)
```text
Clean calm warm sandstone-beige or muted slate-stone workshop floor/wall backdrop with large simple flat stone planes, bold crisp drop-shadow under the hero and tool, maximum 0.1s graphic readability.
```

## Forbidden Prompt Words Blacklist (Auto-Reject Before Calling Generator)

Never include any of these words in prompts — they trigger Western heavy-metal / photographic drift:
- **Camera / Photo drift**: `photorealistic`, `photo`, `DSLR`, `35mm`, `film grain`, `bokeh`, `depth of field`, `lens flare`, `cinematic live-action`, `volumetric fog`.
- **Western heavy-metal / PBR drift**: `oil painting`, `gritty`, `grimy`, `weathered`, `rusted iron`, `heavy metal`, `dark steampunk`, `industrial grime`, `brushstrokes`, `impasto`, `PBR`, `realistic metal texture`, `concept art`, `Western fantasy`, `gothic`.
- **Gacha-SSR clutter drift**: `intricate baroque background`, `hundreds of glowing particles`, `ornate gothic cathedral background`, `exploding rainbow confetti`, `dreamy ethereal bloom haze`, `ultra-detailed wallpaper background`, `lens flare`.
- **Two-layer paste drift**: `preserve 90% of the background`, `keep the original painting intact and insert the character`, `paste character into corner`, `smiling at camera`, `looking at viewer` (unless specifically a close-up portrait like `quality_control`).

## Pre-Flight Prompt Self-Check (5 Seconds)

1. Does the prompt contain ZERO forbidden words from the blacklist above?
2. Does it end with the exact `EVERYTHING including all machinery...` anti-heavy-metal clamp?
3. If the character is present, is her gaze & body momentum locked onto the machine/action (NOT smiling at the camera), with foreground sparks/lighting overlapping her?
4. Are **ZERO blue/cyan/teal** hues mentioned or implied?
5. If this is an Ancient card (`perpetual_engine`), is it scheduled as a dedicated `606×852` vertical call with a darker bottom third for text legibility?
