using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace TheEngineer.Core;

/// <summary>
/// Full 11-part articulated spring-damper 2D skeletal animator for The Engineer across
/// Combat, GameOver, Rest Site (Campfire), and Merchant:
/// - ZERO UV-warp blur! Every limb/hair/tail/ribbon/ear/head rotates crisply around its true joint pivot.
/// - Real 2nd-order spring-damper physics with automatic secondary motion inertia (hair/tail/ribbons/ahoge lag).
/// - 6 crisp anime expressions: Normal, Blink, Happy (^^), Wince (><), Sleep (cozy), Dead (x x).
/// - Vanilla-parity Combat states: Idle, Low-Health Panting (<=30% HP), Relaxed, Attack (3-stage anticipation
///   + wrench lunge + crescent slash + brass cog scatter), Cast, PowerUp, Hit, Block, Victory, Revive.
/// - Full Dramatic Multi-Beat Death Collapse (stagger -> cog scatter -> knee buckle & forward slump ->
///   Dead expression + cool twilight desaturation) persisted on Combat death AND Game Over non-combat death!
/// - Full Campfire Special Animations: cozy seated firelight stance, automatic periodic tinkering/dozing quirks,
///   option Hover reactions (Heal drowsy / Smith eager perk), Heal Sleep mode (floating Zzz + blush),
///   Smith 3-strike rhythmic Great-Wrench forging sequence, Poke/Shake reaction, FlipX, and HideFlameGlow!
/// </summary>
public static class EngineerVisualsAnimator
{
    public enum RigContext
    {
        Combat,
        RestSite,
        Merchant
    }

    public enum RestHoverMode
    {
        None,
        Heal,
        Smith,
        Other
    }

    private enum ExprKind
    {
        None,
        Blink,
        Happy,
        Wince,
        Sleep,
        Dead
    }

    private enum ActionKind
    {
        None,
        Attack,
        Cast,
        PowerUp,
        Hit,
        Victory,
        Death,
        RestSmith,
        RestTinker,
        RestPoke,
        RestQuirkTinker,
        RestQuirkDoze
    }

    private struct Spring1D
    {
        public float Value;
        public float Velocity;

        public void Reset(float v)
        {
            Value = v;
            Velocity = 0f;
        }

        public float Step(float target, float stiffness, float damping, float dt)
        {
            float acc = (target - Value) * stiffness - Velocity * damping;
            Velocity += acc * dt;
            Value += Velocity * dt;
            return Value;
        }
    }

    private sealed class ArticulatedRigState
    {
        // Scene references
        public Node2D RigRoot = null!;
        public Sprite2D? Legs;
        public Node2D? Hip;
        public Node2D? TailPivot;
        public Node2D? TorsoPivot;
        public Node2D? BackHairLPivot;
        public Node2D? BackHairRPivot;
        public Node2D? RibbonLPivot;
        public Node2D? RibbonRPivot;
        public Sprite2D? WrenchCoreFlare;
        public Node2D? HeadPivot;
        public Node2D? EarLPivot;
        public Node2D? EarRPivot;
        public Node2D? AhogePivot;
        public Sprite2D? ExprOverlay;
        public ShaderMaterial? SharedMat;

        public Node2D? TorqueAura;
        public Sprite2D? OuterGear;
        public Sprite2D? InnerGear;
        public CpuParticles2D? TorqueSparks;
        public Node2D? VfxRoot;

        public Creature? BoundCreature;
        public RigContext Context;
        public Vector2 BasePos;
        public Vector2 BaseScale;
        public float FacingSign = 1f;

        // Mode flags
        public bool IsDead;
        public bool IsRelaxed;
        public bool IsRestSleeping;
        public RestHoverMode RestHover = RestHoverMode.None;
        public float TargetCampfireGlow;
        public float CurrentCampfireGlow;
        public float TargetTorqueGlow;
        public float CurrentTorqueGlow;
        public float TargetDesaturate;
        public float CurrentDesaturate;

        // Action timeline state
        public ActionKind ActiveAction = ActionKind.None;
        public float ActionTime;
        public float ActionDuration;
        public int ActionMilestone; // fires one-shot VFX beats inside an action

        // Facial expression override & natural blinking
        public ExprKind ForcedExpr = ExprKind.None;
        public float ForcedExprTimer;
        public float BlinkCooldown = 2.0f;
        public float BlinkPhase = -1f;
        public bool DoubleBlinkQueued;

        // Periodic ear twitches & campfire idle quirks
        public float EarCooldown = 2.8f;
        public float EarTimerL = -1f;
        public float EarTimerR = -1f;
        public float QuirkCooldown = 5.5f;
        public float SleepZzzTimer = 0.6f;

        // Action flash & cooldowns
        public float FlashTimer;
        public float FlashDuration = 0.2f;
        public Color FlashColor = new(1f, 0.88f, 0.96f, 1f);
        public float LastBlockVfxTime = -10f;
        public float Elapsed;

        // Spring-damper bone channels (fluid, zero robotic stiffness!)
        public Spring1D RootDx, RootDy;
        public Spring1D LegScaleY;
        public Spring1D TorsoRot;
        public Spring1D HeadRot, HeadDy;
        public Spring1D TailRot;
        public Spring1D HairRot;
        public Spring1D RibbonRot;
        public Spring1D EarLRot, EarRRot, AhogeRot;

        public float PrevTorsoRot;
        public float PrevRootDx;
        public float PrevRootDy;
    }

    private const float RestHipY = -286f;

    private static readonly Dictionary<ulong, ArticulatedRigState> RigStates = new();
    private static readonly Dictionary<Creature, NCreatureVisuals> CombatCreatureMap = new();

    private static CanvasItemMaterial? _additiveMat;
    private static CanvasItemMaterial AdditiveMaterial =>
        _additiveMat ??= new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };

    private static Texture2D? LoadExprTexture(ExprKind kind) => kind switch
    {
        ExprKind.Blink => EngineerTextureCache.Load("res://images/characters/engineer/rig/eng_expr_blink.png"),
        ExprKind.Happy => EngineerTextureCache.Load("res://images/characters/engineer/rig/eng_expr_happy.png"),
        ExprKind.Wince => EngineerTextureCache.Load("res://images/characters/engineer/rig/eng_expr_wince.png"),
        ExprKind.Sleep => EngineerTextureCache.Load("res://images/characters/engineer/rig/eng_expr_sleep.png"),
        ExprKind.Dead => EngineerTextureCache.Load("res://images/characters/engineer/rig/eng_expr_dead.png"),
        _ => null
    };

    public static void RegisterCombatCreature(Creature creature, NCreatureVisuals visuals)
    {
        if (creature == null || !GodotObject.IsInstanceValid(visuals)) return;
        CombatCreatureMap[creature] = visuals;
        Node2D? rigRoot = visuals.GetNodeOrNull<Node2D>("%Visuals");
        if (rigRoot != null && RigStates.TryGetValue(rigRoot.GetInstanceId(), out var st))
        {
            st.BoundCreature = creature;
        }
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

    public static void AttachIdleBreathing(Node2D rigRoot) => AttachLiveRig(rigRoot, isCombat: false, isRestSite: false);

    public static void AttachLiveRig(Node2D rigRoot, bool isCombat, bool isRestSite)
    {
        if (!GodotObject.IsInstanceValid(rigRoot)) return;
        ulong id = rigRoot.GetInstanceId();
        if (RigStates.ContainsKey(id)) return;

        RigContext ctx = isCombat ? RigContext.Combat : (isRestSite ? RigContext.RestSite : RigContext.Merchant);
        Node? parent = rigRoot.GetParent();

        Sprite2D? legs = rigRoot.GetNodeOrNull<Sprite2D>("Legs");
        Node2D? hip = rigRoot.GetNodeOrNull<Node2D>("Hip");
        Node2D? torsoPivot = hip?.GetNodeOrNull<Node2D>("TorsoPivot");
        Node2D? headPivot = torsoPivot?.GetNodeOrNull<Node2D>("HeadPivot");
        Sprite2D? torsoSprite = torsoPivot?.GetNodeOrNull<Sprite2D>("Torso");

        ShaderMaterial? sharedMat = (legs?.Material ?? torsoSprite?.Material ?? rigRoot.Material) as ShaderMaterial;

        Node2D? torqueAura = isCombat ? parent?.GetNodeOrNull<Node2D>("TorqueAura") : null;

        var st = new ArticulatedRigState
        {
            RigRoot = rigRoot,
            Legs = legs,
            Hip = hip,
            TailPivot = hip?.GetNodeOrNull<Node2D>("TailPivot"),
            TorsoPivot = torsoPivot,
            BackHairLPivot = torsoPivot?.GetNodeOrNull<Node2D>("BackHairLPivot"),
            BackHairRPivot = torsoPivot?.GetNodeOrNull<Node2D>("BackHairRPivot"),
            RibbonLPivot = torsoPivot?.GetNodeOrNull<Node2D>("RibbonLPivot"),
            RibbonRPivot = torsoPivot?.GetNodeOrNull<Node2D>("RibbonRPivot"),
            WrenchCoreFlare = torsoPivot?.GetNodeOrNull<Sprite2D>("WrenchCoreFlare"),
            HeadPivot = headPivot,
            EarLPivot = headPivot?.GetNodeOrNull<Node2D>("EarLPivot"),
            EarRPivot = headPivot?.GetNodeOrNull<Node2D>("EarRPivot"),
            AhogePivot = headPivot?.GetNodeOrNull<Node2D>("AhogePivot"),
            ExprOverlay = headPivot?.GetNodeOrNull<Sprite2D>("ExprOverlay"),
            SharedMat = sharedMat,
            TorqueAura = torqueAura,
            OuterGear = torqueAura?.GetNodeOrNull<Sprite2D>("OuterGear"),
            InnerGear = torqueAura?.GetNodeOrNull<Sprite2D>("InnerGear"),
            TorqueSparks = torqueAura?.GetNodeOrNull<CpuParticles2D>("TorqueSparks"),
            VfxRoot = parent?.GetNodeOrNull<Node2D>("VfxAnchor") ?? parent as Node2D ?? rigRoot,
            Context = ctx,
            BasePos = rigRoot.Position,
            BaseScale = new Vector2(Mathf.Abs(rigRoot.Scale.X), Mathf.Abs(rigRoot.Scale.Y)),
            FacingSign = rigRoot.Scale.X < 0f ? -1f : 1f,
            IsRelaxed = ctx == RigContext.Merchant,
            TargetTorqueGlow = isCombat ? 0.08f : 0.09f,
            CurrentTorqueGlow = isCombat ? 0.08f : 0.09f,
            TargetCampfireGlow = isRestSite ? 0.88f : 0f,
            CurrentCampfireGlow = isRestSite ? 0.88f : 0f,
        };

        float initLegSy = isRestSite ? 0.78f : 1.0f;
        st.LegScaleY.Reset(initLegSy);
        st.RootDx.Reset(0f);
        st.RootDy.Reset(0f);
        st.TorsoRot.Reset(isRestSite ? 4f : 0f);
        st.HeadRot.Reset(0f);
        st.HeadDy.Reset(0f);
        st.TailRot.Reset(0f);
        st.HairRot.Reset(0f);
        st.RibbonRot.Reset(0f);
        st.EarLRot.Reset(0f);
        st.EarRRot.Reset(0f);
        st.AhogeRot.Reset(0f);

        RigStates[id] = st;

        var rng = new Random();
        st.BlinkCooldown = 1.4f + (float)rng.NextDouble() * 2.2f;
        st.EarCooldown = 2.4f + (float)rng.NextDouble() * 3.2f;
        st.QuirkCooldown = 4.5f + (float)rng.NextDouble() * 3.5f;

        SceneTree? tree = rigRoot.GetTree();
        if (tree == null) return;

        Callable tick = default;
        tick = Callable.From(() =>
        {
            if (!GodotObject.IsInstanceValid(rigRoot))
            {
                RigStates.Remove(id);
                if (GodotObject.IsInstanceValid(tree) && tree.IsConnected(SceneTree.SignalName.ProcessFrame, tick))
                {
                    tree.Disconnect(SceneTree.SignalName.ProcessFrame, tick);
                }
                return;
            }
            if (!rigRoot.IsVisibleInTree()) return;

            float dt = Mathf.Clamp((float)rigRoot.GetProcessDeltaTime(), 0.001f, 0.05f);
            StepRigFrame(st, rng, dt);
        });

        tree.Connect(SceneTree.SignalName.ProcessFrame, tick);
        rigRoot.Connect(Node.SignalName.TreeExiting, Callable.From(() =>
        {
            RigStates.Remove(id);
            if (GodotObject.IsInstanceValid(tree) && tree.IsConnected(SceneTree.SignalName.ProcessFrame, tick))
            {
                tree.Disconnect(SceneTree.SignalName.ProcessFrame, tick);
            }
        }));
    }

    private static void StepRigFrame(ArticulatedRigState st, Random rng, float dt)
    {
        st.Elapsed += dt;
        float t = st.Elapsed;

        // Check low-health combat panting state (matches vanilla CharacterModel.IsLowHealth <= 30% HP!)
        bool isLowHp = false;
        if (!st.IsDead && st.Context == RigContext.Combat && st.BoundCreature != null && st.BoundCreature.MaxHp > 0)
        {
            float ratio = (float)st.BoundCreature.CurrentHp / st.BoundCreature.MaxHp;
            isLowHp = ratio > 0f && ratio <= 0.30f;
        }

        // Smooth shader parameters (Torque, Campfire flame, Death desaturate, Hit/Action flash)
        float targetTorque = st.IsDead ? 0f : st.TargetTorqueGlow;
        if (st.Context == RigContext.RestSite && st.RestHover == RestHoverMode.Smith)
        {
            targetTorque = 0.72f;
        }
        st.CurrentTorqueGlow = Mathf.Lerp(st.CurrentTorqueGlow, targetTorque, 1f - Mathf.Exp(-5.5f * dt));
        st.CurrentCampfireGlow = Mathf.Lerp(st.CurrentCampfireGlow, st.TargetCampfireGlow, 1f - Mathf.Exp(-2.8f * dt));
        st.CurrentDesaturate = Mathf.Lerp(st.CurrentDesaturate, st.TargetDesaturate, 1f - Mathf.Exp(-3.5f * dt));

        if (st.SharedMat != null)
        {
            st.SharedMat.SetShaderParameter("torque_glow", st.CurrentTorqueGlow);
            st.SharedMat.SetShaderParameter("campfire_glow", st.CurrentCampfireGlow);
            st.SharedMat.SetShaderParameter("desaturate", st.CurrentDesaturate);
            if (st.FlashTimer > 0f)
            {
                st.FlashTimer = Math.Max(0f, st.FlashTimer - dt);
                float f = st.FlashDuration > 0.001f ? st.FlashTimer / st.FlashDuration : 0f;
                st.SharedMat.SetShaderParameter("flash_color", st.FlashColor);
                st.SharedMat.SetShaderParameter("flash_amount", f);
            }
            else
            {
                st.SharedMat.SetShaderParameter("flash_amount", 0f);
            }
        }

        // ------------------------------------------------------------
        // 1. BASE POSTURE TARGETS (Combat Idle / LowHp / Relaxed / RestSite / Dead)
        // ------------------------------------------------------------
        float tRootDx = 0f, tRootDy = 0f;
        float tLegSy = 1.0f;
        float tTorsoRot = 0f;
        float tHeadRot = 0f, tHeadDy = 0f;
        float tTailRot = 0f;
        float tHairRot = 0f;
        float tRibbonRot = 0f;
        float tEarL = 0f, tEarR = 0f, tAhoge = 0f;
        float stiff = 135f, damp = 15f;

        if (st.IsDead)
        {
            // Defeated collapsed resting pose (stays cleanly on GameOver screen!)
            tRootDx = -10f;
            tRootDy = 12f;
            tLegSy = 0.48f;
            tTorsoRot = 38f;
            tHeadRot = 21f;
            tHeadDy = 8f;
            tTailRot = -30f;
            tHairRot = -22f;
            tRibbonRot = -18f;
            tEarL = -36f;
            tEarR = 36f;
            tAhoge = 14f;
            stiff = 70f;
            damp = 13f;
        }
        else if (st.Context == RigContext.RestSite && st.IsRestSleeping)
        {
            // Cozy Campfire Sleep Mode (after selecting HEAL!)
            float sb = Mathf.Sin(t * 1.15f);
            tLegSy = 0.65f + sb * 0.018f;
            tTorsoRot = 9.5f + sb * 1.8f;
            tHeadRot = 16.5f + Mathf.Sin(t * 1.15f - 0.5f) * 2.2f;
            tHeadDy = 6f + sb * 2f;
            tTailRot = -14f + Mathf.Sin(t * 0.9f) * 4.5f;
            tHairRot = -6f + Mathf.Sin(t * 1.15f - 0.6f) * 2.5f;
            tRibbonRot = -4f + Mathf.Sin(t * 1.15f - 0.8f) * 2f;
            tEarL = -24f + sb * 2f;
            tEarR = 24f - sb * 2f;
            tAhoge = Mathf.Sin(t * 1.15f) * 4f;
            stiff = 55f;
            damp = 12f;

            // Periodic floating Zzz sleep bubbles + warm restorative sparkle!
            st.SleepZzzTimer -= dt;
            if (st.SleepZzzTimer <= 0f)
            {
                st.SleepZzzTimer = 1.15f + (float)rng.NextDouble() * 0.45f;
                SpawnFloatingZzz(st);
            }
        }
        else if (st.Context == RigContext.RestSite)
        {
            // Cozy Campfire Seated Idle + Hover Reactions!
            float cb = Mathf.Sin(t * 1.75f);
            float cs = Mathf.Sin(t * 0.92f + 0.4f);
            tLegSy = 0.78f + cb * 0.018f;
            tTorsoRot = 4.0f + cs * 2.2f;
            tHeadRot = -2.0f + Mathf.Sin(t * 1.75f - 0.55f) * 2.6f;
            tHeadDy = -cb * 2.2f;
            tTailRot = Mathf.Sin(t * 1.65f) * 14f;
            tHairRot = Mathf.Sin(t * 1.75f - 0.7f) * 5.0f;
            tRibbonRot = Mathf.Sin(t * 1.95f - 0.9f) * 4.5f;
            tEarL = Mathf.Sin(t * 1.3f) * 2.5f;
            tEarR = -Mathf.Sin(t * 1.3f + 0.4f) * 2.5f;
            tAhoge = Mathf.Sin(t * 2.4f) * 5.5f;

            if (st.RestHover == RestHoverMode.Heal)
            {
                // Drowsy cozy anticipation!
                tLegSy = 0.71f + cb * 0.015f;
                tTorsoRot += 4.5f;
                tHeadRot += 10.5f;
                tEarL -= 16f;
                tEarR += 16f;
                tTailRot *= 0.45f;
            }
            else if (st.RestHover == RestHoverMode.Smith)
            {
                // Excited ready-to-forge perk!
                tLegSy = 0.87f + Mathf.Sin(t * 3.1f) * 0.022f;
                tTorsoRot = -5.5f + Mathf.Sin(t * 3.1f) * 2.0f;
                tHeadRot = -5.0f;
                tEarL += 10f;
                tEarR -= 10f;
                tTailRot = Mathf.Sin(t * 3.4f) * 19f;
            }
            else if (st.RestHover == RestHoverMode.Other)
            {
                tHeadRot = -11.5f;
                tEarL += 7f;
                tEarR -= 7f;
            }
            else if (st.ActiveAction == ActionKind.None)
            {
                // Automatic charming campfire idle quirks every ~6-9s!
                st.QuirkCooldown -= dt;
                if (st.QuirkCooldown <= 0f)
                {
                    st.QuirkCooldown = 6.5f + (float)rng.NextDouble() * 4.0f;
                    if (rng.NextDouble() < 0.55)
                    {
                        StartAction(st, ActionKind.RestQuirkTinker, 1.45f);
                    }
                    else
                    {
                        StartAction(st, ActionKind.RestQuirkDoze, 2.35f);
                    }
                }
            }
        }
        else if (isLowHp)
        {
            // Official vanilla-parity low_health_loop: crouched heavy panting!
            float p = Mathf.Sin(t * 3.85f);
            tLegSy = 0.93f + p * 0.024f;
            tTorsoRot = 6.5f + p * 2.4f;
            tHeadRot = 7.5f + Mathf.Sin(t * 3.85f - 0.5f) * 2.8f;
            tHeadDy = 4f - p * 2.5f;
            tTailRot = -15f + Mathf.Sin(t * 2.2f) * 5.5f;
            tHairRot = -4f + Mathf.Sin(t * 3.85f - 0.8f) * 4.5f;
            tRibbonRot = Mathf.Sin(t * 3.85f - 1.0f) * 3.5f;
            tEarL = -16f + p * 3f;
            tEarR = 16f - p * 3f;
            tAhoge = Mathf.Sin(t * 3.85f) * 6f;
        }
        else if (st.IsRelaxed)
        {
            // Official vanilla-parity relaxed_loop (Merchant & post-Victory!)
            float b = Mathf.Sin(t * 1.70f);
            float s = Mathf.Sin(t * 0.88f);
            tLegSy = 0.995f + b * 0.015f;
            tTorsoRot = s * 2.4f;
            tHeadRot = -3.0f + Mathf.Sin(t * 1.70f - 0.5f) * 2.6f;
            tHeadDy = -b * 2.5f;
            tTailRot = Mathf.Sin(t * 1.95f) * 16f;
            tHairRot = Mathf.Sin(t * 1.85f - 0.7f) * 5.5f;
            tRibbonRot = Mathf.Sin(t * 2.05f - 0.9f) * 5.0f;
            tEarL = Mathf.Sin(t * 1.4f) * 2.5f;
            tEarR = -Mathf.Sin(t * 1.4f + 0.5f) * 2.5f;
            tAhoge = Mathf.Sin(t * 2.5f) * 6.0f;
        }
        else
        {
            // Lively energetic Combat Idle (grounded knees + independent torso + delayed head + flowing tail/hair!)
            float b = Mathf.Sin(t * 2.55f);
            float s = Mathf.Sin(t * 1.28f + 0.3f);
            tLegSy = 0.985f + b * 0.022f;
            tTorsoRot = s * 2.8f + b * 1.0f;
            tHeadRot = -s * 1.8f + Mathf.Sin(t * 2.55f - 0.65f) * 2.4f;
            tHeadDy = -b * 3.0f;
            tTailRot = Mathf.Sin(t * 2.35f) * 17.5f;
            tHairRot = Mathf.Sin(t * 2.55f - 0.75f) * 6.8f;
            tRibbonRot = Mathf.Sin(t * 2.75f - 0.95f) * 6.5f;
            tEarL = Mathf.Sin(t * 1.8f) * 2.8f;
            tEarR = -Mathf.Sin(t * 1.8f + 0.6f) * 2.8f;
            tAhoge = Mathf.Sin(t * 3.1f) * 7.5f;
        }

        // ------------------------------------------------------------
        // 2. ACTIVE CHOREOGRAPHED ACTION TIMELINES (Anticipation -> Impact -> Follow-through!)
        // ------------------------------------------------------------
        if (st.ActiveAction != ActionKind.None)
        {
            st.ActionTime += dt;
            float u = st.ActionDuration > 0.001f ? st.ActionTime / st.ActionDuration : 1f;
            if (u >= 1f)
            {
                if (st.ActiveAction == ActionKind.Death)
                {
                    // Stay dead in collapsed pose!
                    st.ActiveAction = ActionKind.None;
                }
                else
                {
                    st.ActiveAction = ActionKind.None;
                }
            }
            else
            {
                stiff = 260f;
                damp = 19f;
                switch (st.ActiveAction)
                {
                    case ActionKind.Attack:
                    {
                        if (u < 0.24f)
                        {
                            // Stage 1: Coiled wind-up anticipation
                            float p = u / 0.24f;
                            tRootDx = -18f * p;
                            tLegSy = Mathf.Lerp(1.0f, 0.88f, p);
                            tTorsoRot = -17f * p;
                            tHeadRot = 11f * p;
                            tTailRot = -22f * p;
                            tEarL = -10f * p;
                            tEarR = 10f * p;
                        }
                        else if (u < 0.56f)
                        {
                            // Stage 2: Explosive forward Great-Wrench smash lunge!
                            if (st.ActionMilestone < 1)
                            {
                                st.ActionMilestone = 1;
                                SpawnAttackVfx(st.VfxRoot);
                            }
                            float p = (u - 0.24f) / 0.32f;
                            float snap = 1f - (1f - p) * (1f - p);
                            tRootDx = Mathf.Lerp(-18f, 58f, snap);
                            tRootDy = -8f * Mathf.Sin(p * Mathf.Pi);
                            tLegSy = Mathf.Lerp(0.88f, 0.96f, snap);
                            tTorsoRot = Mathf.Lerp(-17f, 22f, snap);
                            tHeadRot = Mathf.Lerp(11f, -12f, snap);
                            tTailRot = 26f * snap;
                            tEarL = -16f * snap;
                            tEarR = 14f * snap;
                        }
                        else
                        {
                            // Stage 3: Smooth elastic recovery
                            float p = (u - 0.56f) / 0.44f;
                            float ease = 1f - p * p;
                            tRootDx = 58f * ease;
                            tTorsoRot = 22f * ease;
                            tHeadRot = -12f * ease;
                            stiff = 155f;
                            damp = 15f;
                        }
                        break;
                    }
                    case ActionKind.Cast:
                    case ActionKind.PowerUp:
                    {
                        bool isPow = st.ActiveAction == ActionKind.PowerUp;
                        float lift = isPow ? -32f : -16f;
                        float arc = Mathf.Sin(u * Mathf.Pi);
                        tRootDy = lift * arc;
                        tLegSy = 1.0f + (isPow ? 0.06f : 0.03f) * arc;
                        tTorsoRot = (isPow ? -9f : -6f) * arc;
                        tHeadRot = (isPow ? -10f : -6f) * arc;
                        tEarL = 12f * arc;
                        tEarR = -12f * arc;
                        tHairRot = (isPow ? -20f : -12f) * arc;
                        tTailRot = (isPow ? -24f : -15f) * arc;
                        break;
                    }
                    case ActionKind.Hit:
                    {
                        if (u < 0.32f)
                        {
                            float p = u / 0.32f;
                            tRootDx = -30f * p;
                            tLegSy = Mathf.Lerp(1.0f, 0.92f, p);
                            tTorsoRot = -16f * p;
                            tHeadRot = -11f * p;
                            tEarL = -28f * p;
                            tEarR = 28f * p;
                            tTailRot = 24f * p;
                        }
                        else
                        {
                            float p = (u - 0.32f) / 0.68f;
                            float decay = Mathf.Exp(-p * 3.5f) * Mathf.Cos(p * Mathf.Pi * 1.5f);
                            tRootDx = -24f * decay;
                            tTorsoRot = -14f * decay;
                            tHeadRot = -9f * decay;
                            tEarL = -22f * Math.Max(0f, 1f - p * 1.3f);
                            tEarR = 22f * Math.Max(0f, 1f - p * 1.3f);
                        }
                        break;
                    }
                    case ActionKind.Victory:
                    {
                        // Adorable double celebration hop!
                        float hopWave = Mathf.Abs(Mathf.Sin(u * Mathf.Pi * 2f));
                        tRootDy = -44f * hopWave;
                        tLegSy = 0.96f + 0.08f * hopWave;
                        tTorsoRot = Mathf.Sin(u * Mathf.Pi * 4f) * 5.5f;
                        tHeadRot = -9f * hopWave;
                        tEarL = 12f * hopWave;
                        tEarR = -12f * hopWave;
                        tTailRot = Mathf.Sin(u * Mathf.Pi * 6f) * 26f;
                        break;
                    }
                    case ActionKind.Death:
                    {
                        // 3-beat cinematic collapse: Mortal hit -> Cog scatter & drop to knees -> Final slump!
                        if (u < 0.20f)
                        {
                            float p = u / 0.20f;
                            tRootDx = -24f * p;
                            tRootDy = -6f * Mathf.Sin(p * Mathf.Pi);
                            tLegSy = Mathf.Lerp(1.0f, 0.88f, p);
                            tTorsoRot = -15f * p;
                            tHeadRot = -12f * p;
                            tEarL = -30f * p;
                            tEarR = 30f * p;
                            tTailRot = 25f * p;
                        }
                        else if (u < 0.62f)
                        {
                            if (st.ActionMilestone < 1)
                            {
                                st.ActionMilestone = 1;
                                SpawnDeathCogScatter(st.VfxRoot);
                            }
                            float p = (u - 0.20f) / 0.42f;
                            float e = p * p;
                            tRootDx = Mathf.Lerp(-24f, -10f, p);
                            tRootDy = Mathf.Lerp(0f, 12f, e);
                            tLegSy = Mathf.Lerp(0.88f, 0.48f, e);
                            tTorsoRot = Mathf.Lerp(-15f, 38f, e);
                            tHeadRot = Mathf.Lerp(-12f, 22f, e);
                            tHeadDy = 8f * e;
                            tEarL = -36f;
                            tEarR = 36f;
                            tTailRot = Mathf.Lerp(25f, -30f, e);
                        }
                        else
                        {
                            if (st.ActionMilestone < 2)
                            {
                                st.ActionMilestone = 2;
                                st.ForcedExpr = ExprKind.Dead;
                                st.ForcedExprTimer = 99999f;
                                SpawnDeathWisps(st.VfxRoot);
                            }
                            // Subtle ground settle thud bounce
                            float p = (u - 0.62f) / 0.38f;
                            float thud = Mathf.Sin(p * Mathf.Pi) * Mathf.Exp(-p * 3.5f);
                            tRootDx = -10f;
                            tRootDy = 12f - 5f * thud;
                            tLegSy = 0.48f;
                            tTorsoRot = 38f + 4f * thud;
                            tHeadRot = 21f + 5f * thud;
                            tHeadDy = 8f;
                            tEarL = -36f;
                            tEarR = 36f;
                            tTailRot = -30f;
                            stiff = 95f;
                            damp = 16f;
                        }
                        break;
                    }
                    case ActionKind.RestSmith:
                    {
                        // 3-strike rhythmic Great-Wrench forging animation (beats at 0.16, 0.46, 0.76) + proud finale!
                        if (u < 0.82f)
                        {
                            float cycle = (u / 0.82f) * 3.0f;
                            int beatIdx = (int)cycle;
                            float frac = cycle - beatIdx;
                            if (frac < 0.42f)
                            {
                                // Raise wrench up!
                                float p = frac / 0.42f;
                                tLegSy = Mathf.Lerp(0.82f, 0.94f, p);
                                tTorsoRot = Mathf.Lerp(6f, -19f, p);
                                tHeadRot = 10f * p;
                                tEarL = 10f * p;
                                tEarR = -10f * p;
                            }
                            else
                            {
                                // SLAM wrench down onto anvil with golden spark burst!
                                if (st.ActionMilestone <= beatIdx)
                                {
                                    st.ActionMilestone = beatIdx + 1;
                                    TriggerFlash(st, new Color(1.0f, 0.88f, 0.56f, 1f), 0.16f);
                                    SpawnSmithAnvilHitVfx(st.VfxRoot, isFinalHit: beatIdx == 2);
                                }
                                float p = (frac - 0.42f) / 0.58f;
                                float smash = Mathf.Sin(Mathf.Min(1f, p * 1.8f) * Mathf.Pi * 0.5f);
                                tLegSy = Mathf.Lerp(0.94f, 0.76f, smash);
                                tTorsoRot = Mathf.Lerp(-19f, 22f, smash);
                                tHeadRot = -10f * smash;
                                tTailRot = 24f * smash;
                            }
                        }
                        else
                        {
                            // Proud happy finale!
                            if (st.ActionMilestone < 4)
                            {
                                st.ActionMilestone = 4;
                                SetForcedExpr(st, ExprKind.Happy, 1.35f);
                                SpawnStarBurst(st.VfxRoot, new Vector2(0f, -40f), 20, 180f, new Color(1.0f, 0.88f, 0.54f, 1f));
                            }
                            float p = (u - 0.82f) / 0.18f;
                            float hop = Mathf.Sin(p * Mathf.Pi);
                            tRootDy = -22f * hop;
                            tLegSy = 0.84f;
                            tTorsoRot = -4f * hop;
                            tHeadRot = -8f * hop;
                            tEarL = 12f * hop;
                            tEarR = -12f * hop;
                        }
                        break;
                    }
                    case ActionKind.RestTinker:
                    {
                        float hop = Mathf.Sin(u * Mathf.Pi);
                        tRootDy = -24f * hop;
                        tLegSy = 0.82f + 0.06f * hop;
                        tTorsoRot = Mathf.Sin(u * Mathf.Pi * 2f) * 10f;
                        tHeadRot = -9f * hop;
                        tEarL = 12f * hop;
                        tEarR = -12f * hop;
                        tTailRot = Mathf.Sin(u * Mathf.Pi * 4f) * 22f;
                        break;
                    }
                    case ActionKind.RestPoke:
                    {
                        float hop = Mathf.Sin(u * Mathf.Pi);
                        tRootDy = -30f * hop;
                        tLegSy = 0.86f;
                        tTorsoRot = -7f * Mathf.Sin(u * Mathf.Pi * 2f);
                        tHeadRot = -11f * hop;
                        tEarL = (u < 0.35f ? -24f : 14f) * hop;
                        tEarR = (u < 0.35f ? 24f : -14f) * hop;
                        tTailRot = 24f * hop;
                        if (u > 0.32f && st.ActionMilestone < 1)
                        {
                            st.ActionMilestone = 1;
                            SetForcedExpr(st, ExprKind.Happy, 0.85f);
                        }
                        break;
                    }
                    case ActionKind.RestQuirkTinker:
                    {
                        // Playful little campfire wrench tuning tap!
                        float wave = Mathf.Sin(u * Mathf.Pi * 2f);
                        tLegSy = 0.78f + 0.03f * Mathf.Abs(wave);
                        tTorsoRot = 3f - 8f * wave;
                        tHeadRot = -9f * Mathf.Sin(u * Mathf.Pi);
                        tEarL = 8f * Mathf.Sin(u * Mathf.Pi);
                        tEarR = -8f * Mathf.Sin(u * Mathf.Pi);
                        if (u > 0.35f && st.ActionMilestone < 1)
                        {
                            st.ActionMilestone = 1;
                            SpawnDirectionalSparks(st.VfxRoot, new Vector2(80f * st.FacingSign, -70f),
                                new Vector2(0.4f * st.FacingSign, -1f), 7, 130f,
                                new Color(1.0f, 0.88f, 0.56f, 1f), new Color(1.0f, 0.68f, 0.94f, 0f));
                        }
                        if (u > 0.65f && st.ActionMilestone < 2)
                        {
                            st.ActionMilestone = 2;
                            SetForcedExpr(st, ExprKind.Happy, 0.75f);
                        }
                        break;
                    }
                    case ActionKind.RestQuirkDoze:
                    {
                        // Cute drowsy campfire nod-off then startled wake-up!
                        if (u < 0.72f)
                        {
                            float p = u / 0.72f;
                            float nod = Mathf.Sin(p * Mathf.Pi * 0.5f);
                            tLegSy = Mathf.Lerp(0.78f, 0.70f, nod);
                            tTorsoRot = 4f + 7f * nod;
                            tHeadRot = 17f * nod;
                            tHeadDy = 5f * nod;
                            tEarL = -20f * nod;
                            tEarR = 20f * nod;
                            if (p > 0.25f && st.ActionMilestone < 1)
                            {
                                st.ActionMilestone = 1;
                                SetForcedExpr(st, ExprKind.Sleep, 1.15f);
                                SpawnFloatingZzz(st);
                            }
                        }
                        else
                        {
                            // Cute sudden wake-up jerk + double ear perk!
                            if (st.ActionMilestone < 2)
                            {
                                st.ActionMilestone = 2;
                                st.ForcedExpr = ExprKind.None;
                                st.ForcedExprTimer = 0f;
                                st.EarTimerL = 0f;
                                st.EarTimerR = 0.05f;
                            }
                            float p = (u - 0.72f) / 0.28f;
                            float jolt = Mathf.Sin(p * Mathf.Pi);
                            tRootDy = -12f * jolt;
                            tHeadRot = -8f * jolt;
                            tEarL = 14f * jolt;
                            tEarR = -14f * jolt;
                        }
                        break;
                    }
                }
            }
        }

        // ------------------------------------------------------------
        // 3. PERIODIC CAT-EAR TWITCHES
        // ------------------------------------------------------------
        if (!st.IsDead && !st.IsRestSleeping)
        {
            st.EarCooldown -= dt;
            if (st.EarCooldown <= 0f && st.EarTimerL < 0f && st.EarTimerR < 0f)
            {
                st.EarCooldown = 3.2f + (float)rng.NextDouble() * 4.2f;
                int pick = rng.Next(3);
                if (pick == 0) st.EarTimerL = 0f;
                else if (pick == 1) st.EarTimerR = 0f;
                else { st.EarTimerL = 0f; st.EarTimerR = 0.05f; }
            }
        }
        float EvalEarFlick(ref float timer, float sign)
        {
            if (timer < 0f) return 0f;
            timer += dt;
            const float dur = 0.26f;
            if (timer >= dur) { timer = -1f; return 0f; }
            float p = timer / dur;
            return sign * Mathf.Sin(p * Mathf.Pi * 2f) * Mathf.Exp(-p * 3.2f) * 18f;
        }
        if (!st.IsDead)
        {
            tEarL += EvalEarFlick(ref st.EarTimerL, -1f);
            tEarR += EvalEarFlick(ref st.EarTimerR, 1f);
        }

        // ------------------------------------------------------------
        // 4. SPRING-DAMPER INTEGRATION + TRUE SECONDARY MOTION INERTIA!
        // ------------------------------------------------------------
        float rdx = st.RootDx.Step(tRootDx, stiff, damp, dt);
        float rdy = st.RootDy.Step(tRootDy, stiff, damp, dt);
        float lsy = Mathf.Clamp(st.LegScaleY.Step(tLegSy, stiff, damp, dt), 0.42f, 1.15f);
        float trot = st.TorsoRot.Step(tTorsoRot, stiff, damp, dt);

        // Compute torso & root linear velocity for real secondary inertia on hair, tail, ribbons, head & ahoge!
        float torsoVel = (trot - st.PrevTorsoRot) / dt;
        float rootVelX = (rdx - st.PrevRootDx) / dt;
        float rootVelY = (rdy - st.PrevRootDy) / dt;
        st.PrevTorsoRot = trot;
        st.PrevRootDx = rdx;
        st.PrevRootDy = rdy;

        float hairInertia = Mathf.Clamp(-torsoVel * 0.085f - rootVelX * 0.032f, -24f, 24f);
        float tailInertia = Mathf.Clamp(torsoVel * 0.09f - rootVelX * 0.035f, -26f, 26f);
        float headInertia = Mathf.Clamp(-torsoVel * 0.035f, -10f, 10f);
        float ahogeInertia = Mathf.Clamp(-torsoVel * 0.11f - rootVelY * 0.045f, -25f, 25f);

        float hrot = st.HeadRot.Step(tHeadRot + headInertia, stiff * 0.85f, damp * 0.90f, dt);
        float hdy = st.HeadDy.Step(tHeadDy, stiff * 0.85f, damp * 0.90f, dt);
        float tail = st.TailRot.Step(tTailRot + tailInertia, 85f, 10f, dt);
        float hair = st.HairRot.Step(tHairRot + hairInertia, 78f, 9.5f, dt);
        float rib = st.RibbonRot.Step(tRibbonRot + hairInertia * 0.8f, 82f, 9.5f, dt);
        float el = st.EarLRot.Step(tEarL + ahogeInertia * 0.35f, 155f, 13f, dt);
        float er = st.EarRRot.Step(tEarR - ahogeInertia * 0.35f, 155f, 13f, dt);
        float ah = st.AhogeRot.Step(tAhoge + ahogeInertia, 120f, 8.5f, dt);

        // ------------------------------------------------------------
        // 5. APPLY CRISP HIERARCHICAL BONE TRANSFORMS (ZERO WAIST GAP!)
        // ------------------------------------------------------------
        st.RigRoot.Position = st.BasePos + new Vector2(rdx * st.FacingSign, rdy);
        st.RigRoot.Scale = new Vector2(st.BaseScale.X * st.FacingSign, st.BaseScale.Y);

        if (st.Legs != null)
        {
            // Subtle knee-bend squash-stretch anchored right at boots (0, 0)!
            float legSx = 1.0f + (1.0f - lsy) * 0.22f;
            st.Legs.Scale = new Vector2(legSx, lsy);
        }
        if (st.Hip != null)
        {
            // Mathematically locked to thigh top: ZERO waist separation possible!
            st.Hip.Position = new Vector2(0f, RestHipY * lsy);
        }
        if (st.TailPivot != null) st.TailPivot.RotationDegrees = tail;
        if (st.TorsoPivot != null) st.TorsoPivot.RotationDegrees = trot;
        if (st.BackHairLPivot != null) st.BackHairLPivot.RotationDegrees = hair;
        if (st.BackHairRPivot != null) st.BackHairRPivot.RotationDegrees = -hair * 0.72f;
        if (st.RibbonLPivot != null) st.RibbonLPivot.RotationDegrees = rib;
        if (st.RibbonRPivot != null) st.RibbonRPivot.RotationDegrees = -rib * 0.85f;
        if (st.HeadPivot != null)
        {
            st.HeadPivot.Position = new Vector2(-2f, -264f + hdy);
            st.HeadPivot.RotationDegrees = hrot;
        }
        if (st.EarLPivot != null) st.EarLPivot.RotationDegrees = el;
        if (st.EarRPivot != null) st.EarRPivot.RotationDegrees = er;
        if (st.AhogePivot != null) st.AhogePivot.RotationDegrees = ah;

        // Great-Wrench ✦ star-core flare locked directly onto the moving wrench head!
        if (st.WrenchCoreFlare != null)
        {
            float tg = st.CurrentTorqueGlow;
            float pulse = 0.5f + 0.5f * Mathf.Sin(t * (3.2f + tg * 4.5f));
            float a = st.IsDead ? 0f : (0.28f + 0.22f * pulse + 0.42f * tg);
            float sc = 0.44f + 0.14f * pulse + 0.34f * tg;
            st.WrenchCoreFlare.Scale = new Vector2(sc, sc);
            st.WrenchCoreFlare.Rotation = Mathf.Sin(t * 1.1f) * 0.18f;
            st.WrenchCoreFlare.Modulate = new Color(1.0f, 0.82f + 0.12f * tg, 0.94f - 0.24f * tg, a);
        }

        // ------------------------------------------------------------
        // 6. CRISP ANIME FACIAL EXPRESSION OVERLAY (6 EXPRESSIONS!)
        // ------------------------------------------------------------
        ExprKind showExpr = ExprKind.None;
        float exprAlpha = 0f;

        if (st.IsDead)
        {
            showExpr = (st.ActiveAction == ActionKind.Death && st.ActionTime < 0.55f) ? ExprKind.Wince : ExprKind.Dead;
            exprAlpha = 1f;
        }
        else if (st.IsRestSleeping)
        {
            showExpr = ExprKind.Sleep;
            exprAlpha = 1f;
        }
        else if (st.ForcedExpr != ExprKind.None && st.ForcedExprTimer > 0f)
        {
            st.ForcedExprTimer = Math.Max(0f, st.ForcedExprTimer - dt);
            showExpr = st.ForcedExpr;
            exprAlpha = Mathf.Clamp(st.ForcedExprTimer > 0.08f ? 1f : st.ForcedExprTimer / 0.08f, 0f, 1f);
            if (st.ForcedExprTimer <= 0f) st.ForcedExpr = ExprKind.None;
        }
        else if (st.Context == RigContext.RestSite && st.RestHover == RestHoverMode.Heal)
        {
            showExpr = ExprKind.Sleep;
            exprAlpha = 0.85f;
        }
        else
        {
            // Natural anime blinking with occasional double-blink
            if (st.BlinkPhase >= 0f)
            {
                st.BlinkPhase += dt;
                const float closeDur = 0.055f;
                const float holdDur = 0.045f;
                const float openDur = 0.095f;
                float total = closeDur + holdDur + openDur;
                showExpr = ExprKind.Blink;
                if (st.BlinkPhase < closeDur) exprAlpha = st.BlinkPhase / closeDur;
                else if (st.BlinkPhase < closeDur + holdDur) exprAlpha = 1f;
                else if (st.BlinkPhase < total) exprAlpha = 1f - (st.BlinkPhase - closeDur - holdDur) / openDur;
                else
                {
                    exprAlpha = 0f;
                    st.BlinkPhase = -1f;
                    if (st.DoubleBlinkQueued)
                    {
                        st.DoubleBlinkQueued = false;
                        st.BlinkCooldown = 0.12f;
                    }
                    else
                    {
                        st.BlinkCooldown = 2.6f + (float)rng.NextDouble() * 3.6f;
                        st.DoubleBlinkQueued = rng.NextDouble() < 0.24;
                    }
                }
            }
            else
            {
                st.BlinkCooldown -= dt;
                if (st.BlinkCooldown <= 0f) st.BlinkPhase = 0f;
            }
        }

        if (st.ExprOverlay != null)
        {
            if (showExpr != ExprKind.None && exprAlpha > 0.01f)
            {
                Texture2D? tex = LoadExprTexture(showExpr);
                if (tex != null)
                {
                    if (st.ExprOverlay.Texture != tex) st.ExprOverlay.Texture = tex;
                    st.ExprOverlay.Visible = true;
                    st.ExprOverlay.Modulate = new Color(1f, 1f, 1f, exprAlpha);
                }
            }
            else
            {
                st.ExprOverlay.Visible = false;
            }
        }

        // ------------------------------------------------------------
        // 7. DYNAMIC TORQUE-REACTIVE HOLOGRAPHIC CLOCKWORK AURA (COMBAT)
        // ------------------------------------------------------------
        if (st.Context == RigContext.Combat && st.TorqueAura != null && GodotObject.IsInstanceValid(st.TorqueAura))
        {
            float tg = st.CurrentTorqueGlow;
            float spinSpeed = st.IsDead ? 0f : (0.30f + tg * 1.95f);
            float breathe = 1.0f + 0.03f * Mathf.Sin(t * 2.55f);

            if (st.OuterGear != null && GodotObject.IsInstanceValid(st.OuterGear))
            {
                st.OuterGear.Rotation += dt * spinSpeed;
                float s = (0.48f + 0.16f * tg) * breathe;
                st.OuterGear.Scale = new Vector2(s, s);
                float a = st.IsDead ? 0f : (0.12f + 0.56f * tg);
                st.OuterGear.Modulate = new Color(0.90f, 0.54f + 0.18f * tg, 1.0f, a);
            }
            if (st.InnerGear != null && GodotObject.IsInstanceValid(st.InnerGear))
            {
                st.InnerGear.Rotation -= dt * spinSpeed * 1.48f;
                float s = (0.64f + 0.22f * tg) * breathe;
                st.InnerGear.Scale = new Vector2(s, s);
                float a = st.IsDead ? 0f : (0.10f + 0.60f * tg);
                st.InnerGear.Modulate = new Color(1.0f, 0.80f + 0.12f * tg, 0.56f, a);
            }
            if (st.TorqueSparks != null && GodotObject.IsInstanceValid(st.TorqueSparks))
            {
                st.TorqueSparks.Emitting = !st.IsDead;
                st.TorqueSparks.SpeedScale = 0.75f + tg * 1.35f;
                st.TorqueSparks.Modulate = new Color(1f, 1f, 1f, 0.35f + 0.65f * tg);
            }
        }
    }

    // ============================================================
    // PUBLIC TRIGGERS & ENGINE HOOK API
    // ============================================================

    private static ArticulatedRigState? EnsureState(Node2D rigRoot, bool isCombat, bool isRestSite)
    {
        if (!GodotObject.IsInstanceValid(rigRoot)) return null;
        if (!RigStates.TryGetValue(rigRoot.GetInstanceId(), out var st))
        {
            AttachLiveRig(rigRoot, isCombat, isRestSite);
            RigStates.TryGetValue(rigRoot.GetInstanceId(), out st);
        }
        return st;
    }

    private static void StartAction(ArticulatedRigState st, ActionKind kind, float duration)
    {
        st.ActiveAction = kind;
        st.ActionTime = 0f;
        st.ActionDuration = duration;
        st.ActionMilestone = 0;
    }

    private static void SetForcedExpr(ArticulatedRigState st, ExprKind expr, float duration)
    {
        st.ForcedExpr = expr;
        st.ForcedExprTimer = duration;
    }

    private static void TriggerFlash(ArticulatedRigState st, Color color, float duration)
    {
        st.FlashColor = color;
        st.FlashDuration = duration;
        st.FlashTimer = duration;
    }

    public static void SetTorqueVisual(NCreatureVisuals? visuals, int torqueStacks)
    {
        if (visuals == null || !GodotObject.IsInstanceValid(visuals)) return;
        Node2D? rigRoot = visuals.GetNodeOrNull<Node2D>("%Visuals");
        if (rigRoot != null && RigStates.TryGetValue(rigRoot.GetInstanceId(), out var st))
        {
            st.TargetTorqueGlow = torqueStacks <= 0 ? 0.08f : Mathf.Clamp(0.14f + torqueStacks * 0.095f, 0.14f, 1.0f);
        }
    }

    public static void SetFacingFlipped(Node2D rigRoot, bool flipped)
    {
        var st = EnsureState(rigRoot, isCombat: false, isRestSite: true);
        if (st == null) return;
        st.FacingSign = flipped ? -1f : 1f;
    }

    public static void SetCampfireFlame(Node2D rigRoot, bool lit)
    {
        var st = EnsureState(rigRoot, isCombat: false, isRestSite: true);
        if (st == null) return;
        st.TargetCampfireGlow = lit ? 0.88f : 0f;
    }

    public static void SetRestSiteHover(Node2D rigRoot, string? optionId)
    {
        var st = EnsureState(rigRoot, isCombat: false, isRestSite: true);
        if (st == null || st.IsRestSleeping || st.IsDead) return;
        if (string.IsNullOrEmpty(optionId))
        {
            st.RestHover = RestHoverMode.None;
            return;
        }
        string id = optionId.ToUpperInvariant();
        if (id == "HEAL") st.RestHover = RestHoverMode.Heal;
        else if (id == "SMITH")
        {
            if (st.RestHover != RestHoverMode.Smith)
            {
                st.EarTimerL = 0f;
                st.EarTimerR = 0.04f;
                SpawnDirectionalSparks(st.VfxRoot, new Vector2(85f * st.FacingSign, -75f),
                    new Vector2(0.3f * st.FacingSign, -1f), 8, 150f,
                    new Color(1.0f, 0.88f, 0.54f, 1f), new Color(1.0f, 0.65f, 0.94f, 0f));
            }
            st.RestHover = RestHoverMode.Smith;
        }
        else
        {
            st.RestHover = RestHoverMode.Other;
        }
    }

    public static void PlayRestSiteOption(Node2D rigRoot, string? optionId)
    {
        var st = EnsureState(rigRoot, isCombat: false, isRestSite: true);
        if (st == null || st.IsDead) return;

        string id = (optionId ?? "").ToUpperInvariant();
        st.RestHover = RestHoverMode.None;

        if (id == "HEAL")
        {
            st.IsRestSleeping = true;
            st.ActiveAction = ActionKind.None;
            st.SleepZzzTimer = 0.25f;
            TriggerFlash(st, new Color(1.0f, 0.84f, 0.68f, 1f), 0.45f);
            SpawnStarBurst(st.VfxRoot, new Vector2(0f, -20f), 16, 120f, new Color(1.0f, 0.86f, 0.62f, 1f));
            SpawnFloatingZzz(st);
        }
        else if (id == "SMITH")
        {
            if (st.ActiveAction == ActionKind.RestSmith && st.ActionTime < 0.8f) return;
            st.IsRestSleeping = false;
            StartAction(st, ActionKind.RestSmith, 1.38f);
        }
        else
        {
            st.IsRestSleeping = false;
            SetForcedExpr(st, ExprKind.Happy, 0.95f);
            TriggerFlash(st, new Color(1.0f, 0.86f, 0.60f, 1f), 0.35f);
            StartAction(st, ActionKind.RestTinker, 0.65f);
            SpawnCastVfx(st.VfxRoot, isPowerUp: false);
        }
    }

    public static void PlayRestSiteReaction(Node2D rigRoot) => PlayRestSiteOption(rigRoot, null);

    public static void PlayRestSitePoke(Node2D rigRoot)
    {
        var st = EnsureState(rigRoot, isCombat: false, isRestSite: true);
        if (st == null || st.IsDead) return;
        st.IsRestSleeping = false;
        SetForcedExpr(st, ExprKind.Wince, 0.22f);
        TriggerFlash(st, new Color(1.0f, 0.84f, 0.96f, 1f), 0.24f);
        StartAction(st, ActionKind.RestPoke, 0.56f);
        SpawnStarBurst(st.VfxRoot, new Vector2(0f, -65f), 12, 145f, new Color(1.0f, 0.78f, 0.94f, 1f));
    }

    public static void PlayTriggerOnRig(Node2D rigRoot, string trigger, bool isCombat = true)
    {
        var st = EnsureState(rigRoot, isCombat: isCombat, isRestSite: false);
        if (st == null) return;

        switch (trigger)
        {
            case "Attack":
                if (st.IsDead) return;
                st.IsRelaxed = false;
                TriggerFlash(st, new Color(1.0f, 0.88f, 0.58f, 1f), 0.22f);
                StartAction(st, ActionKind.Attack, 0.48f);
                break;

            case "Cast":
                if (st.IsDead) return;
                st.IsRelaxed = false;
                TriggerFlash(st, new Color(0.98f, 0.72f, 1.0f, 1f), 0.28f);
                SpawnCastVfx(st.VfxRoot, isPowerUp: false);
                StartAction(st, ActionKind.Cast, 0.42f);
                break;

            case "PowerUp":
                if (st.IsDead) return;
                st.IsRelaxed = false;
                SetForcedExpr(st, ExprKind.Happy, 0.42f);
                TriggerFlash(st, new Color(1.0f, 0.88f, 0.56f, 1f), 0.42f);
                SpawnCastVfx(st.VfxRoot, isPowerUp: true);
                StartAction(st, ActionKind.PowerUp, 0.52f);
                break;

            case "Hit":
                if (st.IsDead) return;
                SetForcedExpr(st, ExprKind.Wince, 0.34f);
                TriggerFlash(st, new Color(1.0f, 0.48f, 0.62f, 1f), 0.22f);
                SpawnHitSparks(st.VfxRoot);
                StartAction(st, ActionKind.Hit, 0.38f);
                break;

            case "Block":
                if (st.IsDead) return;
                if (st.Elapsed - st.LastBlockVfxTime < 0.26f) return;
                st.LastBlockVfxTime = st.Elapsed;
                TriggerFlash(st, new Color(0.92f, 0.68f, 1.0f, 1f), 0.18f);
                st.LegScaleY.Velocity -= 1.2f;
                st.TorsoRot.Velocity -= 55f;
                SpawnBlockAegisVfx(st.VfxRoot);
                break;

            case "Dead":
            case "die":
            case "Die":
                if (st.IsDead) return;
                st.IsDead = true;
                st.IsRestSleeping = false;
                st.TargetDesaturate = 0.55f;
                SetForcedExpr(st, ExprKind.Wince, 0.55f);
                TriggerFlash(st, new Color(1.0f, 0.42f, 0.58f, 1f), 0.32f);
                StartAction(st, ActionKind.Death, 1.05f);
                break;

            case "DeadImmediate":
                // Used if GameOver screen spawns a brand-new visuals node on non-combat death -> play fast dramatic collapse!
                if (st.IsDead) return;
                st.IsDead = true;
                st.IsRestSleeping = false;
                st.TargetDesaturate = 0.55f;
                SetForcedExpr(st, ExprKind.Wince, 0.40f);
                TriggerFlash(st, new Color(1.0f, 0.42f, 0.58f, 1f), 0.28f);
                StartAction(st, ActionKind.Death, 0.85f);
                break;

            case "Victory":
                if (st.IsDead) return;
                st.IsRelaxed = true;
                SetForcedExpr(st, ExprKind.Happy, 1.35f);
                TriggerFlash(st, new Color(1.0f, 0.90f, 0.62f, 1f), 0.45f);
                SpawnStarBurst(st.VfxRoot, new Vector2(0f, -24f), 26, 210f, new Color(1.0f, 0.86f, 0.56f, 1f));
                StartAction(st, ActionKind.Victory, 0.78f);
                break;

            case "Relaxed":
            case "relaxed_loop":
                if (st.IsDead) return;
                st.IsRelaxed = true;
                break;

            case "Revive":
            case "Idle":
                st.IsDead = false;
                st.IsRelaxed = false;
                st.IsRestSleeping = false;
                st.TargetDesaturate = 0f;
                st.ActiveAction = ActionKind.None;
                st.ForcedExpr = ExprKind.None;
                st.ForcedExprTimer = 0f;
                if (trigger == "Revive")
                {
                    SetForcedExpr(st, ExprKind.Happy, 0.55f);
                    TriggerFlash(st, new Color(1.0f, 0.92f, 0.66f, 1f), 0.40f);
                    SpawnCastVfx(st.VfxRoot, isPowerUp: false);
                }
                break;
        }
    }

    public static void PlayTrigger(NCreatureVisuals visuals, string trigger)
    {
        if (!GodotObject.IsInstanceValid(visuals)) return;
        Node2D? rigRoot = visuals.GetNodeOrNull<Node2D>("%Visuals");
        if (rigRoot == null || !GodotObject.IsInstanceValid(rigRoot) || rigRoot.GetClass() == "SpineSprite") return;
        PlayTriggerOnRig(rigRoot, trigger, isCombat: true);
    }

    // ============================================================
    // CRISP AMETHYST-SAKURA-GOLD COMBAT, DEATH & CAMPFIRE VFX
    // ============================================================

    private static void SpawnFloatingZzz(ArticulatedRigState st)
    {
        if (st.VfxRoot == null || !GodotObject.IsInstanceValid(st.VfxRoot)) return;
        Texture2D? tex = EngineerTextureCache.Load("res://images/vfx/engineer/eng_vfx_zzz.png");
        if (tex == null) return;

        var z = new Sprite2D
        {
            Texture = tex,
            Position = new Vector2(28f * st.FacingSign, -165f),
            Scale = new Vector2(0.14f, 0.14f),
            Modulate = new Color(1.0f, 0.94f, 0.80f, 0f)
        };
        st.VfxRoot.AddChild(z);
        Tween tw = z.CreateTween();
        tw.TweenProperty(z, "modulate:a", 0.92f, 0.25);
        tw.Parallel().TweenProperty(z, "scale", new Vector2(0.36f, 0.36f), 1.45)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tw.Parallel().TweenProperty(z, "position", new Vector2(72f * st.FacingSign, -260f), 1.45)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        tw.Parallel().TweenProperty(z, "rotation_degrees", 14f * st.FacingSign, 1.45);
        tw.TweenProperty(z, "modulate:a", 0f, 0.35);
        tw.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(z)) z.QueueFree(); }));
    }

    private static void SpawnSmithAnvilHitVfx(Node2D? root, bool isFinalHit)
    {
        if (root == null || !GodotObject.IsInstanceValid(root)) return;

        // 1. Golden starlight anvil burst flare
        Texture2D? burstTex = EngineerTextureCache.Load("res://images/vfx/engineer/eng_vfx_smith_burst.png");
        if (burstTex != null)
        {
            var burst = new Sprite2D
            {
                Texture = burstTex,
                Material = AdditiveMaterial,
                Position = new Vector2(95f, -35f),
                Scale = new Vector2(0.20f, 0.20f),
                Modulate = new Color(1.0f, 0.90f, 0.62f, 1f)
            };
            root.AddChild(burst);
            float endS = isFinalHit ? 1.35f : 0.92f;
            Tween bt = burst.CreateTween();
            bt.TweenProperty(burst, "scale", new Vector2(endS, endS), 0.16)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            bt.Parallel().TweenProperty(burst, "rotation_degrees", 35f, 0.26);
            bt.Parallel().TweenProperty(burst, "modulate:a", 0f, 0.26).SetDelay(0.06);
            bt.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(burst)) burst.QueueFree(); }));
        }

        // 2. Expanding forge shockwave ring
        Texture2D? ringTex = EngineerTextureCache.Load("res://images/vfx/vfx_smith/impact_circle_smith.png");
        if (ringTex != null)
        {
            var ring = new Sprite2D
            {
                Texture = ringTex,
                Material = AdditiveMaterial,
                Position = new Vector2(95f, -35f),
                Scale = new Vector2(0.28f, 0.28f),
                Modulate = new Color(1.0f, 0.78f, 0.92f, 0.88f)
            };
            root.AddChild(ring);
            Tween rt = ring.CreateTween();
            rt.TweenProperty(ring, "scale", new Vector2(isFinalHit ? 1.25f : 0.88f, isFinalHit ? 1.25f : 0.88f), 0.28)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            rt.Parallel().TweenProperty(ring, "modulate:a", 0f, 0.28);
            rt.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(ring)) ring.QueueFree(); }));
        }

        // 3. Hot champagne-gold anvil sparks + bouncing brass cogs!
        SpawnDirectionalSparks(root, new Vector2(95f, -35f), new Vector2(0.55f, -0.85f), isFinalHit ? 18 : 11, isFinalHit ? 310f : 230f,
            new Color(1.0f, 0.90f, 0.54f, 1f), new Color(1.0f, 0.58f, 0.88f, 0f));
        SpawnCogBurst(root, new Vector2(95f, -35f), isFinalHit ? 5 : 2, 220f);
    }

    private static void SpawnDeathCogScatter(Node2D? root)
    {
        if (root == null || !GodotObject.IsInstanceValid(root)) return;
        SpawnCogBurst(root, new Vector2(0f, -45f), 8, 250f);
        SpawnDirectionalSparks(root, new Vector2(0f, -35f), new Vector2(-0.4f, -0.9f), 16, 240f,
            new Color(1.0f, 0.68f, 0.86f, 1f), new Color(0.84f, 0.52f, 0.98f, 0f));
    }

    private static void SpawnDeathWisps(Node2D? root)
    {
        if (root == null || !GodotObject.IsInstanceValid(root)) return;
        SpawnStarBurst(root, new Vector2(0f, 45f), 16, 95f, new Color(0.88f, 0.66f, 1.0f, 0.80f));
    }

    private static void SpawnCogBurst(Node2D root, Vector2 pos, int amount, float velocity)
    {
        Texture2D? tex = EngineerTextureCache.Load("res://images/vfx/engineer/eng_vfx_cog_particle.png");
        if (tex == null) return;

        var grad = new Gradient();
        grad.Offsets = new[] { 0f, 0.65f, 1f };
        grad.Colors = new[]
        {
            new Color(1f, 0.95f, 0.82f, 1f),
            new Color(1f, 0.88f, 0.72f, 0.95f),
            new Color(0.9f, 0.72f, 0.88f, 0f)
        };

        var p = new CpuParticles2D
        {
            Position = pos,
            Texture = tex,
            Amount = amount,
            OneShot = true,
            Explosiveness = 0.95f,
            Lifetime = 0.95,
            Direction = new Vector2(0f, -1f),
            Spread = 78f,
            Gravity = new Vector2(0f, 520f),
            InitialVelocityMin = velocity * 0.45f,
            InitialVelocityMax = velocity,
            AngularVelocityMin = -360f,
            AngularVelocityMax = 360f,
            ScaleAmountMin = 0.20f,
            ScaleAmountMax = 0.36f,
            ColorRamp = grad,
            Emitting = true
        };
        root.AddChild(p);
        Tween cleanup = p.CreateTween();
        cleanup.TweenInterval(1.25);
        cleanup.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(p)) p.QueueFree(); }));
    }

    private static void SpawnAttackVfx(Node2D? root)
    {
        if (root == null || !GodotObject.IsInstanceValid(root)) return;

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
            st.TweenProperty(slash, "scale", new Vector2(1.08f, 0.94f), 0.11)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            st.Parallel().TweenProperty(slash, "rotation_degrees", 36f, 0.16);
            st.Parallel().TweenProperty(slash, "position", new Vector2(158f, 12f), 0.16);
            st.TweenProperty(slash, "modulate:a", 0f, 0.12);
            st.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(slash)) slash.QueueFree(); }));
        }

        Texture2D? flareTex = EngineerTextureCache.Load("res://images/vfx/engineer/engineer_star_flare.png");
        if (flareTex != null)
        {
            var flare = new Sprite2D
            {
                Texture = flareTex,
                Material = AdditiveMaterial,
                Position = new Vector2(132f, -48f),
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

        SpawnDirectionalSparks(root, new Vector2(115f, -20f), new Vector2(1f, -0.35f), 14, 290f,
            new Color(1.0f, 0.88f, 0.56f, 1f), new Color(0.98f, 0.60f, 0.96f, 0f));
        SpawnCogBurst(root, new Vector2(120f, -25f), 3, 210f);
    }

    private static void SpawnCastVfx(Node2D? root, bool isPowerUp)
    {
        if (root == null || !GodotObject.IsInstanceValid(root)) return;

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

    private static void SpawnHitSparks(Node2D? root)
    {
        if (root == null || !GodotObject.IsInstanceValid(root)) return;
        SpawnDirectionalSparks(root, new Vector2(12f, -15f), new Vector2(-1f, -0.55f), 12, 260f,
            new Color(1.0f, 0.78f, 0.52f, 1f), new Color(1.0f, 0.45f, 0.75f, 0f));
    }

    private static void SpawnBlockAegisVfx(Node2D? root)
    {
        if (root == null || !GodotObject.IsInstanceValid(root)) return;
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

    private static void SpawnStarBurst(Node2D? root, Vector2 pos, int amount, float velocity, Color startColor)
    {
        if (root == null || !GodotObject.IsInstanceValid(root)) return;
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

    private static void SpawnDirectionalSparks(Node2D? root, Vector2 pos, Vector2 dir, int amount, float velocity, Color c0, Color c1)
    {
        if (root == null || !GodotObject.IsInstanceValid(root)) return;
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
