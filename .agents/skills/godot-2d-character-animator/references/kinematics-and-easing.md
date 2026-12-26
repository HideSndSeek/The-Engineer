# Kinematics, Easing & Tuning Reference (`godot-2d-character-animator`)

Companion tuning table and math helpers for `EngineerVisualsAnimator.cs` and other 2D articulated Godot 4 rigs.

## 1. Core Easing Helpers (C#)

```csharp
private static float EaseInQuad(float x) => x * x;
private static float EaseOutQuad(float x) => 1f - (1f - x) * (1f - x);
private static float EaseInCubic(float x) => x * x * x;
private static float EaseOutCubic(float x) { float u = 1f - x; return 1f - u * u * u; }
private static float EaseOutQuart(float x) { float u = 1f - x; return 1f - u * u * u * u; }
private static float EaseInOutSine(float x) => 0.5f - 0.5f * Mathf.Cos(x * Mathf.Pi);
private static float EaseOutBack(float x, float overshoot = 1.45f)
{
    float u = x - 1f;
    return 1f + (overshoot + 1f) * u * u * u + overshoot * u * u;
}
```

## 2. Action Choreography Timing Blueprint (Combat)

| Action | Total Dur | Phases (`u` intervals) | Key Feel Goals |
|---|---:|---|---|
| **Attack** | `0.56s` | `0.00–0.25` Coil (`EaseInCubic`) -> `0.25–0.44` Smash (`EaseOutQuart`, VFX at `0.33`) -> `0.44–0.56` Impact Recoil Hold -> `0.56–1.00` Settle (`EaseOutCubic`) | Crisp telegraph, explosive slash-smash, weighty contact pause, whipping hair/tail follow-through |
| **Cast** | `0.50s` | `0.00–0.20` Anticipation Dip (`EaseInQuad`) -> `0.20–0.58` Gauntlet Rise (`EaseOutBack`) -> `0.58–1.00` Cushioned Landing (`EaseInOutSine`) | Distinct from Attack; Silver Left Gauntlet rises clearly with spinning holo-gear |
| **PowerUp** | `0.62s` | `0.00–0.18` Deep Coil -> `0.18–0.62` Heroic Ascent + Peak Hold (`EaseOutBack`) -> `0.62–1.00` Cushioned Landing | Elevated silhouette, billowing hair/ribbons, radiant gauntlet & dual gear rings |
| **Block** | `0.38s` | `0.00–0.24` Guard Snap (`EaseOutQuart`) -> `0.24–0.62` Firm Brace Hold -> `0.62–1.00` Relax (`EaseOutCubic`) | Fast readable defensive stance, 2H IK locked to wrench (0px clip) |
| **Hit** | `0.44s` | `0.00–0.18` Sharp Knockback (`EaseOutCubic`) + micro-tremor -> `0.18–1.00` Damped Stagger Recovery | Instant impact read on frame 1–3, ears flatten, weighted step forward back into guard |
| **Victory** | `0.88s` | `0.00–0.14` Crouch Coil -> `0.14–0.52` Cheer Hop 1 -> `0.52–0.88` Cheer Hop 2 -> `0.88–1.00` Soft Land | Joyful double-hop with real parabolic hang time (`EaseOutQuad` up / `EaseInQuad` down) |
| **Death** | `1.05s` | `0.00–0.22` Stagger -> `0.22–0.64` Gravity Back-Fall (`EaseInQuad`) + Weapon Detach -> `0.64–1.00` Floor Thud Bounce | Grounded lie-down on back, wrench clatters flat on floor, cog scatter + wisps |

## 3. Spring Stiffness & Damping Presets

| Bone Group | Idle `(k, c)` | Action `(k, c)` | Secondary Role |
|---|---:|---:|---|
| Core (`Root`, `Torso`, `Legs`) | `(135, 15.5)` | `(295, 20.5)` | Crisp silhouette authority |
| Arms & Weapon (`ArmR`, `ArmL`, `Wrench`) | `(145, 15.5)` | `(320, 20.0)` | Snappy swings with subtle tip whip |
| `Head` | `(115, 13.5)` | `(240, 18.0)` | Slight lag behind torso; never stiff |
| `BackHair`, `Ribbons`, `Tail` | `(78..88, 9.2..10.2)` | `(78..88, 9.2..10.2)` | Always fluid follow-through & wind drag |
| `CatEars` | `(160, 13.0)` | `(160, 13.0)` | Alert, twitchy responsiveness |
| `Ahoge` | `(125, 8.2)` | `(125, 8.2)` | Playful bouncy antenna overshoot |

## 4. Safety & Godot 4 Gotchas
- **Never mutate `Engine.time_scale`** for character hit-stop inside an StS2 mod: it slows timers and desyncs audio/multiplayer. Use local pose-hold windows inside the character's action timeline instead.
- **Always validate `GodotObject.IsInstanceValid` & `IsInsideTree()`** before calling `CreateTween()` or adding particle children.
- **Tween sub-properties** (`"modulate:a"`, `"scale:x"`) instead of overwriting full `Color` or `Vector2` when animating only one channel.
- **Avoid `MoveChild` index off-by-one**: when moving a child forward past a sibling at `armIdx`, if `curIdx < armIdx` move to `armIdx - 1`, else `armIdx`.
