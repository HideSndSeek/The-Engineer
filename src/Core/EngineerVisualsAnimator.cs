using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace TheEngineer.Core;

/// <summary>
/// Full Live2D-style procedural & VFX animator for The Engineer across Combat, Rest Site, and Merchant:
/// - Continuous GPU shader breathing, cat-tail S-curve swish, hair breeze, ahoge bounce,
///   real pixel-locked anime eye blinking (with occasional double-blink), and cat-ear twitches.
/// - Dynamic Torque-reactive counter-rotating holographic clockwork gear aura & sparks in combat.
/// - Vanilla-parity multi-stage combat animations & custom amethyst-sakura-gold VFX:
///   Attack (wind-up + lunge + starlight slash + forge sparks), Cast (levitation + holo gear ring),
///   PowerUp (twin astrolabe magic circles + starlight beam), Hit (impact flash + recoil + sparks),
///   Block (clockwork Aegis barrier ripple), Dead, Revive, and Victory celebration!
/// </summary>
public static class EngineerVisualsAnimator
{
    private sealed class LiveRigState
    {
        public Vector2 BasePos;
        public Vector2 BaseScale;
        public bool IsCombat;
        public bool IsRestSite;
        public bool IsDead;
        public float TargetTorqueGlow;
        public float CurrentTorqueGlow;
        public float ForcedBlinkTimer;
        public float FlashTimer;
        public float FlashDuration = 0.2f;
        public Color FlashColor = new(1f, 0.86f, 0.95f, 1f);
        public float LastBlockVfxTime = -10f;
        public float Elapsed;
        public Tween? ActionTween;
    }

    private static readonly Dictionary<ulong, LiveRigState> RigStates = new();
    private static readonly Dictionary<Creature, NCreatureVisuals> CombatCreatureMap = new();

    private static CanvasItemMaterial? _additiveMat;
    private static CanvasItemMaterial AdditiveMaterial
    {
        get
        {
            _additiveMat ??= new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
            return _additiveMat;
        }
    }

    public static void RegisterCombatCreature(Creature creature, NCreatureVisuals visuals)
    {
        if (creature == null || !GodotObject.IsInstanceValid(visuals))
        {
            return;
        }
        CombatCreatureMap[creature] = visuals;
        visuals.Connect(Node.SignalName.TreeExiting, Callable.From(() =>
        {
            if (CombatCreatureMap.TryGetValue(creature, out var cur) && cur == visuals)
            {
                CombatCreatureMap.Remove(creature);
            }
        }));
    }

    public static NCreatureVisuals? GetCombatVisuals(Creature creature)
    {
        if (creature != null && CombatCreatureMap.TryGetValue(creature, out var v) && GodotObject.IsInstanceValid(v))
        {
            return v;
        }
        return null;
    }

    public static void AttachIdleBreathing(Node2D sprite) => AttachLiveRig(sprite, isCombat: false, isRestSite: false);

    public static void AttachLiveRig(Node2D sprite, bool isCombat, bool isRestSite)
    {
        if (!GodotObject.IsInstanceValid(sprite))
        {
            return;
        }
        ulong id = sprite.GetInstanceId();
        if (RigStates.ContainsKey(id))
        {
            return;
        }

        var state = new LiveRigState
        {
            BasePos = sprite.Position,
            BaseScale = sprite.Scale,
            IsCombat = isCombat,
            IsRestSite = isRestSite,
            TargetTorqueGlow = isCombat ? 0.08f : 0.10f,
            CurrentTorqueGlow = isCombat ? 0.08f : 0.10f
        };
        RigStates[id] = state;

        ShaderMaterial? mat = sprite.Material as ShaderMaterial;
        Node? parent = sprite.GetParent();
        Node2D? torqueAura = isCombat ? parent?.GetNodeOrNull<Node2D>("TorqueAura") : null;
        Sprite2D? outerGear = torqueAura?.GetNodeOrNull<Sprite2D>("OuterGear");
        Sprite2D? innerGear = torqueAura?.GetNodeOrNull<Sprite2D>("InnerGear");
        CpuParticles2D? torqueSparks = torqueAura?.GetNodeOrNull<CpuParticles2D>("TorqueSparks");

        var rng = new Random();
        float blinkCooldown = 1.6f + (float)rng.NextDouble() * 2.4f;
        float blinkPhase = -1f;
        bool doubleBlinkQueued = false;

        float earCooldown = 2.4f + (float)rng.NextDouble() * 3.4f;
        float earTimerL = -1f;
        float earTimerR = -1f;

        SceneTree? tree = sprite.GetTree();
        if (tree == null)
        {
            return;
        }

        Callable tick = default;
        tick = Callable.From(() =>
        {
            if (!GodotObject.IsInstanceValid(sprite))
            {
                RigStates.Remove(id);
                if (GodotObject.IsInstanceValid(tree) && tree.IsConnected(SceneTree.SignalName.ProcessFrame, tick))
                {
                    tree.Disconnect(SceneTree.SignalName.ProcessFrame, tick);
                }
                return;
            }
            if (!sprite.IsVisibleInTree())
            {
                return;
            }

            float dt = Mathf.Clamp((float)sprite.GetProcessDeltaTime(), 0.001f, 0.05f);
            state.Elapsed += dt;

            // 1. Smoothly lerp Torque visual charge
            float targetTorque = state.IsDead ? 0f : state.TargetTorqueGlow;
            state.CurrentTorqueGlow = Mathf.Lerp(state.CurrentTorqueGlow, targetTorque, 1f - Mathf.Exp(-5.5f * dt));
            mat?.SetShaderParameter("torque_glow", state.CurrentTorqueGlow);
            mat?.SetShaderParameter("motion_boost", state.IsDead ? 0f : (state.IsRestSite ? 0.85f : 1.0f));

            // 2. Blinking state machine (supports natural blinks, hit wince, victory smile, and dead closed eyes)
            float blinkVal = 0f;
            if (state.IsDead)
            {
                blinkVal = 1f;
            }
            else if (state.ForcedBlinkTimer > 0f)
            {
                state.ForcedBlinkTimer = Math.Max(0f, state.ForcedBlinkTimer - dt);
                blinkVal = state.ForcedBlinkTimer > 0.07f ? 1f : state.ForcedBlinkTimer / 0.07f;
            }
            else if (blinkPhase >= 0f)
            {
                blinkPhase += dt;
                const float closeDur = 0.06f;
                const float holdDur = 0.045f;
                const float openDur = 0.105f;
                float total = closeDur + holdDur + openDur;
                if (blinkPhase < closeDur) blinkVal = blinkPhase / closeDur;
                else if (blinkPhase < closeDur + holdDur) blinkVal = 1f;
                else if (blinkPhase < total) blinkVal = 1f - (blinkPhase - closeDur - holdDur) / openDur;
                else
                {
                    blinkVal = 0f;
                    blinkPhase = -1f;
                    if (doubleBlinkQueued)
                    {
                        doubleBlinkQueued = false;
                        blinkCooldown = 0.12f;
                    }
                    else
                    {
                        blinkCooldown = 2.8f + (float)rng.NextDouble() * 3.6f;
                        doubleBlinkQueued = rng.NextDouble() < 0.22;
                    }
                }
            }
            else
            {
                blinkCooldown -= dt;
                if (blinkCooldown <= 0f)
                {
                    blinkPhase = 0f;
                }
            }
            mat?.SetShaderParameter("blink", blinkVal);

            // 3. Cute periodic Cat-Ear Twitches
            if (!state.IsDead)
            {
                earCooldown -= dt;
                if (earCooldown <= 0f && earTimerL < 0f && earTimerR < 0f)
                {
                    earCooldown = 3.2f + (float)rng.NextDouble() * 4.5f;
                    int pick = rng.Next(3);
                    if (pick == 0) earTimerL = 0f;
                    else if (pick == 1) earTimerR = 0f;
                    else { earTimerL = 0f; earTimerR = 0.05f; }
                }
            }

            float EvalEar(ref float timer)
            {
                if (timer < 0f) return 0f;
                timer += dt;
                const float dur = 0.26f;
                if (timer >= dur) { timer = -1f; return 0f; }
                float p = timer / dur;
                return Mathf.Sin(p * Mathf.Pi * 2f) * Mathf.Exp(-p * 3.4f) * 1.1f;
            }
            mat?.SetShaderParameter("ear_twitch_l", state.IsDead ? 0f : EvalEar(ref earTimerL));
            mat?.SetShaderParameter("ear_twitch_r", state.IsDead ? 0f : EvalEar(ref earTimerR));

            // 4. Action rim flash decay
            if (state.FlashTimer > 0f)
            {
                state.FlashTimer = Math.Max(0f, state.FlashTimer - dt);
                float f = state.FlashDuration > 0.001f ? state.FlashTimer / state.FlashDuration : 0f;
                mat?.SetShaderParameter("flash_color", state.FlashColor);
                mat?.SetShaderParameter("flash_amount", f);
            }
            else
            {
                mat?.SetShaderParameter("flash_amount", 0f);
            }

            // 5. Dynamic Torque-Reactive Holographic Clockwork Aura in Combat!
            if (isCombat && torqueAura != null && GodotObject.IsInstanceValid(torqueAura))
            {
                float tg = state.CurrentTorqueGlow;
                float spinSpeed = state.IsDead ? 0f : (0.30f + tg * 1.95f);
                float breathe = 1.0f + 0.035f * Mathf.Sin(state.Elapsed * 2.4f);

                if (outerGear != null && GodotObject.IsInstanceValid(outerGear))
                {
                    outerGear.Rotation += dt * spinSpeed;
                    float s = (0.48f + 0.16f * tg) * breathe;
                    outerGear.Scale = new Vector2(s, s);
                    float a = state.IsDead ? 0f : (0.12f + 0.56f * tg);
                    outerGear.Modulate = new Color(0.90f, 0.54f + 0.18f * tg, 1.0f, a);
                }
                if (innerGear != null && GodotObject.IsInstanceValid(innerGear))
                {
                    innerGear.Rotation -= dt * spinSpeed * 1.48f;
                    float s = (0.64f + 0.22f * tg) * breathe;
                    innerGear.Scale = new Vector2(s, s);
                    float a = state.IsDead ? 0f : (0.10f + 0.60f * tg);
                    innerGear.Modulate = new Color(1.0f, 0.80f + 0.12f * tg, 0.56f, a);
                }
                if (torqueSparks != null && GodotObject.IsInstanceValid(torqueSparks))
                {
                    torqueSparks.Emitting = !state.IsDead;
                    torqueSparks.SpeedScale = 0.75f + tg * 1.35f;
                    torqueSparks.Modulate = new Color(1f, 1f, 1f, 0.35f + 0.65f * tg);
                }
            }
        });

        tree.Connect(SceneTree.SignalName.ProcessFrame, tick);
        sprite.Connect(Node.SignalName.TreeExiting, Callable.From(() =>
        {
            RigStates.Remove(id);
            if (GodotObject.IsInstanceValid(tree) && tree.IsConnected(SceneTree.SignalName.ProcessFrame, tick))
            {
                tree.Disconnect(SceneTree.SignalName.ProcessFrame, tick);
            }
        }));
    }

    public static void SetTorqueVisual(NCreatureVisuals? visuals, int torqueStacks)
    {
        if (visuals == null || !GodotObject.IsInstanceValid(visuals))
        {
            return;
        }
        Node2D? sprite = visuals.GetNodeOrNull<Node2D>("%Visuals");
        if (sprite == null || !GodotObject.IsInstanceValid(sprite))
        {
            return;
        }
        if (RigStates.TryGetValue(sprite.GetInstanceId(), out var state))
        {
            // Smooth saturation curve: 0 -> 0.08 subtle ambient, 3 -> 0.42, 6 -> 0.70, 10+ -> 1.0 radiant overdrive!
            float normalized = torqueStacks <= 0 ? 0.08f : Mathf.Clamp(0.14f + torqueStacks * 0.095f, 0.14f, 1.0f);
            state.TargetTorqueGlow = normalized;
        }
    }

    public static void PlayRestSiteReaction(Node2D sprite)
    {
        if (!GodotObject.IsInstanceValid(sprite))
        {
            return;
        }
        if (!RigStates.TryGetValue(sprite.GetInstanceId(), out var state))
        {
            AttachLiveRig(sprite, isCombat: false, isRestSite: true);
            if (!RigStates.TryGetValue(sprite.GetInstanceId(), out state)) return;
        }

        KillActionTween(state);
        state.ForcedBlinkTimer = 0.55f;
        TriggerFlash(state, new Color(1.0f, 0.88f, 0.62f, 1f), 0.35f);

        Tween t = sprite.CreateTween();
        state.ActionTween = t;
        t.TweenProperty(sprite, "position", state.BasePos + new Vector2(0f, -22f), 0.14)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        t.Parallel().TweenProperty(sprite, "scale", new Vector2(state.BaseScale.X * 0.96f, state.BaseScale.Y * 1.05f), 0.14);
        t.TweenProperty(sprite, "position", state.BasePos, 0.24)
            .SetTrans(Tween.TransitionType.Bounce).SetEase(Tween.EaseType.Out);
        t.Parallel().TweenProperty(sprite, "scale", state.BaseScale, 0.24);

        if (sprite.GetParent() is Node2D parent)
        {
            SpawnStarBurst(parent, state.BasePos + new Vector2(0f, -20f), 14, 130f, new Color(1.0f, 0.86f, 0.58f, 1f));
        }
    }

    public static void PlayTrigger(NCreatureVisuals visuals, string trigger)
    {
        if (!GodotObject.IsInstanceValid(visuals))
        {
            return;
        }
        Node2D? sprite = visuals.GetNodeOrNull<Node2D>("%Visuals");
        if (sprite == null || !GodotObject.IsInstanceValid(sprite) || sprite.GetClass() == "SpineSprite")
        {
            return;
        }

        if (!RigStates.TryGetValue(sprite.GetInstanceId(), out var state))
        {
            AttachLiveRig(sprite, isCombat: true, isRestSite: false);
            if (!RigStates.TryGetValue(sprite.GetInstanceId(), out state))
            {
                return;
            }
        }

        Node2D vfxRoot = visuals.GetNodeOrNull<Node2D>("VfxAnchor") ?? visuals;
        Vector2 basePos = state.BasePos;
        Vector2 baseScale = state.BaseScale;

        switch (trigger)
        {
            case "Attack":
            {
                if (state.IsDead) return;
                KillActionTween(state);
                TriggerFlash(state, new Color(1.0f, 0.88f, 0.60f, 1f), 0.20f);

                // 3-stage anticipation -> explosive wrench lunge -> elastic settle
                Tween t = sprite.CreateTween();
                state.ActionTween = t;
                // Stage 1: quick crouch anticipation & charge
                t.TweenProperty(sprite, "position", basePos + new Vector2(-14f, 8f), 0.065)
                    .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                t.Parallel().TweenProperty(sprite, "rotation_degrees", -7.5f, 0.065);
                t.Parallel().TweenProperty(sprite, "scale", new Vector2(baseScale.X * 1.05f, baseScale.Y * 0.93f), 0.065);

                // Stage 2: forward lunge + starlight wrench slash VFX!
                t.TweenCallback(Callable.From(() => SpawnAttackVfx(vfxRoot)));
                t.TweenProperty(sprite, "position", basePos + new Vector2(64f, -12f), 0.095)
                    .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                t.Parallel().TweenProperty(sprite, "rotation_degrees", 12.5f, 0.095);
                t.Parallel().TweenProperty(sprite, "scale", new Vector2(baseScale.X * 1.09f, baseScale.Y * 0.96f), 0.095);

                // Stage 3: smooth elastic recovery
                t.TweenProperty(sprite, "position", basePos, 0.22)
                    .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
                t.Parallel().TweenProperty(sprite, "rotation_degrees", 0f, 0.22);
                t.Parallel().TweenProperty(sprite, "scale", baseScale, 0.22);
                break;
            }
            case "Cast":
            {
                if (state.IsDead) return;
                KillActionTween(state);
                TriggerFlash(state, new Color(0.98f, 0.72f, 1.0f, 1f), 0.28f);
                SpawnCastVfx(vfxRoot, isPowerUp: false);

                Tween t = sprite.CreateTween();
                state.ActionTween = t;
                t.TweenProperty(sprite, "position", basePos + new Vector2(4f, -18f), 0.13)
                    .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                t.Parallel().TweenProperty(sprite, "rotation_degrees", -4.5f, 0.13);
                t.Parallel().TweenProperty(sprite, "scale", new Vector2(baseScale.X * 1.04f, baseScale.Y * 1.06f), 0.13);
                t.TweenProperty(sprite, "position", basePos, 0.24)
                    .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
                t.Parallel().TweenProperty(sprite, "rotation_degrees", 0f, 0.24);
                t.Parallel().TweenProperty(sprite, "scale", baseScale, 0.24);
                break;
            }
            case "PowerUp":
            {
                if (state.IsDead) return;
                KillActionTween(state);
                state.ForcedBlinkTimer = 0.24f;
                TriggerFlash(state, new Color(1.0f, 0.88f, 0.56f, 1f), 0.42f);
                SpawnCastVfx(vfxRoot, isPowerUp: true);

                Tween t = sprite.CreateTween();
                state.ActionTween = t;
                t.TweenProperty(sprite, "position", basePos + new Vector2(0f, -28f), 0.18)
                    .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                t.Parallel().TweenProperty(sprite, "scale", baseScale * 1.09f, 0.18);
                t.TweenProperty(sprite, "position", basePos, 0.30)
                    .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
                t.Parallel().TweenProperty(sprite, "scale", baseScale, 0.30);
                break;
            }
            case "Hit":
            {
                if (state.IsDead) return;
                KillActionTween(state);
                state.ForcedBlinkTimer = 0.22f;
                TriggerFlash(state, new Color(1.0f, 0.48f, 0.62f, 1f), 0.20f);
                SpawnHitSparks(vfxRoot);

                Tween t = sprite.CreateTween();
                state.ActionTween = t;
                t.TweenProperty(sprite, "position", basePos + new Vector2(-32f, -4f), 0.065)
                    .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                t.Parallel().TweenProperty(sprite, "rotation_degrees", -10.5f, 0.065);
                t.Parallel().TweenProperty(sprite, "scale", new Vector2(baseScale.X * 0.94f, baseScale.Y * 1.05f), 0.065);
                t.TweenProperty(sprite, "position", basePos + new Vector2(8f, 0f), 0.075);
                t.Parallel().TweenProperty(sprite, "rotation_degrees", 2.5f, 0.075);
                t.TweenProperty(sprite, "position", basePos, 0.16)
                    .SetTrans(Tween.TransitionType.Elastic).SetEase(Tween.EaseType.Out);
                t.Parallel().TweenProperty(sprite, "rotation_degrees", 0f, 0.16);
                t.Parallel().TweenProperty(sprite, "scale", baseScale, 0.16);
                break;
            }
            case "Block":
            {
                if (state.IsDead) return;
                if (state.Elapsed - state.LastBlockVfxTime < 0.28f) return;
                state.LastBlockVfxTime = state.Elapsed;
                TriggerFlash(state, new Color(0.92f, 0.68f, 1.0f, 1f), 0.18f);
                SpawnBlockAegisVfx(vfxRoot);
                break;
            }
            case "Dead":
            {
                if (state.IsDead) return;
                state.IsDead = true;
                KillActionTween(state);
                TriggerFlash(state, new Color(1.0f, 0.45f, 0.60f, 1f), 0.28f);

                Tween t = sprite.CreateTween();
                state.ActionTween = t;
                t.TweenProperty(sprite, "position", basePos + new Vector2(-18f, -6f), 0.09);
                t.Parallel().TweenProperty(sprite, "rotation_degrees", -14f, 0.09);
                t.TweenProperty(sprite, "rotation_degrees", -76f, 0.38)
                    .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
                t.Parallel().TweenProperty(sprite, "position", basePos + new Vector2(-34f, 68f), 0.38);
                t.Parallel().TweenProperty(sprite, "modulate", new Color(0.50f, 0.44f, 0.58f, 0.72f), 0.38);
                break;
            }
            case "Victory":
            {
                if (state.IsDead) return;
                KillActionTween(state);
                state.ForcedBlinkTimer = 0.95f;
                TriggerFlash(state, new Color(1.0f, 0.90f, 0.62f, 1f), 0.45f);
                SpawnStarBurst(vfxRoot, new Vector2(0f, -24f), 26, 210f, new Color(1.0f, 0.86f, 0.56f, 1f));

                Tween t = sprite.CreateTween();
                state.ActionTween = t;
                // Cute double celebration hop!
                for (int i = 0; i < 2; i++)
                {
                    t.TweenProperty(sprite, "position", basePos + new Vector2(0f, -30f), 0.15)
                        .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                    t.Parallel().TweenProperty(sprite, "scale", new Vector2(baseScale.X * 0.95f, baseScale.Y * 1.07f), 0.15);
                    t.TweenProperty(sprite, "position", basePos, 0.16)
                        .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
                    t.Parallel().TweenProperty(sprite, "scale", new Vector2(baseScale.X * 1.05f, baseScale.Y * 0.95f), 0.16);
                }
                t.TweenProperty(sprite, "scale", baseScale, 0.14);
                break;
            }
            case "Revive":
            case "Idle":
            {
                state.IsDead = false;
                state.ForcedBlinkTimer = 0f;
                KillActionTween(state);
                sprite.Position = basePos;
                sprite.RotationDegrees = 0f;
                sprite.Scale = baseScale;
                sprite.Modulate = Colors.White;
                if (trigger == "Revive")
                {
                    TriggerFlash(state, new Color(1.0f, 0.92f, 0.66f, 1f), 0.40f);
                    SpawnCastVfx(vfxRoot, isPowerUp: false);
                }
                break;
            }
        }
    }

    private static void KillActionTween(LiveRigState state)
    {
        if (state.ActionTween != null && GodotObject.IsInstanceValid(state.ActionTween))
        {
            state.ActionTween.Kill();
        }
        state.ActionTween = null;
    }

    private static void TriggerFlash(LiveRigState state, Color color, float duration)
    {
        state.FlashColor = color;
        state.FlashDuration = duration;
        state.FlashTimer = duration;
    }

    // --- Procedural Amethyst-Sakura-Gold Combat VFX Spawners ---

    private static void SpawnAttackVfx(Node2D root)
    {
        if (!GodotObject.IsInstanceValid(root)) return;

        // 1. Starlight Crescent Slash Arc out of her Great-Wrench
        Texture2D? slashTex = EngineerTextureCache.Load("res://images/vfx/slash/slash_quick_two_tone.png")
                           ?? EngineerTextureCache.Load("res://images/vfx/vfx_attack_slash/vfx_attack_slash_01.png");
        if (slashTex != null)
        {
            var slash = new Sprite2D
            {
                Texture = slashTex,
                Material = AdditiveMaterial,
                Position = new Vector2(115f, -15f),
                RotationDegrees = -28f,
                Scale = new Vector2(0.45f, 0.45f),
                Modulate = new Color(1.0f, 0.72f, 0.96f, 0.95f)
            };
            root.AddChild(slash);
            Tween st = slash.CreateTween();
            st.TweenProperty(slash, "scale", new Vector2(1.05f, 0.92f), 0.11)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            st.Parallel().TweenProperty(slash, "rotation_degrees", 34f, 0.16);
            st.Parallel().TweenProperty(slash, "position", new Vector2(155f, 12f), 0.16);
            st.TweenProperty(slash, "modulate:a", 0f, 0.12);
            st.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(slash)) slash.QueueFree(); }));
        }

        // 2. Radiant ✦ Starlight Impact Flash at wrench tip
        Texture2D? flareTex = EngineerTextureCache.Load("res://images/vfx/engineer/engineer_star_flare.png");
        if (flareTex != null)
        {
            var flare = new Sprite2D
            {
                Texture = flareTex,
                Material = AdditiveMaterial,
                Position = new Vector2(128f, -52f),
                Scale = new Vector2(0.25f, 0.25f),
                Modulate = new Color(1.0f, 0.92f, 0.70f, 1f)
            };
            root.AddChild(flare);
            Tween ft = flare.CreateTween();
            ft.TweenProperty(flare, "scale", new Vector2(0.95f, 0.95f), 0.09)
                .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
            ft.Parallel().TweenProperty(flare, "rotation_degrees", 45f, 0.22);
            ft.TweenProperty(flare, "scale", new Vector2(0.15f, 0.15f), 0.15);
            ft.Parallel().TweenProperty(flare, "modulate:a", 0f, 0.15);
            ft.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(flare)) flare.QueueFree(); }));
        }

        // 3. Directional champagne-gold & sakura-pink forge spark burst
        SpawnDirectionalSparks(root, new Vector2(115f, -20f), new Vector2(1f, -0.35f), 14, 290f,
            new Color(1.0f, 0.88f, 0.56f, 1f), new Color(0.98f, 0.60f, 0.96f, 0f));
    }

    private static void SpawnCastVfx(Node2D root, bool isPowerUp)
    {
        if (!GodotObject.IsInstanceValid(root)) return;

        // Expanding holographic clockwork magic circle!
        Texture2D? gearTex = EngineerTextureCache.Load(isPowerUp
            ? "res://images/vfx/engineer/engineer_holo_gear_ring.png"
            : "res://images/vfx/engineer/engineer_holo_gear_small.png");
        if (gearTex != null)
        {
            var ring = new Sprite2D
            {
                Texture = gearTex,
                Material = AdditiveMaterial,
                Position = Vector2.Zero,
                Scale = new Vector2(0.20f, 0.20f),
                Modulate = isPowerUp
                    ? new Color(1.0f, 0.84f, 0.54f, 0.95f)
                    : new Color(0.94f, 0.62f, 1.0f, 0.90f)
            };
            root.AddChild(ring);
            float endScale = isPowerUp ? 1.15f : 1.05f;
            float dur = isPowerUp ? 0.55f : 0.38f;
            Tween rt = ring.CreateTween();
            rt.TweenProperty(ring, "scale", new Vector2(endScale, endScale), dur)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            rt.Parallel().TweenProperty(ring, "rotation_degrees", isPowerUp ? 110f : 70f, dur);
            rt.Parallel().TweenProperty(ring, "modulate:a", 0f, dur).SetDelay(dur * 0.25f);
            rt.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(ring)) ring.QueueFree(); }));
        }

        if (isPowerUp)
        {
            // Counter-rotating inner gear + ascending starlight pillar beam!
            Texture2D? smallGear = EngineerTextureCache.Load("res://images/vfx/engineer/engineer_holo_gear_small.png");
            if (smallGear != null)
            {
                var inner = new Sprite2D
                {
                    Texture = smallGear,
                    Material = AdditiveMaterial,
                    Position = Vector2.Zero,
                    Scale = new Vector2(0.30f, 0.30f),
                    Modulate = new Color(1.0f, 0.66f, 0.94f, 0.92f)
                };
                root.AddChild(inner);
                Tween it = inner.CreateTween();
                it.TweenProperty(inner, "scale", new Vector2(1.45f, 1.45f), 0.52)
                    .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                it.Parallel().TweenProperty(inner, "rotation_degrees", -135f, 0.52);
                it.Parallel().TweenProperty(inner, "modulate:a", 0f, 0.42).SetDelay(0.10f);
                it.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(inner)) inner.QueueFree(); }));
            }

            Texture2D? beamTex = EngineerTextureCache.Load("res://images/vfx/vfx_power_up/beam.png");
            if (beamTex != null)
            {
                var beam = new Sprite2D
                {
                    Texture = beamTex,
                    Material = AdditiveMaterial,
                    Position = new Vector2(0f, -45f),
                    Scale = new Vector2(0.35f, 1.15f),
                    Modulate = new Color(0.96f, 0.68f, 1.0f, 0.78f)
                };
                root.AddChild(beam);
                Tween bt = beam.CreateTween();
                bt.TweenProperty(beam, "scale", new Vector2(1.05f, 1.30f), 0.22)
                    .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                bt.TweenProperty(beam, "scale:x", 0.10f, 0.30);
                bt.Parallel().TweenProperty(beam, "modulate:a", 0f, 0.30);
                bt.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(beam)) beam.QueueFree(); }));
            }
        }

        SpawnStarBurst(root, new Vector2(0f, -10f), isPowerUp ? 22 : 12, isPowerUp ? 210f : 145f,
            isPowerUp ? new Color(1.0f, 0.88f, 0.56f, 1f) : new Color(0.96f, 0.68f, 1.0f, 1f));
    }

    private static void SpawnHitSparks(Node2D root)
    {
        if (!GodotObject.IsInstanceValid(root)) return;
        // Inspired by vanilla NDefectVfx: twin directional metallic spark scatter!
        SpawnDirectionalSparks(root, new Vector2(12f, -15f), new Vector2(-1f, -0.55f), 12, 260f,
            new Color(1.0f, 0.78f, 0.52f, 1f), new Color(1.0f, 0.45f, 0.75f, 0f));
    }

    private static void SpawnBlockAegisVfx(Node2D root)
    {
        if (!GodotObject.IsInstanceValid(root)) return;
        Texture2D? ringTex = EngineerTextureCache.Load("res://images/vfx/vfx_smith/impact_circle_smith.png")
                          ?? EngineerTextureCache.Load("res://images/vfx/engineer/engineer_holo_gear_ring.png");
        if (ringTex == null) return;

        var shield = new Sprite2D
        {
            Texture = ringTex,
            Material = AdditiveMaterial,
            Position = new Vector2(10f, -5f),
            Scale = new Vector2(0.45f, 0.45f),
            Modulate = new Color(0.92f, 0.64f, 1.0f, 0.78f)
        };
        root.AddChild(shield);
        Tween t = shield.CreateTween();
        t.TweenProperty(shield, "scale", new Vector2(0.92f, 0.92f), 0.28)
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        t.Parallel().TweenProperty(shield, "rotation_degrees", 30f, 0.28);
        t.Parallel().TweenProperty(shield, "modulate:a", 0f, 0.28);
        t.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(shield)) shield.QueueFree(); }));
    }

    private static void SpawnStarBurst(Node2D root, Vector2 pos, int amount, float velocity, Color startColor)
    {
        Texture2D? tex = EngineerTextureCache.Load("res://images/vfx/characters/regent_sparkle.png")
                      ?? EngineerTextureCache.Load("res://images/vfx/vfx_ghostly_power_up/sparkle.png");
        if (tex == null) return;

        var grad = new Gradient();
        grad.Offsets = new[] { 0f, 0.35f, 1f };
        grad.Colors = new[]
        {
            startColor,
            new Color(0.98f, 0.68f, 0.96f, 0.85f),
            new Color(0.86f, 0.52f, 1.0f, 0f)
        };

        var p = new CpuParticles2D
        {
            Position = pos,
            Material = AdditiveMaterial,
            Texture = tex,
            Amount = amount,
            OneShot = true,
            Explosiveness = 0.88f,
            Lifetime = 0.65,
            Spread = 180f,
            Gravity = new Vector2(0f, -35f),
            InitialVelocityMin = velocity * 0.45f,
            InitialVelocityMax = velocity,
            AngularVelocityMin = -140f,
            AngularVelocityMax = 140f,
            DampingMin = 85f,
            DampingMax = 140f,
            ScaleAmountMin = 0.08f,
            ScaleAmountMax = 0.22f,
            ColorRamp = grad,
            Emitting = true
        };
        root.AddChild(p);
        Tween cleanup = p.CreateTween();
        cleanup.TweenInterval(0.9);
        cleanup.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(p)) p.QueueFree(); }));
    }

    private static void SpawnDirectionalSparks(Node2D root, Vector2 pos, Vector2 dir, int amount, float velocity, Color c0, Color c1)
    {
        Texture2D? tex = EngineerTextureCache.Load("res://images/vfx/tiny_spark_particle.png")
                      ?? EngineerTextureCache.Load("res://images/vfx/vfx_ghostly_power_up/sparkle.png");
        if (tex == null) return;

        var grad = new Gradient();
        grad.Offsets = new[] { 0f, 0.45f, 1f };
        grad.Colors = new[] { c0, new Color(1.0f, 0.72f, 0.92f, 0.85f), c1 };

        var p = new CpuParticles2D
        {
            Position = pos,
            Material = AdditiveMaterial,
            Texture = tex,
            Amount = amount,
            OneShot = true,
            Explosiveness = 0.92f,
            Lifetime = 0.48,
            Direction = dir.Normalized(),
            Spread = 48f,
            Gravity = new Vector2(0f, 360f),
            InitialVelocityMin = velocity * 0.50f,
            InitialVelocityMax = velocity,
            ScaleAmountMin = 0.16f,
            ScaleAmountMax = 0.36f,
            ColorRamp = grad,
            Emitting = true
        };
        root.AddChild(p);
        Tween cleanup = p.CreateTween();
        cleanup.TweenInterval(0.75);
        cleanup.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(p)) p.QueueFree(); }));
    }
}
