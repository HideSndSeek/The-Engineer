---
name: godot-2d-character-animator
description: >
  Directs, tunes, and audits articulated 2D skeletal character animation and combat game-feel in
  Godot 4 (.NET/C# or GDScript). Synthesizes the 12 Principles of Animation (anticipation,
  asymmetric easing, impact hold, overshoot follow-through, secondary spring inertia, volume-preserving
  squash-and-stretch), analytical 2-handed IK zero-clipping, and StS2-safe visual feedback.
  Use whenever authoring, refactoring, or polishing 2D character rigs, idle breathing, attack/cast/
  block/hit/victory/death timelines, or campfire/merchant animations for The Engineer or any 2D
  articulated Godot 4 character.
---

# Godot 2D Character Animator (`godot-2d-character-animator`)

Synthesized for crisp, zero-blur, articulated 2D anime character rigs in **Godot 4** (especially Slay the Spire 2 modded characters). Draws on open-source Godot 4 animation patterns (`godot-animation`), engine-neutral juice choreography (`game-feel`), and 2D skeletal keyframing principles (`spine-animation`).

---

## Core Design Principles

### 1. Asymmetric Phasing (Kill the "Metronome Sin-Wave" Look)
Never drive combat actions with a single symmetric `sin(u * Pi)` hump or linear ramp. Every active motion uses **3–4 asymmetric phases** matched to the right easing curve:

| Phase | Easing Curve | Purpose |
|---|---|---|
| **Anticipation / Wind-up** | `EaseInCubic` / `EaseInQuad` | Slow coil before fast strike; telegraphs weight and direction |
| **Action / Impact Snap** | `EaseOutQuart` / `EaseOutCubic` | Fast explosive acceleration into contact frame |
| **Impact Hold (Local Hit-Stop)** | 0.04–0.10 s near-peak recoil hold | Sells heavy contact **without** mutating `Engine.time_scale` (keeps StS2 combat/audio/multiplayer 100% safe) |
| **Follow-Through & Settle** | `EaseOutBack` or spring-damper overshoot | Body recovers while secondary bones (hair, ribbons, ears, tail, ahoge) whip past and settle |

### 2. Organic Idle Breathing & Phase Cascade
- Replace pure single-frequency `sin(w * t)` with a **2-harmonic asymmetric breath**:
  `breath = sin(w * t) + 0.18 * sin(2 * w * t - 0.6)` — inhale rises softly and pauses briefly; exhale settles with gravity.
- Pair breathing with a slow **horizontal weight-shift sway** at ~0.5x frequency (`sin(0.5 * w * t + 0.3)`).
- Enforce a **hierarchical phase lag cascade** from core to extremities:
  `Hip / Legs (0.0 rad) -> Torso (+0.20 rad) -> Head (+0.48 rad) -> Hair (+0.78 rad) -> Ribbons (+0.95 rad) -> Tail (+1.15 rad)`.
- Larger bones move smaller angles (`Hip/Torso ±2°`); lighter extremities move larger arcs (`Hair ±6°`, `Tail ±16°`, `Ahoge ±7°`).

### 3. True 2nd-Order Spring-Damper Physics + Velocity Inertia
- Every articulated bone integrates via a 2nd-order damped spring (`acc = (target - val) * k - vel * c`), using stiffer springs during snappy actions (`k = 260..340`) and looser springs during idle/recovery (`k = 125..155`).
- Feed **core angular & linear velocities** (`torsoVel`, `rootVelX`, `rootVelY`) negatively into secondary parts (`Head`, `BackHairL/R`, `RibbonL/R`, `Tail`, `EarL/R`, `Ahoge`) so sudden lunges, hops, and recoil automatically whip hair and tail realistically.
- Keep `dt` clamped (`<= 0.05s`) so frame hiccups can never explode spring velocities.

### 4. Subtle Volume-Preserving Squash & Stretch (Zero-Blur Safe)
- During anticipation crouches, landing cushions, and heavy impacts, pair vertical leg compression (`LegScaleY`) with subtle inverse horizontal hip/root compensation (`±3%..5%` max) — **never** stretch past `±6%` or apply UV-warp blur shaders, preserving crisp hand-drawn 2D linework.
- Always return to exact rest scale `(1.0, 1.0)` at idle rest; never let scale drift accumulate.

### 5. Zero-Clipping & Anatomical Grounding Invariants
- **Two-Handed Stances (Combat Idle, Block Guard)**: Lock the off-hand (`ArmL`) analytically onto the weapon shaft via ray-circle IK (`SolveArmLGripDeg(armR, wrenchRot)`), guaranteeing **0.0 px clipping** across every frame.
- **One-Handed Action Stances (Attack, Cast, PowerUp, Hit, Victory, Campfire)**: Explicitly lower or clear the weapon arm away from the off-hand arc, and swap weapon draw-order behind the torso during overhead wind-ups via `MoveChild` (**never** `z_index`).
- **StS2 Layering Rule**: Keep `z_index = 0` on ALL rig, aura, and VFX nodes so the character never leaks above the Shop, Map, or Overlay screens.
- **Natural Grounding**: Feet stay planted at `y = 0` via `Hip.Position.Y = RestHipY * LegScaleY`; horizontal hops lift both feet coherently; Death collapse lands horizontally on the ground with weapon detaching smoothly to rest flat on the floor.

### 6. Expressive Micro-Life & Clean State Hygiene
- Layer **organic blinking** (fast close `0.05s`, brief hold `0.04s`, softer open `0.095s`, ~24% chance of cute double-blink), **independent cat-ear flicks**, and **context-appropriate facial expressions** (`Focus` on Attack/Block, `Happy` on PowerUp/Victory, `Wince` on Hit/Death-start, `Cozy`/`Sleep` at Campfire, `Dead` on KO).
- Do **not** add unrequested low-HP panting or rest-site smith loops if vanilla symmetry / user preference omits them.
- Guard all `GodotObject` references with `GodotObject.IsInstanceValid` and `IsInsideTree()` before creating tweens or particles; disconnect `SceneTree.ProcessFrame` cleanly on `TreeExiting`.

---

## Verification Checklist Before Shipping
1. **Compile & Audit**: `dotnet build -c Release` (0 errors) + `audit_mod.py` (100% pass, zero `z_index` violations).
2. **Every Action Checked for 4 Criteria**:
   - Does it have a readable **anticipation**, **peak silhouette**, and **settle**?
   - Does **every** spring, scale, offset, and expression return cleanly to rest after the action ends?
   - Is **ArmL vs. Weapon** 0.0 px overlap across `u ∈ [0, 1]`?
   - Does `MoveChild` restore front draw order cleanly after overhead windups?
3. **Interactive / Visual Spot-Check**: Read `references/kinematics-and-easing.md` for exact easing helpers and target tuning tables when adjusting pose keyframes.
