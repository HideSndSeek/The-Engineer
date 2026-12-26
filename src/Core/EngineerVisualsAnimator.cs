using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace TheEngineer.Core;

/// <summary>
/// Full 15-part articulated multi-limb spring-damper 2D skeletal animator for The Engineer
/// (modeled directly on vanilla StS2 Ironclad / Silent / Regent / Defect Spine2D limb choreography):
/// - Independent Left/Right Legs, Right Arm + Free-Swinging/Droppable Starlight Great-Wrench,
///   Free Silver Mechanical Left Gauntlet (with palm holo-gear emitter!), Torso, Head,
///   Left/Right Cat Ears, Ahoge, Cat Tail, Left/Right Back Hair, and Left/Right Skirt Ribbons!
/// - ZERO UV-warp blur! 2nd-order spring-damper physics with automatic secondary motion inertia.
/// - 7 Painterly Anime Expressions: Normal, Focus (battle narrow eyes), Blink, Happy (^^),
///   Wince (clenched hurt eyelids), Sleep (cozy campfire), and Shadowed Dead (no cartoon x x!).
/// - Full Vanilla-Parity Combat + Death Weapon-Drop Collapse + Campfire Hand-Warming / Sleep Zzz / Smith 3-Strike Forging!
/// </summary>
public static class EngineerVisualsAnimator
{
    public enum RigContext { Combat, RestSite, Merchant }
    public enum RestHoverMode { None, Heal, Smith, Other }

    private enum ExprKind { None, Focus, Blink, Happy, Wince, Sleep, Dead }

    private enum ActionKind
    {
        None,
        Attack,
        Cast,
        PowerUp,
        Block,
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
        public void Reset(float v) { Value = v; Velocity = 0f; }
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
        public Node2D RigRoot = null!;
        public Node2D? Hip;
        public Node2D? TailPivot;
        public Node2D? LegLPivot;
        public Node2D? LegRPivot;
        public Node2D? TorsoPivot;
        public Node2D? BackHairLPivot;
        public Node2D? BackHairRPivot;
        public Node2D? RibbonLPivot;
        public Node2D? RibbonRPivot;
        public Node2D? HeadPivot;
        public Node2D? EarLPivot;
        public Node2D? EarRPivot;
        public Node2D? AhogePivot;
        public Sprite2D? ExprOverlay;
        public Node2D? ArmRPivot;
        public Node2D? WrenchPivot;
        public Sprite2D? WrenchCoreFlare;
        public Node2D? ArmLPivot;
        public Sprite2D? GauntletGlow;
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
        public float GauntletMagicGlow;

        public ActionKind ActiveAction = ActionKind.None;
        public float ActionTime;
        public float ActionDuration;
        public int ActionMilestone;

        public ExprKind ForcedExpr = ExprKind.None;
        public float ForcedExprTimer;
        public float BlinkCooldown = 2.0f;
        public float BlinkPhase = -1f;
        public bool DoubleBlinkQueued;

        public float EarCooldown = 2.8f;
        public float EarTimerL = -1f;
        public float EarTimerR = -1f;
        public float QuirkCooldown = 5.5f;
        public float SleepZzzTimer = 0.6f;

        public float FlashTimer;
        public float FlashDuration = 0.2f;
        public Color FlashColor = new(1f, 0.88f, 0.96f, 1f);
        public float LastBlockVfxTime = -10f;
        public float Elapsed;

        // 17 Independent Spring-Damper Articulated Channels!
        public Spring1D RootDx, RootDy;
        public Spring1D LegScaleY, LegLRot, LegRRot;
        public Spring1D TorsoRot;
        public Spring1D ArmRRot, ArmLRot;
        public Spring1D WrenchRot, WrenchDx, WrenchDy;
        public Spring1D HeadRot, HeadDy;
        public Spring1D TailRot, HairRot, RibbonRot;
        public Spring1D EarLRot, EarRRot, AhogeRot;

        public float PrevTorsoRot, PrevRootDx, PrevRootDy;
    }

    private const float RestHipY = -286f;
    private static readonly Vector2 RestWrenchPos = new(-10f, 132f);

    private static readonly Dictionary<ulong, ArticulatedRigState> RigStates = new();
    private static readonly Dictionary<Creature, NCreatureVisuals> CombatCreatureMap = new();

    private static CanvasItemMaterial? _additiveMat;
    private static CanvasItemMaterial AdditiveMaterial =>
        _additiveMat ??= new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };

    private static Texture2D? LoadExprTexture(ExprKind kind) => kind switch
    {
        ExprKind.Focus => EngineerTextureCache.Load("res://images/characters/engineer/rig/eng_expr_focus.png"),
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
            return v;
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

        Node2D? hip = rigRoot.GetNodeOrNull<Node2D>("Hip");
        Node2D? torsoPivot = hip?.GetNodeOrNull<Node2D>("TorsoPivot");
        Node2D? headPivot = torsoPivot?.GetNodeOrNull<Node2D>("HeadPivot");
        Node2D? armRPivot = torsoPivot?.GetNodeOrNull<Node2D>("ArmRPivot");
        Node2D? wrenchPivot = armRPivot?.GetNodeOrNull<Node2D>("WrenchPivot");
        Node2D? armLPivot = torsoPivot?.GetNodeOrNull<Node2D>("ArmLPivot");
        Sprite2D? torsoSprite = torsoPivot?.GetNodeOrNull<Sprite2D>("Torso");

        ShaderMaterial? sharedMat = (torsoSprite?.Material ?? rigRoot.Material) as ShaderMaterial;
        Node2D? torqueAura = isCombat ? parent?.GetNodeOrNull<Node2D>("TorqueAura") : null;

        var st = new ArticulatedRigState
        {
            RigRoot = rigRoot,
            Hip = hip,
            TailPivot = hip?.GetNodeOrNull<Node2D>("TailPivot"),
            LegLPivot = hip?.GetNodeOrNull<Node2D>("LegLPivot"),
            LegRPivot = hip?.GetNodeOrNull<Node2D>("LegRPivot"),
            TorsoPivot = torsoPivot,
            BackHairLPivot = torsoPivot?.GetNodeOrNull<Node2D>("BackHairLPivot"),
            BackHairRPivot = torsoPivot?.GetNodeOrNull<Node2D>("BackHairRPivot"),
            RibbonLPivot = torsoPivot?.GetNodeOrNull<Node2D>("RibbonLPivot"),
            RibbonRPivot = torsoPivot?.GetNodeOrNull<Node2D>("RibbonRPivot"),
            HeadPivot = headPivot,
            EarLPivot = headPivot?.GetNodeOrNull<Node2D>("EarLPivot"),
            EarRPivot = headPivot?.GetNodeOrNull<Node2D>("EarRPivot"),
            AhogePivot = headPivot?.GetNodeOrNull<Node2D>("AhogePivot"),
            ExprOverlay = headPivot?.GetNodeOrNull<Sprite2D>("ExprOverlay"),
            ArmRPivot = armRPivot,
            WrenchPivot = wrenchPivot,
            WrenchCoreFlare = wrenchPivot?.GetNodeOrNull<Sprite2D>("WrenchCoreFlare"),
            ArmLPivot = armLPivot,
            GauntletGlow = armLPivot?.GetNodeOrNull<Sprite2D>("GauntletGlow"),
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

        st.LegScaleY.Reset(isRestSite ? 0.74f : 1.0f);
        st.LegLRot.Reset(isRestSite ? 22f : 0f);
        st.LegRRot.Reset(isRestSite ? -16f : 0f);
        st.TorsoRot.Reset(isRestSite ? 5f : 0f);
        st.ArmRRot.Reset(isRestSite ? 24f : 0f);
        st.ArmLRot.Reset(isRestSite ? 22f : 0f);
        st.WrenchRot.Reset(isRestSite ? 14f : 0f);
        st.WrenchDx.Reset(0f); st.WrenchDy.Reset(0f);
        st.RootDx.Reset(0f); st.RootDy.Reset(0f);
        st.HeadRot.Reset(0f); st.HeadDy.Reset(0f);
        st.TailRot.Reset(0f); st.HairRot.Reset(0f); st.RibbonRot.Reset(0f);
        st.EarLRot.Reset(0f); st.EarRRot.Reset(0f); st.AhogeRot.Reset(0f);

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
                    tree.Disconnect(SceneTree.SignalName.ProcessFrame, tick);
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
                tree.Disconnect(SceneTree.SignalName.ProcessFrame, tick);
        }));
    }

    private static void StepRigFrame(ArticulatedRigState st, Random rng, float dt)
    {
        st.Elapsed += dt;
        float t = st.Elapsed;

        bool isLowHp = false;
        if (!st.IsDead && st.Context == RigContext.Combat && st.BoundCreature != null && st.BoundCreature.MaxHp > 0)
        {
            float ratio = (float)st.BoundCreature.CurrentHp / st.BoundCreature.MaxHp;
            isLowHp = ratio > 0f && ratio <= 0.30f;
        }

        // Smooth shader uniforms
        float targetTorque = st.IsDead ? 0f : st.TargetTorqueGlow;
        if (st.Context == RigContext.RestSite && st.RestHover == RestHoverMode.Smith) targetTorque = 0.72f;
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
            else st.SharedMat.SetShaderParameter("flash_amount", 0f);
        }

        // ------------------------------------------------------------
        // 1. BASE MULTI-LIMB POSTURE TARGETS
        // ------------------------------------------------------------
        float tRootDx = 0f, tRootDy = 0f;
        float tLegSy = 1.0f, tLegL = 0f, tLegR = 0f;
        float tTorso = 0f;
        float tArmR = 0f, tArmL = 0f;
        float tWrenchRot = 0f, tWrenchDx = 0f, tWrenchDy = 0f;
        float tHead = 0f, tHeadDy = 0f;
        float tTail = 0f, tHair = 0f, tRib = 0f;
        float tEarL = 0f, tEarR = 0f, tAhoge = 0f;
        float targetGauntletGlow = 0f;
        float stiff = 135f, damp = 15f;

        if (st.IsDead)
        {
            // Collapsed kneeling/slumped pose WITH GREAT-WRENCH DROPPED ONTO THE FLOOR!
            tRootDx = -12f; tRootDy = 18f;
            tLegSy = 0.56f; tLegL = 44f; tLegR = -32f;
            tTorso = 34f;
            tArmR = 44f; tArmL = 64f;
            // Wrench lies clattered down on the ground beside her!
            tWrenchRot = -42f; tWrenchDx = 120f; tWrenchDy = 175f;
            tHead = 24f; tHeadDy = 8f;
            tTail = -28f; tHair = -20f; tRib = -16f;
            tEarL = -34f; tEarR = 34f; tAhoge = 14f;
            stiff = 72f; damp = 13f;
        }
        else if (st.Context == RigContext.RestSite && st.IsRestSleeping)
        {
            // Cozy Campfire Sleep: Wrench rested down low on the ground, arms tucked peacefully!
            float sb = Mathf.Sin(t * 1.15f);
            tLegSy = 0.66f + sb * 0.018f; tLegL = 32f; tLegR = -24f;
            tTorso = 11f + sb * 1.8f;
            tArmR = 30f + sb * 2f;
            tArmL = 42f + sb * 2.5f;
            tWrenchRot = 24f; tWrenchDx = 18f; tWrenchDy = 44f;
            tHead = 18f + Mathf.Sin(t * 1.15f - 0.5f) * 2.2f; tHeadDy = 6f + sb * 2f;
            tTail = -14f + Mathf.Sin(t * 0.9f) * 4.5f;
            tHair = -6f + Mathf.Sin(t * 1.15f - 0.6f) * 2.5f;
            tRib = -4f + Mathf.Sin(t * 1.15f - 0.8f) * 2f;
            tEarL = -24f + sb * 2f; tEarR = 24f - sb * 2f;
            tAhoge = Mathf.Sin(t * 1.15f) * 4f;
            stiff = 58f; damp = 12f;

            st.SleepZzzTimer -= dt;
            if (st.SleepZzzTimer <= 0f)
            {
                st.SleepZzzTimer = 1.15f + (float)rng.NextDouble() * 0.45f;
                SpawnFloatingZzz(st);
            }
        }
        else if (st.Context == RigContext.RestSite)
        {
            // Campfire Seated Idle: Wrench rested down across knee, FREE Silver Left Gauntlet warming by the fire!
            float cb = Mathf.Sin(t * 1.70f);
            float cs = Mathf.Sin(t * 0.92f + 0.4f);
            tLegSy = 0.74f + cb * 0.016f; tLegL = 24f; tLegR = -16f;
            tTorso = 5.5f + cs * 2.0f;
            tArmR = 25f + cb * 2.5f;
            tWrenchRot = 14f - cb * 1.8f;
            // Free Silver Gauntlet reaches gently toward the warm flames!
            tArmL = 22f + Mathf.Sin(t * 1.85f) * 8.5f;
            tHead = 3f + Mathf.Sin(t * 1.70f - 0.55f) * 2.6f; tHeadDy = -cb * 2.0f;
            tTail = Mathf.Sin(t * 1.65f) * 14f;
            tHair = Mathf.Sin(t * 1.70f - 0.7f) * 5.0f;
            tRib = Mathf.Sin(t * 1.95f - 0.9f) * 4.5f;
            tEarL = Mathf.Sin(t * 1.3f) * 2.5f; tEarR = -Mathf.Sin(t * 1.3f + 0.4f) * 2.5f;
            tAhoge = Mathf.Sin(t * 2.4f) * 5.5f;

            if (st.RestHover == RestHoverMode.Heal)
            {
                tLegSy = 0.69f + cb * 0.014f; tTorso += 5f; tHead += 11f;
                tArmL = 34f; tEarL -= 16f; tEarR += 16f; tTail *= 0.45f;
            }
            else if (st.RestHover == RestHoverMode.Smith)
            {
                // Stands up eagerly, hoists Great-Wrench ready to forge!
                tLegSy = 0.90f + Mathf.Sin(t * 3.1f) * 0.02f; tLegL = 8f; tLegR = -6f;
                tTorso = -6f + Mathf.Sin(t * 3.1f) * 2f;
                tArmR = -12f + Mathf.Sin(t * 3.1f) * 4f;
                tArmL = -36f + Mathf.Sin(t * 3.1f) * 5f;
                tWrenchRot = -14f;
                tHead = -4f; tEarL += 10f; tEarR -= 10f;
                tTail = Mathf.Sin(t * 3.4f) * 19f;
                targetGauntletGlow = 0.45f;
            }
            else if (st.RestHover == RestHoverMode.Other)
            {
                tHead = -11f; tArmL = -24f; tEarL += 7f; tEarR -= 7f;
            }
            else if (st.ActiveAction == ActionKind.None)
            {
                st.QuirkCooldown -= dt;
                if (st.QuirkCooldown <= 0f)
                {
                    st.QuirkCooldown = 6.5f + (float)rng.NextDouble() * 4.0f;
                    if (rng.NextDouble() < 0.55) StartAction(st, ActionKind.RestQuirkTinker, 1.55f);
                    else StartAction(st, ActionKind.RestQuirkDoze, 2.40f);
                }
            }
        }
        else if (isLowHp)
        {
            // Low-health panting: crouched knees, lowered heavy wrench, weary free arm!
            float p = Mathf.Sin(t * 3.85f);
            tLegSy = 0.91f + p * 0.024f; tLegL = 8f; tLegR = -8f;
            tTorso = 8.5f + p * 2.5f;
            tArmR = 16f + p * 3.5f;
            tArmL = 28f + p * 4.5f;
            tWrenchRot = 18f - p * 3f;
            tHead = 8.5f + Mathf.Sin(t * 3.85f - 0.5f) * 2.8f; tHeadDy = 4f - p * 2.5f;
            tTail = -15f + Mathf.Sin(t * 2.2f) * 5.5f;
            tHair = -4f + Mathf.Sin(t * 3.85f - 0.8f) * 4.5f;
            tRib = Mathf.Sin(t * 3.85f - 1.0f) * 3.5f;
            tEarL = -16f + p * 3f; tEarR = 16f - p * 3f; tAhoge = Mathf.Sin(t * 3.85f) * 6f;
        }
        else if (st.IsRelaxed)
        {
            // Relaxed Idle (Merchant / Post-Victory): Great-Wrench rests easy at hip, free Silver Gauntlet sways casually!
            float b = Mathf.Sin(t * 1.70f), s = Mathf.Sin(t * 0.88f);
            tLegSy = 0.99f + b * 0.014f; tLegL = 3f; tLegR = -3f;
            tTorso = s * 2.4f;
            tArmR = 16f + b * 2.2f;
            tWrenchRot = 10f - b * 1.6f;
            tArmL = 14f + Mathf.Sin(t * 1.70f + 0.8f) * 7.5f;
            tHead = -3.0f + Mathf.Sin(t * 1.70f - 0.5f) * 2.6f; tHeadDy = -b * 2.2f;
            tTail = Mathf.Sin(t * 1.95f) * 16f;
            tHair = Mathf.Sin(t * 1.85f - 0.7f) * 5.5f;
            tRib = Mathf.Sin(t * 2.05f - 0.9f) * 5.0f;
            tEarL = Mathf.Sin(t * 1.4f) * 2.5f; tEarR = -Mathf.Sin(t * 1.4f + 0.5f) * 2.5f;
            tAhoge = Mathf.Sin(t * 2.5f) * 6.0f;
        }
        else
        {
            // Lively Combat Ready Stance (vanilla Ironclad/Regent-inspired breathing arm poise!)
            float b = Mathf.Sin(t * 2.55f), s = Mathf.Sin(t * 1.28f + 0.3f);
            tLegSy = 0.985f + b * 0.020f;
            tLegL = 2f + b * 1.8f;
            tLegR = -2f - b * 1.8f;
            tTorso = s * 2.8f + b * 1.0f;
            // Right arm subtly hefts the Great-Wrench up & down; Left Silver Gauntlet floats poised & ready!
            tArmR = 3f - b * 4.5f;
            tWrenchRot = 2f + Mathf.Sin(t * 2.55f - 0.4f) * 4.2f;
            tArmL = -6f + Mathf.Sin(t * 2.55f + 0.6f) * 6.5f;
            tHead = -s * 1.8f + Mathf.Sin(t * 2.55f - 0.65f) * 2.4f; tHeadDy = -b * 2.8f;
            tTail = Mathf.Sin(t * 2.35f) * 17.5f;
            tHair = Mathf.Sin(t * 2.55f - 0.75f) * 6.8f;
            tRib = Mathf.Sin(t * 2.75f - 0.95f) * 6.5f;
            tEarL = Mathf.Sin(t * 1.8f) * 2.8f; tEarR = -Mathf.Sin(t * 1.8f + 0.6f) * 2.8f;
            tAhoge = Mathf.Sin(t * 3.1f) * 7.5f;
        }

        // ------------------------------------------------------------
        // 2. FULL-LIMB CHOREOGRAPHED ACTION TIMELINES (Vanilla StS2 Parity!)
        // ------------------------------------------------------------
        if (st.ActiveAction != ActionKind.None)
        {
            st.ActionTime += dt;
            float u = st.ActionDuration > 0.001f ? st.ActionTime / st.ActionDuration : 1f;
            if (u >= 1f)
            {
                st.ActiveAction = ActionKind.None;
            }
            else
            {
                stiff = 270f; damp = 19f;
                switch (st.ActiveAction)
                {
                    case ActionKind.Attack:
                    {
                        // Ironclad-style HUGE 150-degree Overhead Coil -> Stepping Forward Downward Smash!
                        if (u < 0.28f)
                        {
                            // Beat 1: Coil back behind shoulder (face stays 100% clear!), raise off-hand!
                            float p = u / 0.28f;
                            tRootDx = -22f * p;
                            tLegSy = Mathf.Lerp(1.0f, 0.90f, p);
                            tLegL = 12f * p; tLegR = 8f * p;
                            tTorso = -18f * p;
                            tHead = 13f * p;
                            tArmR = 44f * p;
                            tWrenchRot = -114f * p;
                            tArmL = -30f * p;
                            tTail = -24f * p; tEarL = -10f * p; tEarR = 10f * p;
                        }
                        else if (u < 0.60f)
                        {
                            // Beat 2: Front leg STEPS FORWARD, Right Arm SLAMS Great-Wrench DOWN 150 deg, Left Gauntlet balances!
                            if (st.ActionMilestone < 1)
                            {
                                st.ActionMilestone = 1;
                                SpawnAttackVfx(st.VfxRoot);
                            }
                            float p = (u - 0.28f) / 0.32f;
                            float sn = 1f - (1f - p) * (1f - p);
                            tRootDx = Mathf.Lerp(-22f, 58f, sn);
                            tRootDy = -8f * Mathf.Sin(p * Mathf.Pi);
                            tLegSy = Mathf.Lerp(0.90f, 0.95f, sn);
                            tLegL = Mathf.Lerp(12f, 24f, sn);
                            tLegR = Mathf.Lerp(8f, -24f, sn);
                            tTorso = Mathf.Lerp(-18f, 22f, sn);
                            tHead = Mathf.Lerp(13f, -14f, sn);
                            tArmR = Mathf.Lerp(44f, 36f, sn);
                            tWrenchRot = Mathf.Lerp(-114f, 36f, sn);
                            tArmL = Mathf.Lerp(-30f, 46f, sn);
                            tTail = 28f * sn; tEarL = -16f * sn; tEarR = 14f * sn;
                        }
                        else
                        {
                            // Beat 3: Athletic elastic settle back to fighting stance
                            float p = (u - 0.60f) / 0.40f;
                            float e = 1f - p * p;
                            tRootDx = 58f * e; tLegL = 24f * e; tLegR = -24f * e;
                            tTorso = 22f * e; tHead = -14f * e;
                            tArmR = 36f * e; tWrenchRot = 36f * e; tArmL = 46f * e;
                            stiff = 155f; damp = 15f;
                        }
                        break;
                    }
                    case ActionKind.Cast:
                    case ActionKind.PowerUp:
                    {
                        // Regent/Defect-style One-Handed Spellcast: Right Arm lowers Wrench, Silver Left Gauntlet RAISES SKYWARD!
                        bool isPow = st.ActiveAction == ActionKind.PowerUp;
                        float arc = Mathf.Sin(u * Mathf.Pi);
                        tRootDy = (isPow ? -32f : -14f) * arc;
                        tLegSy = 1.0f + (isPow ? 0.05f : 0.02f) * arc;
                        tLegL = (isPow ? 14f : 8f) * arc;
                        tLegR = (isPow ? -14f : -10f) * arc;
                        tTorso = (isPow ? -11f : -8f) * arc;
                        tHead = (isPow ? -11f : -7f) * arc;
                        tArmR = 24f * arc;
                        tWrenchRot = 18f * arc;
                        tArmL = (isPow ? -86f : -66f) * arc;
                        tEarL = 12f * arc; tEarR = -12f * arc;
                        tHair = (isPow ? -20f : -14f) * arc;
                        tTail = (isPow ? -24f : -15f) * arc;
                        targetGauntletGlow = arc * (isPow ? 1.0f : 0.85f);
                        break;
                    }
                    case ActionKind.Block:
                    {
                        // Defensive Guard: Great-Wrench swings sharp guard angle + Silver Left Gauntlet thrusts forward!
                        float arc = Mathf.Sin(u * Mathf.Pi);
                        tLegSy = 1.0f - 0.07f * arc;
                        tLegL = 10f * arc; tLegR = -12f * arc;
                        tTorso = -7f * arc;
                        tArmR = -18f * arc;
                        tWrenchRot = -26f * arc;
                        tArmL = -42f * arc;
                        targetGauntletGlow = arc * 0.90f;
                        break;
                    }
                    case ActionKind.Hit:
                    {
                        // Impact recoil: Both arms fling open defensively, front leg lifts in stagger!
                        if (u < 0.34f)
                        {
                            float p = u / 0.34f;
                            tRootDx = -30f * p;
                            tLegSy = Mathf.Lerp(1.0f, 0.92f, p);
                            tLegL = 14f * p; tLegR = -16f * p;
                            tTorso = -16f * p; tHead = -12f * p;
                            tArmR = 22f * p; tWrenchRot = 24f * p;
                            tArmL = -42f * p;
                            tEarL = -26f * p; tEarR = 26f * p; tTail = 24f * p;
                        }
                        else
                        {
                            float p = (u - 0.34f) / 0.66f;
                            float dec = Mathf.Exp(-p * 3.5f) * Mathf.Cos(p * Mathf.Pi * 1.5f);
                            tRootDx = -24f * dec; tTorso = -14f * dec; tHead = -9f * dec;
                            tArmR = 18f * dec; tArmL = -32f * dec;
                        }
                        break;
                    }
                    case ActionKind.Victory:
                    {
                        // Playful Select-Screen-style back-leg kick + Silver Left Gauntlet pumped high cheering!
                        float hw = Mathf.Abs(Mathf.Sin(u * Mathf.Pi * 2f));
                        tRootDy = -44f * hw;
                        tLegSy = 0.98f + 0.05f * hw;
                        tLegL = 32f * hw;
                        tLegR = -12f * hw;
                        tTorso = Mathf.Sin(u * Mathf.Pi * 4f) * 5.5f;
                        tHead = -9f * hw;
                        tArmR = 22f * hw; tWrenchRot = 12f * hw;
                        tArmL = -78f * hw;
                        tEarL = 12f * hw; tEarR = -12f * hw;
                        tTail = Mathf.Sin(u * Mathf.Pi * 6f) * 26f;
                        targetGauntletGlow = hw * 0.65f;
                        break;
                    }
                    case ActionKind.Death:
                    {
                        // Full Vanilla-Parity Dramatic Death: Stagger -> Cog Burst -> Knee Collapse + GREAT-WRENCH DROPS TO FLOOR!
                        if (u < 0.20f)
                        {
                            float p = u / 0.20f;
                            tRootDx = -24f * p; tRootDy = -6f * Mathf.Sin(p * Mathf.Pi);
                            tLegSy = Mathf.Lerp(1.0f, 0.88f, p);
                            tLegL = 14f * p; tLegR = -14f * p;
                            tTorso = -16f * p; tHead = -12f * p;
                            tArmR = 18f * p; tArmL = -40f * p;
                            tEarL = -28f * p; tEarR = 28f * p; tTail = 24f * p;
                        }
                        else if (u < 0.64f)
                        {
                            if (st.ActionMilestone < 1)
                            {
                                st.ActionMilestone = 1;
                                SpawnDeathCogScatter(st.VfxRoot);
                            }
                            float p = (u - 0.20f) / 0.44f;
                            float e = p * p;
                            tRootDx = Mathf.Lerp(-24f, -12f, p);
                            tRootDy = Mathf.Lerp(0f, 18f, e);
                            tLegSy = Mathf.Lerp(0.88f, 0.56f, e);
                            tLegL = Mathf.Lerp(14f, 44f, e);
                            tLegR = Mathf.Lerp(-14f, -32f, e);
                            tTorso = Mathf.Lerp(-16f, 34f, e);
                            tHead = Mathf.Lerp(-12f, 24f, e); tHeadDy = 8f * e;
                            tArmR = Mathf.Lerp(18f, 44f, e);
                            tArmL = Mathf.Lerp(-40f, 64f, e);
                            // Great-Wrench slips out of her hand and falls down onto the floor!
                            tWrenchRot = Mathf.Lerp(0f, -42f, e);
                            tWrenchDx = 120f * e;
                            tWrenchDy = 175f * e;
                            tEarL = -34f; tEarR = 34f;
                            tTail = Mathf.Lerp(24f, -28f, e);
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
                            float p = (u - 0.64f) / 0.36f;
                            float thud = Mathf.Sin(p * Mathf.Pi) * Mathf.Exp(-p * 3.5f);
                            tRootDx = -12f; tRootDy = 18f - 5f * thud;
                            tLegSy = 0.56f; tLegL = 44f; tLegR = -32f;
                            tTorso = 34f + 4f * thud; tHead = 24f + 5f * thud; tHeadDy = 8f;
                            tArmR = 44f; tArmL = 64f;
                            // Small metallic bounce on the dropped wrench!
                            tWrenchRot = -42f + 6f * thud;
                            tWrenchDx = 120f; tWrenchDy = 175f - 14f * thud;
                            tEarL = -34f; tEarR = 34f; tTail = -28f;
                            stiff = 95f; damp = 16f;
                        }
                        break;
                    }
                    case ActionKind.RestSmith:
                    {
                        // 3-Strike HUGE Overhead Great-Wrench Forging Sequence + Proud Gauntlet Cheer!
                        if (u < 0.82f)
                        {
                            float cycle = (u / 0.82f) * 3.0f;
                            int beatIdx = (int)cycle;
                            float frac = cycle - beatIdx;
                            if (frac < 0.44f)
                            {
                                // Coil Great-Wrench HIGH back!
                                float p = frac / 0.44f;
                                tLegSy = Mathf.Lerp(0.84f, 0.94f, p);
                                tLegL = 10f; tLegR = -8f;
                                tTorso = Mathf.Lerp(8f, -18f, p);
                                tHead = 10f * p;
                                tArmR = Mathf.Lerp(26f, 44f, p);
                                tWrenchRot = Mathf.Lerp(20f, -110f, p);
                                tArmL = Mathf.Lerp(20f, -34f, p);
                                tEarL = 10f * p; tEarR = -10f * p;
                            }
                            else
                            {
                                // SLAM Great-Wrench DOWN onto glowing anvil!
                                if (st.ActionMilestone <= beatIdx)
                                {
                                    st.ActionMilestone = beatIdx + 1;
                                    TriggerFlash(st, new Color(1.0f, 0.88f, 0.56f, 1f), 0.16f);
                                    SpawnSmithAnvilHitVfx(st.VfxRoot, isFinalHit: beatIdx == 2);
                                }
                                float p = (frac - 0.44f) / 0.56f;
                                float smash = Mathf.Sin(Mathf.Min(1f, p * 1.85f) * Mathf.Pi * 0.5f);
                                tLegSy = Mathf.Lerp(0.94f, 0.78f, smash);
                                tLegL = 18f * smash; tLegR = -20f * smash;
                                tTorso = Mathf.Lerp(-18f, 22f, smash);
                                tHead = -11f * smash;
                                tArmR = Mathf.Lerp(44f, 36f, smash);
                                tWrenchRot = Mathf.Lerp(-110f, 34f, smash);
                                tArmL = Mathf.Lerp(-34f, 42f, smash);
                                tTail = 24f * smash;
                            }
                        }
                        else
                        {
                            if (st.ActionMilestone < 4)
                            {
                                st.ActionMilestone = 4;
                                SetForcedExpr(st, ExprKind.Happy, 1.35f);
                                SpawnStarBurst(st.VfxRoot, new Vector2(0f, -40f), 20, 180f, new Color(1.0f, 0.88f, 0.54f, 1f));
                            }
                            float p = (u - 0.82f) / 0.18f;
                            float hop = Mathf.Sin(p * Mathf.Pi);
                            tRootDy = -22f * hop; tLegSy = 0.86f;
                            tTorso = -4f * hop; tHead = -8f * hop;
                            tArmR = 22f; tWrenchRot = 12f;
                            tArmL = -74f * hop;
                            tEarL = 12f * hop; tEarR = -12f * hop;
                        }
                        break;
                    }
                    case ActionKind.RestTinker:
                    {
                        float hop = Mathf.Sin(u * Mathf.Pi);
                        tRootDy = -22f * hop; tLegSy = 0.82f + 0.06f * hop;
                        tTorso = Mathf.Sin(u * Mathf.Pi * 2f) * 8f;
                        tArmR = 22f; tWrenchRot = 14f;
                        tArmL = -64f * hop;
                        tHead = -9f * hop; tEarL = 12f * hop; tEarR = -12f * hop;
                        targetGauntletGlow = hop * 0.85f;
                        break;
                    }
                    case ActionKind.RestPoke:
                    {
                        // Startled hop throwing BOTH hands up in surprise!
                        float hop = Mathf.Sin(u * Mathf.Pi);
                        tRootDy = -30f * hop; tLegSy = 0.88f; tLegL = 18f * hop; tLegR = -14f * hop;
                        tTorso = -7f * Mathf.Sin(u * Mathf.Pi * 2f);
                        tHead = -11f * hop;
                        tArmR = 16f - 28f * hop;
                        tArmL = -72f * hop;
                        tEarL = (u < 0.35f ? -24f : 14f) * hop;
                        tEarR = (u < 0.35f ? 24f : -14f) * hop;
                        tTail = 24f * hop;
                        if (u > 0.32f && st.ActionMilestone < 1)
                        {
                            st.ActionMilestone = 1;
                            SetForcedExpr(st, ExprKind.Happy, 0.90f);
                        }
                        break;
                    }
                    case ActionKind.RestQuirkTinker:
                    {
                        // Left Silver Gauntlet reaches over to polish/tap her Great-Wrench star-core!
                        float w = Mathf.Sin(u * Mathf.Pi);
                        float tap = Mathf.Sin(u * Mathf.Pi * 4f);
                        tLegSy = 0.74f + 0.02f * w; tLegL = 24f; tLegR = -16f;
                        tTorso = 4f - 5f * w;
                        tArmR = 18f; tWrenchRot = 8f;
                        tArmL = -12f + tap * 14f * w;
                        tHead = -8f * w; tEarL = 8f * w; tEarR = -8f * w;
                        if (u > 0.35f && st.ActionMilestone < 1)
                        {
                            st.ActionMilestone = 1;
                            SpawnDirectionalSparks(st.VfxRoot, new Vector2(85f * st.FacingSign, -40f),
                                new Vector2(0.4f * st.FacingSign, -1f), 8, 145f,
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
                        if (u < 0.72f)
                        {
                            float p = u / 0.72f;
                            float nod = Mathf.Sin(p * Mathf.Pi * 0.5f);
                            tLegSy = Mathf.Lerp(0.74f, 0.68f, nod); tLegL = 26f; tLegR = -20f;
                            tTorso = 5f + 7f * nod;
                            tArmR = 28f; tArmL = 36f * nod + 16f * (1f - nod);
                            tWrenchRot = 20f;
                            tHead = 17f * nod; tHeadDy = 5f * nod;
                            tEarL = -20f * nod; tEarR = 20f * nod;
                            if (p > 0.25f && st.ActionMilestone < 1)
                            {
                                st.ActionMilestone = 1;
                                SetForcedExpr(st, ExprKind.Sleep, 1.15f);
                                SpawnFloatingZzz(st);
                            }
                        }
                        else
                        {
                            if (st.ActionMilestone < 2)
                            {
                                st.ActionMilestone = 2;
                                st.ForcedExpr = ExprKind.None;
                                st.ForcedExprTimer = 0f;
                                st.EarTimerL = 0f; st.EarTimerR = 0.05f;
                            }
                            float p = (u - 0.72f) / 0.28f;
                            float jolt = Mathf.Sin(p * Mathf.Pi);
                            tRootDy = -12f * jolt; tHead = -8f * jolt;
                            tArmL = -36f * jolt;
                            tEarL = 14f * jolt; tEarR = -14f * jolt;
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
        // 4. SPRING-DAMPER INTEGRATION + TRUE SECONDARY MOTION INERTIA
        // ------------------------------------------------------------
        float rdx = st.RootDx.Step(tRootDx, stiff, damp, dt);
        float rdy = st.RootDy.Step(tRootDy, stiff, damp, dt);
        float lsy = Mathf.Clamp(st.LegScaleY.Step(tLegSy, stiff, damp, dt), 0.48f, 1.15f);
        float legL = st.LegLRot.Step(tLegL, stiff * 0.9f, damp, dt);
        float legR = st.LegRRot.Step(tLegR, stiff * 0.9f, damp, dt);
        float trot = st.TorsoRot.Step(tTorso, stiff, damp, dt);
        float armR = st.ArmRRot.Step(tArmR, stiff * 1.05f, damp, dt);
        float armL = st.ArmLRot.Step(tArmL, stiff * 1.05f, damp, dt);
        float wrot = st.WrenchRot.Step(tWrenchRot, stiff * 1.1f, damp * 0.95f, dt);
        float wdx = st.WrenchDx.Step(tWrenchDx, stiff * 0.8f, damp, dt);
        float wdy = st.WrenchDy.Step(tWrenchDy, stiff * 0.8f, damp, dt);

        float torsoVel = (trot - st.PrevTorsoRot) / dt;
        float rootVelX = (rdx - st.PrevRootDx) / dt;
        float rootVelY = (rdy - st.PrevRootDy) / dt;
        st.PrevTorsoRot = trot; st.PrevRootDx = rdx; st.PrevRootDy = rdy;

        float hairInertia = Mathf.Clamp(-torsoVel * 0.085f - rootVelX * 0.032f, -24f, 24f);
        float tailInertia = Mathf.Clamp(torsoVel * 0.09f - rootVelX * 0.035f, -26f, 26f);
        float headInertia = Mathf.Clamp(-torsoVel * 0.035f, -10f, 10f);
        float ahogeInertia = Mathf.Clamp(-torsoVel * 0.11f - rootVelY * 0.045f, -25f, 25f);

        float hrot = st.HeadRot.Step(tHead + headInertia, stiff * 0.85f, damp * 0.90f, dt);
        float hdy = st.HeadDy.Step(tHeadDy, stiff * 0.85f, damp * 0.90f, dt);
        float tail = st.TailRot.Step(tTail + tailInertia, 85f, 10f, dt);
        float hair = st.HairRot.Step(tHair + hairInertia, 78f, 9.5f, dt);
        float rib = st.RibbonRot.Step(tRib + hairInertia * 0.8f, 82f, 9.5f, dt);
        float el = st.EarLRot.Step(tEarL + ahogeInertia * 0.35f, 155f, 13f, dt);
        float er = st.EarRRot.Step(tEarR - ahogeInertia * 0.35f, 155f, 13f, dt);
        float ah = st.AhogeRot.Step(tAhoge + ahogeInertia, 120f, 8.5f, dt);

        // ------------------------------------------------------------
        // 5. APPLY CRISP 15-PART HIERARCHICAL BONE TRANSFORMS
        // ------------------------------------------------------------
        st.RigRoot.Position = st.BasePos + new Vector2(rdx * st.FacingSign, rdy);
        st.RigRoot.Scale = new Vector2(st.BaseScale.X * st.FacingSign, st.BaseScale.Y);

        if (st.Hip != null) st.Hip.Position = new Vector2(0f, RestHipY * lsy);
        if (st.TailPivot != null) st.TailPivot.RotationDegrees = tail;
        if (st.LegLPivot != null)
        {
            st.LegLPivot.RotationDegrees = legL;
            st.LegLPivot.Scale = new Vector2(1f, lsy);
        }
        if (st.LegRPivot != null)
        {
            st.LegRPivot.RotationDegrees = legR;
            st.LegRPivot.Scale = new Vector2(1f, lsy);
        }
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
        if (st.ArmRPivot != null) st.ArmRPivot.RotationDegrees = armR;
        if (st.WrenchPivot != null)
        {
            st.WrenchPivot.Position = RestWrenchPos + new Vector2(wdx, wdy);
            st.WrenchPivot.RotationDegrees = wrot;
        }
        if (st.ArmLPivot != null) st.ArmLPivot.RotationDegrees = armL;

        // Spinning holographic gear right on her Silver Mechanical Gauntlet palm when casting/blocking/cheering!
        st.GauntletMagicGlow = Mathf.Lerp(st.GauntletMagicGlow, st.IsDead ? 0f : targetGauntletGlow, 1f - Mathf.Exp(-10f * dt));
        if (st.GauntletGlow != null)
        {
            st.GauntletGlow.Rotation += dt * 3.8f;
            float gs = 0.28f + 0.36f * st.GauntletMagicGlow;
            st.GauntletGlow.Scale = new Vector2(gs, gs);
            st.GauntletGlow.Modulate = new Color(1.0f, 0.74f, 0.96f, st.GauntletMagicGlow * 0.88f);
        }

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
        // 6. PAINTERLY ANIME FACIAL EXPRESSION OVERLAY (7 EXPRESSIONS!)
        // ------------------------------------------------------------
        ExprKind showExpr = ExprKind.None;
        float exprAlpha = 0f;

        if (st.IsDead)
        {
            showExpr = (st.ActiveAction == ActionKind.Death && st.ActionTime < 0.52f) ? ExprKind.Wince : ExprKind.Dead;
            exprAlpha = 1f;
        }
        else if (st.IsRestSleeping)
        {
            showExpr = ExprKind.Sleep; exprAlpha = 1f;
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
            showExpr = ExprKind.Sleep; exprAlpha = 0.85f;
        }
        else
        {
            if (st.BlinkPhase >= 0f)
            {
                st.BlinkPhase += dt;
                const float closeDur = 0.055f, holdDur = 0.045f, openDur = 0.095f;
                float total = closeDur + holdDur + openDur;
                showExpr = ExprKind.Blink;
                if (st.BlinkPhase < closeDur) exprAlpha = st.BlinkPhase / closeDur;
                else if (st.BlinkPhase < closeDur + holdDur) exprAlpha = 1f;
                else if (st.BlinkPhase < total) exprAlpha = 1f - (st.BlinkPhase - closeDur - holdDur) / openDur;
                else
                {
                    exprAlpha = 0f; st.BlinkPhase = -1f;
                    if (st.DoubleBlinkQueued) { st.DoubleBlinkQueued = false; st.BlinkCooldown = 0.12f; }
                    else { st.BlinkCooldown = 2.6f + (float)rng.NextDouble() * 3.6f; st.DoubleBlinkQueued = rng.NextDouble() < 0.24; }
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
            else st.ExprOverlay.Visible = false;
        }

        // ------------------------------------------------------------
        // 7. TORQUE HOLOGRAPHIC CLOCKWORK AURA (COMBAT)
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
                st.OuterGear.Modulate = new Color(0.90f, 0.54f + 0.18f * tg, 1.0f, st.IsDead ? 0f : (0.12f + 0.56f * tg));
            }
            if (st.InnerGear != null && GodotObject.IsInstanceValid(st.InnerGear))
            {
                st.InnerGear.Rotation -= dt * spinSpeed * 1.48f;
                float s = (0.64f + 0.22f * tg) * breathe;
                st.InnerGear.Scale = new Vector2(s, s);
                st.InnerGear.Modulate = new Color(1.0f, 0.80f + 0.12f * tg, 0.56f, st.IsDead ? 0f : (0.10f + 0.60f * tg));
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
    // PUBLIC TRIGGER API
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
        st.ActiveAction = kind; st.ActionTime = 0f; st.ActionDuration = duration; st.ActionMilestone = 0;
    }

    private static void SetForcedExpr(ArticulatedRigState st, ExprKind expr, float duration)
    {
        st.ForcedExpr = expr; st.ForcedExprTimer = duration;
    }

    private static void TriggerFlash(ArticulatedRigState st, Color color, float duration)
    {
        st.FlashColor = color; st.FlashDuration = duration; st.FlashTimer = duration;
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
        if (st != null) st.FacingSign = flipped ? -1f : 1f;
    }

    public static void SetCampfireFlame(Node2D rigRoot, bool lit)
    {
        var st = EnsureState(rigRoot, isCombat: false, isRestSite: true);
        if (st != null) st.TargetCampfireGlow = lit ? 0.88f : 0f;
    }

    public static void SetRestSiteHover(Node2D rigRoot, string? optionId)
    {
        var st = EnsureState(rigRoot, isCombat: false, isRestSite: true);
        if (st == null || st.IsRestSleeping || st.IsDead) return;
        if (string.IsNullOrEmpty(optionId)) { st.RestHover = RestHoverMode.None; return; }
        string id = optionId.ToUpperInvariant();
        if (id == "HEAL") st.RestHover = RestHoverMode.Heal;
        else if (id == "SMITH")
        {
            if (st.RestHover != RestHoverMode.Smith)
            {
                st.EarTimerL = 0f; st.EarTimerR = 0.04f;
                SpawnDirectionalSparks(st.VfxRoot, new Vector2(85f * st.FacingSign, -75f),
                    new Vector2(0.3f * st.FacingSign, -1f), 8, 150f,
                    new Color(1.0f, 0.88f, 0.54f, 1f), new Color(1.0f, 0.65f, 0.94f, 0f));
            }
            st.RestHover = RestHoverMode.Smith;
        }
        else st.RestHover = RestHoverMode.Other;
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
            SetForcedExpr(st, ExprKind.Focus, 1.15f);
            StartAction(st, ActionKind.RestSmith, 1.42f);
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
        StartAction(st, ActionKind.RestPoke, 0.58f);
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
                SetForcedExpr(st, ExprKind.Focus, 0.44f);
                TriggerFlash(st, new Color(1.0f, 0.88f, 0.58f, 1f), 0.22f);
                StartAction(st, ActionKind.Attack, 0.54f);
                break;

            case "Cast":
                if (st.IsDead) return;
                st.IsRelaxed = false;
                TriggerFlash(st, new Color(0.98f, 0.72f, 1.0f, 1f), 0.28f);
                SpawnCastVfx(st.VfxRoot, isPowerUp: false);
                StartAction(st, ActionKind.Cast, 0.48f);
                break;

            case "PowerUp":
                if (st.IsDead) return;
                st.IsRelaxed = false;
                SetForcedExpr(st, ExprKind.Happy, 0.48f);
                TriggerFlash(st, new Color(1.0f, 0.88f, 0.56f, 1f), 0.42f);
                SpawnCastVfx(st.VfxRoot, isPowerUp: true);
                StartAction(st, ActionKind.PowerUp, 0.56f);
                break;

            case "Hit":
                if (st.IsDead) return;
                SetForcedExpr(st, ExprKind.Wince, 0.36f);
                TriggerFlash(st, new Color(1.0f, 0.48f, 0.62f, 1f), 0.22f);
                SpawnHitSparks(st.VfxRoot);
                StartAction(st, ActionKind.Hit, 0.42f);
                break;

            case "Block":
                if (st.IsDead) return;
                if (st.Elapsed - st.LastBlockVfxTime < 0.26f) return;
                st.LastBlockVfxTime = st.Elapsed;
                TriggerFlash(st, new Color(0.92f, 0.68f, 1.0f, 1f), 0.18f);
                if (st.ActiveAction == ActionKind.None) StartAction(st, ActionKind.Block, 0.34f);
                SpawnBlockAegisVfx(st.VfxRoot);
                break;

            case "Dead":
            case "die":
            case "Die":
                if (st.IsDead) return;
                st.IsDead = true;
                st.IsRestSleeping = false;
                st.TargetDesaturate = 0.55f;
                SetForcedExpr(st, ExprKind.Wince, 0.52f);
                TriggerFlash(st, new Color(1.0f, 0.42f, 0.58f, 1f), 0.32f);
                StartAction(st, ActionKind.Death, 1.05f);
                break;

            case "DeadImmediate":
                if (st.IsDead) return;
                st.IsDead = true;
                st.IsRestSleeping = false;
                st.TargetDesaturate = 0.55f;
                SetForcedExpr(st, ExprKind.Wince, 0.38f);
                TriggerFlash(st, new Color(1.0f, 0.42f, 0.58f, 1f), 0.28f);
                StartAction(st, ActionKind.Death, 0.85f);
                break;

            case "Victory":
                if (st.IsDead) return;
                st.IsRelaxed = true;
                SetForcedExpr(st, ExprKind.Happy, 1.40f);
                TriggerFlash(st, new Color(1.0f, 0.90f, 0.62f, 1f), 0.45f);
                SpawnStarBurst(st.VfxRoot, new Vector2(0f, -24f), 26, 210f, new Color(1.0f, 0.86f, 0.56f, 1f));
                StartAction(st, ActionKind.Victory, 0.82f);
                break;

            case "Relaxed":
            case "relaxed_loop":
                if (st.IsDead) return;
                st.IsRelaxed = true;
                break;

            case "Revive":
            case "Idle":
                st.IsDead = false; st.IsRelaxed = false; st.IsRestSleeping = false;
                st.TargetDesaturate = 0f; st.ActiveAction = ActionKind.None;
                st.ForcedExpr = ExprKind.None; st.ForcedExprTimer = 0f;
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
    // VFX SPAWNERS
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
        tw.Parallel().TweenProperty(z, "scale", new Vector2(0.36f, 0.36f), 1.45).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tw.Parallel().TweenProperty(z, "position", new Vector2(72f * st.FacingSign, -260f), 1.45).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        tw.Parallel().TweenProperty(z, "rotation_degrees", 14f * st.FacingSign, 1.45);
        tw.TweenProperty(z, "modulate:a", 0f, 0.35);
        tw.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(z)) z.QueueFree(); }));
    }

    private static void SpawnSmithAnvilHitVfx(Node2D? root, bool isFinalHit)
    {
        if (root == null || !GodotObject.IsInstanceValid(root)) return;
        Texture2D? burstTex = EngineerTextureCache.Load("res://images/vfx/engineer/eng_vfx_smith_burst.png");
        if (burstTex != null)
        {
            var burst = new Sprite2D
            {
                Texture = burstTex, Material = AdditiveMaterial,
                Position = new Vector2(95f, -35f), Scale = new Vector2(0.20f, 0.20f),
                Modulate = new Color(1.0f, 0.90f, 0.62f, 1f)
            };
            root.AddChild(burst);
            float endS = isFinalHit ? 1.35f : 0.92f;
            Tween bt = burst.CreateTween();
            bt.TweenProperty(burst, "scale", new Vector2(endS, endS), 0.16).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            bt.Parallel().TweenProperty(burst, "rotation_degrees", 35f, 0.26);
            bt.Parallel().TweenProperty(burst, "modulate:a", 0f, 0.26).SetDelay(0.06);
            bt.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(burst)) burst.QueueFree(); }));
        }
        Texture2D? ringTex = EngineerTextureCache.Load("res://images/vfx/vfx_smith/impact_circle_smith.png");
        if (ringTex != null)
        {
            var ring = new Sprite2D
            {
                Texture = ringTex, Material = AdditiveMaterial,
                Position = new Vector2(95f, -35f), Scale = new Vector2(0.28f, 0.28f),
                Modulate = new Color(1.0f, 0.78f, 0.92f, 0.88f)
            };
            root.AddChild(ring);
            Tween rt = ring.CreateTween();
            rt.TweenProperty(ring, "scale", new Vector2(isFinalHit ? 1.25f : 0.88f, isFinalHit ? 1.25f : 0.88f), 0.28).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            rt.Parallel().TweenProperty(ring, "modulate:a", 0f, 0.28);
            rt.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(ring)) ring.QueueFree(); }));
        }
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
        var grad = new Gradient { Offsets = new[] { 0f, 0.65f, 1f }, Colors = new[] { new Color(1f, 0.95f, 0.82f, 1f), new Color(1f, 0.88f, 0.72f, 0.95f), new Color(0.9f, 0.72f, 0.88f, 0f) } };
        var p = new CpuParticles2D
        {
            Position = pos, Texture = tex, Amount = amount, OneShot = true, Explosiveness = 0.95f, Lifetime = 0.95,
            Direction = new Vector2(0f, -1f), Spread = 78f, Gravity = new Vector2(0f, 520f),
            InitialVelocityMin = velocity * 0.45f, InitialVelocityMax = velocity,
            AngularVelocityMin = -360f, AngularVelocityMax = 360f,
            ScaleAmountMin = 0.20f, ScaleAmountMax = 0.36f, ColorRamp = grad, Emitting = true
        };
        root.AddChild(p);
        Tween cleanup = p.CreateTween(); cleanup.TweenInterval(1.25);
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
                Texture = slashTex, Material = AdditiveMaterial,
                Position = new Vector2(115f, -15f), RotationDegrees = -28f,
                Scale = new Vector2(0.45f, 0.45f), Modulate = new Color(1.0f, 0.72f, 0.96f, 0.95f)
            };
            root.AddChild(slash);
            Tween st = slash.CreateTween();
            st.TweenProperty(slash, "scale", new Vector2(1.12f, 0.98f), 0.11).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            st.Parallel().TweenProperty(slash, "rotation_degrees", 42f, 0.16);
            st.Parallel().TweenProperty(slash, "position", new Vector2(162f, 16f), 0.16);
            st.TweenProperty(slash, "modulate:a", 0f, 0.12);
            st.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(slash)) slash.QueueFree(); }));
        }
        Texture2D? flareTex = EngineerTextureCache.Load("res://images/vfx/engineer/engineer_star_flare.png");
        if (flareTex != null)
        {
            var flare = new Sprite2D
            {
                Texture = flareTex, Material = AdditiveMaterial,
                Position = new Vector2(132f, -48f), Scale = new Vector2(0.25f, 0.25f),
                Modulate = new Color(1.0f, 0.92f, 0.70f, 1f)
            };
            root.AddChild(flare);
            Tween ft = flare.CreateTween();
            ft.TweenProperty(flare, "scale", new Vector2(0.95f, 0.95f), 0.09).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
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
                Texture = gearTex, Material = AdditiveMaterial, Position = Vector2.Zero,
                Scale = new Vector2(0.20f, 0.20f),
                Modulate = isPowerUp ? new Color(1.0f, 0.84f, 0.54f, 0.95f) : new Color(0.94f, 0.62f, 1.0f, 0.90f)
            };
            root.AddChild(ring);
            float endScale = isPowerUp ? 1.15f : 1.05f, dur = isPowerUp ? 0.55f : 0.38f;
            Tween rt = ring.CreateTween();
            rt.TweenProperty(ring, "scale", new Vector2(endScale, endScale), dur).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            rt.Parallel().TweenProperty(ring, "rotation_degrees", isPowerUp ? 110f : 70f, dur);
            rt.Parallel().TweenProperty(ring, "modulate:a", 0f, dur).SetDelay(dur * 0.25f);
            rt.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(ring)) ring.QueueFree(); }));
        }
        if (isPowerUp)
        {
            Texture2D? smallGear = EngineerTextureCache.Load("res://images/vfx/engineer/engineer_holo_gear_small.png");
            if (smallGear != null)
            {
                var inner = new Sprite2D { Texture = smallGear, Material = AdditiveMaterial, Position = Vector2.Zero, Scale = new Vector2(0.30f, 0.30f), Modulate = new Color(1.0f, 0.66f, 0.94f, 0.92f) };
                root.AddChild(inner);
                Tween it = inner.CreateTween();
                it.TweenProperty(inner, "scale", new Vector2(1.45f, 1.45f), 0.52).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                it.Parallel().TweenProperty(inner, "rotation_degrees", -135f, 0.52);
                it.Parallel().TweenProperty(inner, "modulate:a", 0f, 0.42).SetDelay(0.10f);
                it.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(inner)) inner.QueueFree(); }));
            }
            Texture2D? beamTex = EngineerTextureCache.Load("res://images/vfx/vfx_power_up/beam.png");
            if (beamTex != null)
            {
                var beam = new Sprite2D { Texture = beamTex, Material = AdditiveMaterial, Position = new Vector2(0f, -45f), Scale = new Vector2(0.35f, 1.15f), Modulate = new Color(0.96f, 0.68f, 1.0f, 0.78f) };
                root.AddChild(beam);
                Tween bt = beam.CreateTween();
                bt.TweenProperty(beam, "scale", new Vector2(1.05f, 1.30f), 0.22).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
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
        var shield = new Sprite2D { Texture = ringTex, Material = AdditiveMaterial, Position = new Vector2(28f, -10f), Scale = new Vector2(0.45f, 0.45f), Modulate = new Color(0.92f, 0.64f, 1.0f, 0.82f) };
        root.AddChild(shield);
        Tween t = shield.CreateTween();
        t.TweenProperty(shield, "scale", new Vector2(0.95f, 0.95f), 0.28).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        t.Parallel().TweenProperty(shield, "rotation_degrees", 35f, 0.28);
        t.Parallel().TweenProperty(shield, "modulate:a", 0f, 0.28);
        t.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(shield)) shield.QueueFree(); }));
    }

    private static void SpawnStarBurst(Node2D? root, Vector2 pos, int amount, float velocity, Color startColor)
    {
        if (root == null || !GodotObject.IsInstanceValid(root)) return;
        Texture2D? tex = EngineerTextureCache.Load("res://images/vfx/characters/regent_sparkle.png")
                      ?? EngineerTextureCache.Load("res://images/vfx/vfx_ghostly_power_up/sparkle.png");
        if (tex == null) return;
        var grad = new Gradient { Offsets = new[] { 0f, 0.35f, 1f }, Colors = new[] { startColor, new Color(0.98f, 0.68f, 0.96f, 0.85f), new Color(0.86f, 0.52f, 1.0f, 0f) } };
        var p = new CpuParticles2D
        {
            Position = pos, Material = AdditiveMaterial, Texture = tex, Amount = amount, OneShot = true, Explosiveness = 0.88f, Lifetime = 0.65,
            Spread = 180f, Gravity = new Vector2(0f, -35f), InitialVelocityMin = velocity * 0.45f, InitialVelocityMax = velocity,
            AngularVelocityMin = -140f, AngularVelocityMax = 140f, DampingMin = 85f, DampingMax = 140f,
            ScaleAmountMin = 0.08f, ScaleAmountMax = 0.22f, ColorRamp = grad, Emitting = true
        };
        root.AddChild(p);
        Tween cleanup = p.CreateTween(); cleanup.TweenInterval(0.9);
        cleanup.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(p)) p.QueueFree(); }));
    }

    private static void SpawnDirectionalSparks(Node2D? root, Vector2 pos, Vector2 dir, int amount, float velocity, Color c0, Color c1)
    {
        if (root == null || !GodotObject.IsInstanceValid(root)) return;
        Texture2D? tex = EngineerTextureCache.Load("res://images/vfx/tiny_spark_particle.png")
                      ?? EngineerTextureCache.Load("res://images/vfx/vfx_ghostly_power_up/sparkle.png");
        if (tex == null) return;
        var grad = new Gradient { Offsets = new[] { 0f, 0.45f, 1f }, Colors = new[] { c0, new Color(1.0f, 0.72f, 0.92f, 0.85f), c1 } };
        var p = new CpuParticles2D
        {
            Position = pos, Material = AdditiveMaterial, Texture = tex, Amount = amount, OneShot = true, Explosiveness = 0.92f, Lifetime = 0.48,
            Direction = dir.Normalized(), Spread = 48f, Gravity = new Vector2(0f, 360f),
            InitialVelocityMin = velocity * 0.50f, InitialVelocityMax = velocity,
            ScaleAmountMin = 0.16f, ScaleAmountMax = 0.36f, ColorRamp = grad, Emitting = true
        };
        root.AddChild(p);
        Tween cleanup = p.CreateTween(); cleanup.TweenInterval(0.75);
        cleanup.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(p)) p.QueueFree(); }));
    }
}
