# Japanese 2D Anime Style Clamps & Prompt Recipes

> Copy the invariant style block verbatim into every image-generation prompt. Keep the closing `EVERYTHING ...` clamp intact — removing it causes machinery and backgrounds to drift back into Western dark heavy-metal oil paint.

## Default Style Block — High-Budget Japanese Anime Game Card (Cel-Shaded)

Use this for all standard (`500×380`) and Ancient (`606×852`) Engineer cards so characters, gears, brass machines, flames, and backgrounds look painted by one Japanese anime studio:

```text
2D Japanese anime game card illustration, high-budget theatrical anime key visual style, crisp clean dark-plum ink lineart, bright luminous cel shading with distinct 2-tone and 3-tone hard shadow steps, clean smooth stylized anime champagne-brass and lavender-silver metal planes with sharp graphic specular highlights, saturated amethyst-plum, sakura-pink, warm ivory, and champagne-gold palette, zero blue/cyan/teal colors anywhere, expressive dynamic anime action framing, vivid starlight and amber spark VFX seamlessly overlapping foreground and character. EVERYTHING including all machinery, gears, metal surfaces, steam, fire, shadows, and backgrounds MUST be clean hand-drawn 2D Japanese anime cel-shading with crisp ink outlines — NO photorealism, NO Western oil painting, NO dark heavy-metal concept art, NO gritty rust/iron noise, NO PBR metal shaders, NO 3D render, NO film grain, NO camera lens bokeh.
```

## Sub-Mood Variants (Append After Default Style Block)

### 1. Bright Workshop / Crafting Cards (`blueprint`, `drafting`, `fine_tune`, `polish`, `retrofit`, `assembly_line`, `master_blueprint`)
```text
Warm sunlit anime atelier lighting, glowing golden workshop lamps, soft lavender-plum shadow bounce, crisp drafting parchment and gleaming polished anime brass tools, clean studio key-animation clarity.
```

### 2. High-Impact Combat / Heavy Machinery Cards (`hydraulic_press`, `siege_engine`, `iron_fortress`, `chain_saw`, `wrecking_ball`, `scrap_cannon`, `hammer_down`)
```text
Dynamic dramatic low-angle anime action sakuga framing, bold speed lines and anime impact sparks crossing the foreground, unified warm molten-gold and sakura-magenta key light wrapping equally across both the character and the colossal anime mecha-contraption, deep amethyst-plum shadow shapes (never muddy dark brown).
```

### 3. Arcane Clockwork / Ancient & Power Cards (`perpetual_engine`, `overclock_engine`, `reverse_engineer`, `mainspring`, `governor`, `turbine`)
```text
Luminous celestial clockwork anime atmosphere, glowing champagne-gold and sakura-pink holographic gear mandalas and starlight energy arcs casting bright colored rim light across hair, jacket, and polished brass rings, rich deep amethyst night sky backdrop (zero blue).
```

## Forbidden Prompt Words Blacklist (Auto-Reject Before Calling Generator)

Never include any of these words in prompts — they trigger Western heavy-metal / photographic drift:
- **Camera / Photo drift**: `photorealistic`, `photo`, `DSLR`, `35mm`, `film grain`, `bokeh`, `depth of field`, `lens flare`, `cinematic live-action`, `volumetric fog`.
- **Western heavy-metal / PBR drift**: `oil painting`, `gritty`, `grimy`, `weathered`, `rusted iron`, `heavy metal`, `dark steampunk`, `industrial grime`, `brushstrokes`, `impasto`, `PBR`, `realistic metal texture`, `concept art`, `Western fantasy`, `gothic`.
- **Two-layer paste drift**: `preserve 90% of the background`, `keep the original painting intact and insert the character`, `paste character into corner`, `smiling at camera`, `looking at viewer` (unless specifically a close-up portrait like `quality_control`).

## Pre-Flight Prompt Self-Check (5 Seconds)

1. Does the prompt contain ZERO forbidden words from the blacklist above?
2. Does it end with the exact `EVERYTHING including all machinery...` anti-heavy-metal clamp?
3. If the character is present, is her gaze & body momentum locked onto the machine/action (NOT smiling at the camera), with foreground sparks/lighting overlapping her?
4. Are **ZERO blue/cyan/teal** hues mentioned or implied?
5. If this is an Ancient card (`perpetual_engine`), is it scheduled as a dedicated `606×852` vertical call with a darker bottom third for text legibility?
