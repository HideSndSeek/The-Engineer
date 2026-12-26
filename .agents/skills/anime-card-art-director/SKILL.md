---
name: anime-card-art-director
description: >-
  Directs, generates, harmonizes, and QAs cohesive Japanese 2D anime cel-shaded game card
  illustrations and character art (preventing Western heavy-metal/oil-paint drift, two-layer
  pasted character look, camera-facing idol poses, and palette drift). Use whenever generating,
  redrawing, restyling, or auditing anime game card portraits, full-art cards, or character
  art assets for The Engineer or any 2D anime card game.
---

# Anime Card Art Director

Synthesizes proven production doctrines from open-source anime & game-art agent skills
(`mira-anime`, `anime-series-maker`, `art-consistency`, `create-game-assets`) into a strict,
repeatable pipeline for Japanese 2D cel-shaded game card illustrations.

## Core Doctrine — Drawn Medium, Never Footage or Western Oil Paint

1. **Anime is a drawn medium with its own physics.** Lines are crisp colored ink (deep amethyst-plum `#2C1638`, never muddy pure black), colors are clean flat fills with hard 2–3 tone cel shadow steps, and backgrounds are luminous hand-painted anime key-art plates.
2. **Never mix mediums (kills the "two-layer pasted sticker" bug).** Never instruct an image model to "preserve 90% of an existing dark painted/Western card and add an anime character." Reference images define **WHO** and **WHAT** (composition/silhouette only) — the **entire scene** (machinery, sparks, smoke, architecture, and character) MUST be drawn from scratch in ONE unified 2D Japanese anime cel-shaded pass.
3. **Never write photographic or Western-painting trigger words.** Even a single mention of `film grain`, `bokeh`, `lens`, `photorealistic`, `oil painting`, `painterly grit`, `dark industrial`, `weathered iron`, `rusty steel`, or `concept art` causes pure-machinery cards to slide immediately into Western heavy-metal PBR texture.
4. **Always append the mandatory `EVERYTHING` style clamp** from [references/style-clamps.md](./references/style-clamps.md) to every single prompt — especially cards where machinery dominates the frame.
5. **Action-locked character integration (no idle pin-up poses).** When our character appears in a card, her eyes, head turn, torso weight, and hands MUST lock onto the machine, weapon, blueprint, or enemy — NEVER staring at the camera with a generic standing/floating smile. Scene key-light, rim bounce, and foreground sparks/steam MUST cross in front of her silhouette so she physically inhabits the scene.

## Pre-Generation Workflow (Mandatory Before Every Call)

1. Load the character & palette contract from [references/character-bible-engineer.md](./references/character-bible-engineer.md).
2. Select the matching style block and forbidden-word filter from [references/style-clamps.md](./references/style-clamps.md).
3. Attach at least 1–2 **Golden Style Anchor** images (`titan_rivet.png`, `strike_engineer.png`, `defend_engineer.png`, `quality_control.png`) alongside the character reference (`engineer_select_bg.png`). Never chain-edit off a drifted derivative; always anchor back to approved golden references.
4. Assemble the prompt in fixed order:
   - `[STYLE BLOCK]` (verbatim from `style-clamps.md`)
   - `[CHARACTER IDENTITY ANCHORS]` (exact invariant phrasing from `character-bible-engineer.md`, zero synonyms!)
   - `[ACTION & DOMINANT SILHOUETTE]` (0.1s card-read centerpiece + character physically interacting with it)
   - `[UNIFIED SCENE LIGHTING & FOREGROUND OVERLAP]` (single directional key light + rim bounce + sparks/smoke passing across character)
   - `[PALETTE LOCK + MANDATORY EVERYTHING CLAMP]`
5. Respect native vanilla StS2 HD aspect ratio, anti-bloom clarity & GPU mipmap rules strictly:
   - **Anti-Bloom / Bold-Ink Prompting (especially for Wixel / high-detail models)**: Never let models wash the canvas in milky white-pink bloom haze, overblown glare (`bright > 220` must stay `<= 15%`), or microscopic sparkle confetti that turns into mush at `250×190` card size. Explicitly demand **bold dark amethyst-plum ink outlines (`#221430`)**, **calm deep-plum background value anchor (`p05 ≈ 24..38`, `p50 ≈ 95..125`)**, and **clean uncluttered silhouettes** matching `titan_rivet.png` & `wrench_toss.png`.
   - Standard card portraits: **`1000×760` (true vanilla StS2 HD, landscape `~4:3`)** — when exporting from 2K Wixel masters, run balanced shadow-anchor dehaze + dark-side-only plum ink reinforcement (NO noisy bright-halo sharpening) before `ImageOps.fit(..., LANCZOS)`.
   - Ancient full-art cards (`titan_rivet`, `perpetual_engine`): **`606×852` (vertical portrait, vanilla StS2 full-art size)** — NEVER squeeze into a landscape `2×2` quad; always generate as a dedicated vertical full-art image with a calmer deep amethyst-plum shadow zone across the lower third for card text readability.
   - **Engine Downscale Rule (Godot 4 `250×190` Card Slot)**: Because StS2's `card.tscn` `Portrait` `TextureRect` is `250×190` (`~165×125` in hand) and defaults to un-mipmapped `Linear` filtering, `1000×760` textures MUST be served with GPU mipmaps (`Image.GenerateMipmaps()`) + `LinearWithMipmapsAnisotropic` on `NCard._portrait` / `_ancientPortrait` (wired in `EngineerPatches.cs`), while `BigPortrait` serves the crisp full `1000×760` texture for fullscreen inspection.

## Post-Generation 3-Distance Visual QA Gate

Inspect every generated image directly before accepting it into `godot_project/images/packed/card_portraits/engineer/`:

1. **Thumbnail Distance (0.1s Card Read):** At `200px` wide, can a player identify the card immediately without reading its title? Does the signature machine/action silhouette dominate without colliding with another card (e.g., `perpetual_engine` must NOT look like `clockwork_form`)?
2. **Working Distance (Medium & Layer Cohesion):**
   - Zero two-layer sticker look: character ink weight, shadow hue (plum, not muddy brown), and rim light match the machinery/background identically.
   - Zero Western heavy-metal grit: metal surfaces read as clean anime champagne-brass / warm lavender-silver cel planes with sharp specular bands, NOT noisy oil-painted rust.
   - Anatomy & gear check: viewer's-left eye sakura-pink / viewer's-right eye honey-gold, silver mechanical **LEFT** gauntlet, brown fingerless **RIGHT** glove, cat ears + amethyst-lavender hair with pink tips, cat tail, intact fingers.
3. **Palette & Context Gate:**
   - **Strict Zero Blue / Zero Cyan / Zero Teal** (`B > G` only in violet/plum/lavender/pink hues, NEVER cyan/sky-blue).
   - Clean framing with no baked text, watermarks, or fake transparency artifacts.

## Zero-Quota Local Harmonization Fallback

When AI image generation quota is paused and only surface texture/palette unification is needed (keeping existing composition intact):
- Never overwrite originals blindly; back up unmodified PNGs to scratch before processing.
- Use edge-preserving 2-pass bilateral smoothing (removes heavy-metal rust/oil noise while keeping gear teeth crisp) + warm-brown shadow shift toward amethyst-plum (`#2E1A3D`) + champagne-gold/sakura highlight lift + `5×5` spark-guarded deep-plum ink contour pass (prevents dark halos around bright sparks/flames).
- Visually inspect a Before/After grid at working scale before repacking `TheEngineer.pck`.

## References

- [references/character-bible-engineer.md](./references/character-bible-engineer.md) — Exact Character Bible, Golden Anchor files, hex palette, and Ancient `606×852` specs.
- [references/style-clamps.md](./references/style-clamps.md) — Copy-paste Japanese 2D anime style-lock blocks, forbidden prompt words, and card-type lighting recipes.
