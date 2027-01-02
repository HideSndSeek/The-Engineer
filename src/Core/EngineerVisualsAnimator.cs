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

    private enum ExprKind { None, Focus, Blink, Happy, Cozy, Wince, Sleep, Dead }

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
        public Node2D? ArmLUpperPivot;
        public Node2D? WrenchPivot;
        public Sprite2D? WrenchCoreFlare;
        public Node2D? ArmLPivot;
        public Sprite2D? GauntletGlow;
        public ShaderMaterial? SharedMat;
        public readonly List<(ShaderMaterial Mat, float Sign, bool IsTail)> ClothMats = new();

        public Sprite2D? GroundShadow;
        public Vector2 BaseShadowPos;
        public Vector2 BaseShadowScale;
        public Sprite2D? WrenchSlash;
        public ShaderMaterial? WrenchSlashMat;
        public Tween? SlashTween;

        // Vanilla-StS2-parity Dedicated Multi-Pose & Seated Campfire Sprite Slots (all z_index = 0, auto-activated when PNGs exist!)
        public Sprite2D? PoseOverlay;
        public Sprite2D? SeatedShadow;
        public Sprite2D? SeatedRimSprite;
        public Texture2D?[] AttackPoses = Array.Empty<Texture2D?>();
        public Texture2D?[] CastPoses = Array.Empty<Texture2D?>();
        public Texture2D?[] DeathPoses = Array.Empty<Texture2D?>();
        public Texture2D? BlockPose;
        public Texture2D? HitPose;
        public Texture2D? VictoryPose;
        public Texture2D? RestSeatedPose;
        public Texture2D? RestSleepPose;
        public Texture2D? RestPokePose;
        public Texture2D? RestSeatedRimMask;
        public Texture2D? RestSleepRimMask;
        public Texture2D? RestPokeRimMask;
        public Texture2D? MerchantIdlePose;

        public Node2D? TorqueAura;
        public Sprite2D? OuterGear;
        public Sprite2D? InnerGear;
        public CpuParticles2D? TorqueSparks;
        public Sprite2D? BackOrbitalArc;
        public ShaderMaterial? BackOrbitalMat;
        public Node2D? ClockworkWingsBack;
        public Sprite2D? WingGearL;
        public Sprite2D? WingGearR;
        public Sprite2D? WingPinionL;
        public Sprite2D? WingPinionR;
        public Sprite2D? FormStarCore;
        public Sprite2D? FrontOrbitalArc;
        public ShaderMaterial? FrontOrbitalMat;
        public CpuParticles2D? FrontOrbitSparks;
        public Node2D? VfxRoot;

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
        public float TargetFormGlow;
        public float CurrentFormGlow;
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

        // 20 Independent Spring-Damper Articulated Channels (incl. true 2-bone Shoulder + Elbow Left Arm!)
        public Spring1D RootDx, RootDy, BodyRot, SquashX;
        public Spring1D LegScaleY, LegLRot, LegRRot;
        public Spring1D TorsoRot;
        public Spring1D ArmRRot, ArmLRot, ArmLElbowRot;
        public Spring1D WrenchRot, WrenchDropBlend;
        public Spring1D HeadRot, HeadDy;
        public Spring1D TailRot, HairRot, RibbonRot;
        public Spring1D EarLRot, EarRRot, AhogeRot;

        public float PrevTorsoRot, PrevRootDx, PrevRootDy;
    }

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

    private const float RestHipY = -286f;
    private static readonly Vector2 RestArmRShoulder = new(-80f, -236f);
    private static readonly Vector2 RestArmLShoulder = new(42f, -230f);
    private static readonly Vector2 RestArmLElbowOffset = new(26f, 91f);
    private static readonly Vector2 RestWrenchPos = new(-10f, 132f);
    private static readonly Vector2 FloorWrenchPos = new(-24f, 10f);
    private const float FloorWrenchRotDeg = 32.2f;

    private static Vector2 Rot2D(float x, float y, float deg)
    {
        float rad = Mathf.DegToRad(deg);
        float c = Mathf.Cos(rad), s = Mathf.Sin(rad);
        return new Vector2(x * c - y * s, x * s + y * c);
    }

    /// <summary>
    /// Analytical ray-circle IK locking the 2-bone Silver Mechanical Left Gauntlet fist directly onto
    /// the Great-Wrench shaft during two-handed stances (Combat Idle &amp; Block Guard) with 0.0px clipping
    /// and a naturally tucked far-side shoulder socket at (42, -230)!
    /// </summary>
    private static float SolveArmLGripDeg(float armRDeg, float wrenchDeg)
    {
        Vector2 h = Rot2D(-10f, 132f, armRDeg);
        float hrX = -80f + h.X, hrY = -236f + h.Y;
        Vector2 u = Rot2D(221f / 248.21f, -113f / 248.21f, armRDeg + wrenchDeg);
        const float sx = 42f, sy = -230f, r = 89.9444f;
        float dx = hrX - sx, dy = hrY - sy;
        float b = 2f * (dx * u.X + dy * u.Y);
        float c = dx * dx + dy * dy - r * r;
        float disc = b * b - 4f * c;
        float s;
        if (disc < 0f)
        {
            s = Mathf.Clamp(-b * 0.5f, 150f, 310f);
        }
        else
        {
            float sq = Mathf.Sqrt(disc);
            float s1 = (-b + sq) * 0.5f, s2 = (-b - sq) * 0.5f;
            s = Mathf.Abs(s1 - 248.21f) < Mathf.Abs(s2 - 248.21f) ? s1 : s2;
            s = Mathf.Clamp(s, 160f, 310f);
        }
        float gx = hrX + s * u.X, gy = hrY + s * u.Y;
        float ang = Mathf.RadToDeg(Mathf.Atan2(gy - sy, gx - sx)) - Mathf.RadToDeg(Mathf.Atan2(13f, 89f));
        return Mathf.Clamp(ang, -34f, 24f);
    }

    private static readonly Dictionary<ulong, ArticulatedRigState> RigStates = new();
    private static readonly Dictionary<Creature, NCreatureVisuals> CombatCreatureMap = new();

    private static CanvasItemMaterial? _additiveMat;
    private static CanvasItemMaterial AdditiveMaterial
    {
        get
        {
            if (_additiveMat == null || !GodotObject.IsInstanceValid(_additiveMat))
            {
                _additiveMat = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
            }
            return _additiveMat;
        }
    }

    private static Texture2D? LoadExprTexture(ExprKind kind) => kind switch
    {
        ExprKind.Focus => EngineerTextureCache.LoadMipmapped("res://images/characters/engineer/rig/eng_expr_focus.png"),
        ExprKind.Blink => EngineerTextureCache.LoadMipmapped("res://images/characters/engineer/rig/eng_expr_blink.png"),
        ExprKind.Happy => EngineerTextureCache.LoadMipmapped("res://images/characters/engineer/rig/eng_expr_happy.png"),
        ExprKind.Cozy => EngineerTextureCache.LoadMipmapped("res://images/characters/engineer/rig/eng_expr_cozy.png"),
        ExprKind.Wince => EngineerTextureCache.LoadMipmapped("res://images/characters/engineer/rig/eng_expr_wince.png"),
        ExprKind.Sleep => EngineerTextureCache.LoadMipmapped("res://images/characters/engineer/rig/eng_expr_sleep.png"),
        ExprKind.Dead => EngineerTextureCache.LoadMipmapped("res://images/characters/engineer/rig/eng_expr_dead.png"),
        _ => null
    };

    /// <summary>
    /// Upgrades every rig Sprite2D texture to GPU-mipmapped ImageTexture + LinearWithMipmapsAnisotropic
    /// filtering so scaled/rotated 2D skeletal parts stay as silky and shimmer-free as vanilla Spine2D.
    /// </summary>
    private static void UpgradeRigMipmaps(Node? node)
    {
        if (node == null || !GodotObject.IsInstanceValid(node)) return;
        if (node is Sprite2D sp)
        {
            if (sp.Texture != null)
            {
                string path = sp.Texture.ResourcePath;
                if (!string.IsNullOrEmpty(path) && path.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                {
                    Texture2D? mipped = EngineerTextureCache.LoadMipmapped(path);
                    if (mipped != null) sp.Texture = mipped;
                }
            }
            sp.TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmapsAnisotropic;
        }
        int count = node.GetChildCount();
        for (int i = 0; i < count; i++)
        {
            UpgradeRigMipmaps(node.GetChild(i));
        }
    }

    private static Texture2D? TryLoadDedicatedPose(string resPath)
    {
        if (!ResourceLoader.Exists(resPath)) return null;
        return EngineerTextureCache.LoadMipmapped(resPath);
    }

    private static Texture2D?[] LoadPoseSequence(string prefix, int maxFrames)
    {
        var list = new List<Texture2D?>(maxFrames);
        bool any = false;
        for (int i = 1; i <= maxFrames; i++)
        {
            Texture2D? tex = TryLoadDedicatedPose($"{prefix}_{i}.png");
            list.Add(tex);
            if (tex != null) any = true;
        }
        return any ? list.ToArray() : Array.Empty<Texture2D?>();
    }

    // Unified 1024x1024 floor-anchored canonical pose canvas: feet/floor at y=1024, 1.0 standing height = 800px -> 675px in Visuals local space (exact 1:1 match with the 15-part rig!)
    private const float CanonicalPoseCanvasHeight = 864f;

    private static void ConfigureBottomAnchoredPose(Sprite2D sprite, Texture2D tex, float targetHeightPx = CanonicalPoseCanvasHeight)
    {
        if (sprite.Texture != tex)
        {
            sprite.Texture = tex;
            Vector2 sz = tex.GetSize();
            if (sz.Y > 1f)
            {
                sprite.Centered = false;
                sprite.Offset = new Vector2(-sz.X * 0.5f, -sz.Y);
                float uniformScale = targetHeightPx / sz.Y;
                sprite.Scale = new Vector2(uniformScale, uniformScale);
            }
        }
    }

    private static Texture2D? ResolveDedicatedActionPose(ArticulatedRigState st, out bool isFallenPose)
    {
        isFallenPose = false;

        // 1. Dedicated Side-Lying Donut-Curled Sleeping Campfire Pose (always peaceful sleep, no poke reaction!)
        if (st.Context == RigContext.RestSite && st.RestSleepPose != null)
        {
            return st.RestSleepPose;
        }
        if (st.Context == RigContext.RestSite && st.RestSeatedPose != null)
        {
            return st.RestSeatedPose;
        }

        // 2. Dedicated Merchant Relaxed Pose (matches vanilla animations/merchant/<char>/!)
        if (st.Context == RigContext.Merchant && st.MerchantIdlePose != null && st.ActiveAction == ActionKind.None)
        {
            return st.MerchantIdlePose;
        }

        // 3. Dedicated Multi-Frame Combat Action & Death Poses (matches vanilla ironclad.skel & silent.skel!)
        float u = (st.ActiveAction != ActionKind.None && st.ActionDuration > 0.001f)
            ? Mathf.Clamp(st.ActionTime / st.ActionDuration, 0f, 1f)
            : 0f;

        if (st.IsDead && st.DeathPoses.Length > 0)
        {
            isFallenPose = true;
            if (st.ActiveAction == ActionKind.Death)
            {
                if (u < 0.28f && st.DeathPoses.Length >= 1 && st.DeathPoses[0] != null) return st.DeathPoses[0];
                if (u < 0.58f && st.DeathPoses.Length >= 2 && st.DeathPoses[1] != null) return st.DeathPoses[1];
            }
            for (int i = st.DeathPoses.Length - 1; i >= 0; i--)
            {
                if (st.DeathPoses[i] != null) return st.DeathPoses[i];
            }
        }

        switch (st.ActiveAction)
        {
            case ActionKind.Attack when st.AttackPoses.Length > 0:
            {
                if (u < 0.24f && st.AttackPoses.Length >= 1 && st.AttackPoses[0] != null) return st.AttackPoses[0];
                if (u < 0.37f && st.AttackPoses.Length >= 2 && st.AttackPoses[1] != null) return st.AttackPoses[1];
                if (u < 0.66f && st.AttackPoses.Length >= 3 && st.AttackPoses[2] != null) return st.AttackPoses[2];
                if (u < 0.86f && st.AttackPoses.Length >= 4 && st.AttackPoses[3] != null) return st.AttackPoses[3];
                return null;
            }
            case ActionKind.Cast:
            case ActionKind.PowerUp:
            {
                if (st.CastPoses.Length == 0) return null;
                if (u < 0.22f && st.CastPoses.Length >= 1 && st.CastPoses[0] != null) return st.CastPoses[0];
                if (u < 0.82f && st.CastPoses.Length >= 2 && st.CastPoses[1] != null) return st.CastPoses[1];
                if (u < 0.82f && st.CastPoses.Length >= 1 && st.CastPoses[0] != null) return st.CastPoses[0];
                return null;
            }
            case ActionKind.Block when st.BlockPose != null && u < 0.82f:
                return st.BlockPose;
            case ActionKind.Hit when st.HitPose != null && u < 0.72f:
                return st.HitPose;
            case ActionKind.Victory when st.VictoryPose != null && u >= 0.10f && u < 0.90f:
                return st.VictoryPose;
            default:
                return null;
        }
    }

    public static void RegisterCombatCreature(Creature creature, NCreatureVisuals visuals)
    {
        if (creature == null || !GodotObject.IsInstanceValid(visuals)) return;
        CombatCreatureMap[creature] = visuals;
        if (!visuals.HasMeta("eng_combat_map_hooked"))
        {
            visuals.SetMeta("eng_combat_map_hooked", true);
            visuals.Connect(Node.SignalName.TreeExiting, Callable.From(() =>
            {
                // Defer removal so synchronous Node.Reparent() on NGameOverScreen does not tear down registration!
                Callable.From(() =>
                {
                    if (GodotObject.IsInstanceValid(visuals) && visuals.IsInsideTree()) return;
                    if (CombatCreatureMap.TryGetValue(creature, out var cur) && cur == visuals)
                    {
                        CombatCreatureMap.Remove(creature);
                    }
                }).CallDeferred();
            }));
        }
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
        Node2D? armLUpperPivot = torsoPivot?.GetNodeOrNull<Node2D>("ArmLUpperPivot");
        Node2D? wrenchPivot = torsoPivot?.GetNodeOrNull<Node2D>("WrenchPivot") ?? armRPivot?.GetNodeOrNull<Node2D>("WrenchPivot");
        Node2D? armLPivot = torsoPivot?.GetNodeOrNull<Node2D>("ArmLPivot");
        Sprite2D? torsoSprite = torsoPivot?.GetNodeOrNull<Sprite2D>("Torso");

        ShaderMaterial? sharedMat = (torsoSprite?.Material ?? rigRoot.Material) as ShaderMaterial;
        Node2D? torqueAura = isCombat ? parent?.GetNodeOrNull<Node2D>("TorqueAura") : null;
        Sprite2D? groundShadow = parent?.GetNodeOrNull<Sprite2D>("GroundShadow");
        Node2D? vfxRoot = parent?.GetNodeOrNull<Node2D>("VfxAnchor") ?? parent as Node2D ?? rigRoot;
        Sprite2D? wrenchSlash = vfxRoot?.GetNodeOrNull<Sprite2D>("WrenchSlash");

        // Upgrade every articulated sprite, shadow, and slash texture to GPU mipmaps + anisotropic filtering!
        UpgradeRigMipmaps(rigRoot);
        UpgradeRigMipmaps(groundShadow);
        UpgradeRigMipmaps(wrenchSlash);

        // Persist original rest transforms once via Node metadata so any re-attach after Reparent never captures animated offsets!
        Vector2 basePos;
        Vector2 baseScale;
        if (rigRoot.HasMeta("eng_base_pos") && rigRoot.HasMeta("eng_base_scale"))
        {
            basePos = rigRoot.GetMeta("eng_base_pos").AsVector2();
            baseScale = rigRoot.GetMeta("eng_base_scale").AsVector2();
        }
        else
        {
            basePos = rigRoot.Position;
            baseScale = new Vector2(Mathf.Abs(rigRoot.Scale.X), Mathf.Abs(rigRoot.Scale.Y));
            rigRoot.SetMeta("eng_base_pos", basePos);
            rigRoot.SetMeta("eng_base_scale", baseScale);
        }

        Vector2 baseShadowPos = Vector2.Zero;
        Vector2 baseShadowScale = Vector2.One;
        if (groundShadow != null)
        {
            if (groundShadow.HasMeta("eng_base_pos") && groundShadow.HasMeta("eng_base_scale"))
            {
                baseShadowPos = groundShadow.GetMeta("eng_base_pos").AsVector2();
                baseShadowScale = groundShadow.GetMeta("eng_base_scale").AsVector2();
            }
            else
            {
                baseShadowPos = groundShadow.Position;
                baseShadowScale = groundShadow.Scale;
                groundShadow.SetMeta("eng_base_pos", baseShadowPos);
                groundShadow.SetMeta("eng_base_scale", baseShadowScale);
            }
        }

        var st = new ArticulatedRigState
        {
            RigRoot = rigRoot,
            Hip = hip,
            TailPivot = hip?.GetNodeOrNull<Node2D>("TailPivot"),
            LegLPivot = hip?.GetNodeOrNull<Node2D>("LegLPivot"),
            LegRPivot = hip?.GetNodeOrNull<Node2D>("LegRPivot"),
            TorsoPivot = torsoPivot,
            BackHairLPivot = hip?.GetNodeOrNull<Node2D>("BackHairLPivot") ?? torsoPivot?.GetNodeOrNull<Node2D>("BackHairLPivot"),
            BackHairRPivot = hip?.GetNodeOrNull<Node2D>("BackHairRPivot") ?? torsoPivot?.GetNodeOrNull<Node2D>("BackHairRPivot"),
            RibbonLPivot = torsoPivot?.GetNodeOrNull<Node2D>("RibbonLPivot"),
            RibbonRPivot = torsoPivot?.GetNodeOrNull<Node2D>("RibbonRPivot"),
            HeadPivot = headPivot,
            EarLPivot = headPivot?.GetNodeOrNull<Node2D>("EarLPivot"),
            EarRPivot = headPivot?.GetNodeOrNull<Node2D>("EarRPivot"),
            AhogePivot = headPivot?.GetNodeOrNull<Node2D>("AhogePivot"),
            ExprOverlay = headPivot?.GetNodeOrNull<Sprite2D>("ExprOverlay"),
            ArmRPivot = armRPivot,
            ArmLUpperPivot = armLUpperPivot,
            WrenchPivot = wrenchPivot,
            WrenchCoreFlare = wrenchPivot?.GetNodeOrNull<Sprite2D>("WrenchCoreFlare"),
            ArmLPivot = armLPivot,
            GauntletGlow = armLPivot?.GetNodeOrNull<Sprite2D>("GauntletGlow"),
            SharedMat = sharedMat,
            GroundShadow = groundShadow,
            BaseShadowPos = baseShadowPos,
            BaseShadowScale = baseShadowScale,
            WrenchSlash = wrenchSlash,
            WrenchSlashMat = wrenchSlash?.Material as ShaderMaterial,
            TorqueAura = torqueAura,
            OuterGear = torqueAura?.GetNodeOrNull<Sprite2D>("OuterGear"),
            InnerGear = torqueAura?.GetNodeOrNull<Sprite2D>("InnerGear"),
            TorqueSparks = torqueAura?.GetNodeOrNull<CpuParticles2D>("TorqueSparks"),
            BackOrbitalArc = torqueAura?.GetNodeOrNull<Sprite2D>("BackOrbitalArc"),
            BackOrbitalMat = torqueAura?.GetNodeOrNull<Sprite2D>("BackOrbitalArc")?.Material as ShaderMaterial,
            ClockworkWingsBack = torqueAura?.GetNodeOrNull<Node2D>("ClockworkWingsBack"),
            WingGearL = torqueAura?.GetNodeOrNull<Sprite2D>("ClockworkWingsBack/WingGearL"),
            WingGearR = torqueAura?.GetNodeOrNull<Sprite2D>("ClockworkWingsBack/WingGearR"),
            WingPinionL = torqueAura?.GetNodeOrNull<Sprite2D>("ClockworkWingsBack/WingPinionL"),
            WingPinionR = torqueAura?.GetNodeOrNull<Sprite2D>("ClockworkWingsBack/WingPinionR"),
            FormStarCore = torqueAura?.GetNodeOrNull<Sprite2D>("ClockworkWingsBack/FormStarCore"),
            FrontOrbitalArc = isCombat ? vfxRoot?.GetNodeOrNull<Sprite2D>("FrontOrbitalArc") : null,
            FrontOrbitalMat = isCombat ? vfxRoot?.GetNodeOrNull<Sprite2D>("FrontOrbitalArc")?.Material as ShaderMaterial : null,
            FrontOrbitSparks = isCombat ? vfxRoot?.GetNodeOrNull<CpuParticles2D>("FrontOrbitSparks") : null,
            VfxRoot = vfxRoot,
            Context = ctx,
            BasePos = basePos,
            BaseScale = baseScale,
            FacingSign = rigRoot.Scale.X < 0f ? -1f : 1f,
            IsRelaxed = ctx == RigContext.Merchant,
            TargetTorqueGlow = isCombat ? 0.08f : 0.09f,
            CurrentTorqueGlow = isCombat ? 0.08f : 0.09f,
            TargetCampfireGlow = isRestSite ? 0.88f : 0f,
            CurrentCampfireGlow = isRestSite ? 0.88f : 0f,
        };

        void RegisterClothMat(Node2D? pivot, string spriteName, float sign, bool isTail)
        {
            if (pivot?.GetNodeOrNull<Sprite2D>(spriteName)?.Material is ShaderMaterial cm && cm != sharedMat)
            {
                st.ClothMats.Add((cm, sign, isTail));
            }
        }
        RegisterClothMat(st.TailPivot, "Tail", -0.85f, isTail: true);
        RegisterClothMat(st.BackHairLPivot, "BackHairL", 1.0f, isTail: false);
        RegisterClothMat(st.BackHairRPivot, "BackHairR", 0.85f, isTail: false);
        RegisterClothMat(st.RibbonLPivot, "RibbonL", 0.90f, isTail: false);
        RegisterClothMat(st.RibbonRPivot, "RibbonR", 0.85f, isTail: false);

        // Preload any available dedicated multi-pose & seated campfire artwork (zero errors if not yet present!)
        st.AttackPoses = isCombat ? LoadPoseSequence("res://images/characters/engineer/poses/eng_pose_atk", 4) : Array.Empty<Texture2D?>();
        st.CastPoses = isCombat ? LoadPoseSequence("res://images/characters/engineer/poses/eng_pose_cast", 2) : Array.Empty<Texture2D?>();
        st.DeathPoses = isCombat ? LoadPoseSequence("res://images/characters/engineer/poses/eng_pose_death", 3) : Array.Empty<Texture2D?>();
        st.BlockPose = isCombat ? TryLoadDedicatedPose("res://images/characters/engineer/poses/eng_pose_block_1.png") : null;
        st.HitPose = isCombat ? TryLoadDedicatedPose("res://images/characters/engineer/poses/eng_pose_hit_1.png") : null;
        st.VictoryPose = isCombat ? TryLoadDedicatedPose("res://images/characters/engineer/poses/eng_pose_victory_1.png") : null;
        st.RestSeatedPose = isRestSite ? TryLoadDedicatedPose("res://images/characters/engineer/rest_site/eng_rest_seated.png") : null;
        st.RestSleepPose = isRestSite ? TryLoadDedicatedPose("res://images/characters/engineer/rest_site/eng_rest_sleep.png") : null;
        st.RestPokePose = isRestSite ? TryLoadDedicatedPose("res://images/characters/engineer/rest_site/eng_rest_poke.png") : null;
        st.MerchantIdlePose = (!isCombat && !isRestSite) ? TryLoadDedicatedPose("res://images/characters/engineer/merchant/eng_merchant_idle.png") : null;

        bool hasAnyDedicatedPose = st.AttackPoses.Length > 0 || st.CastPoses.Length > 0 || st.DeathPoses.Length > 0
            || st.BlockPose != null || st.HitPose != null || st.VictoryPose != null
            || st.RestSleepPose != null || st.RestSeatedPose != null || st.MerchantIdlePose != null;

        if (hasAnyDedicatedPose)
        {
            if (isRestSite)
            {
                Texture2D? seatShadowTex = TryLoadDedicatedPose("res://images/characters/engineer/rest_site/eng_rest_shadow.png");
                if (seatShadowTex != null)
                {
                    st.SeatedShadow = new Sprite2D
                    {
                        Name = "SeatedShadow",
                        Visible = false,
                        TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmapsAnisotropic,
                        Position = Vector2.Zero
                    };
                    ConfigureBottomAnchoredPose(st.SeatedShadow, seatShadowTex);
                    rigRoot.AddChild(st.SeatedShadow);
                }
            }

            st.PoseOverlay = new Sprite2D
            {
                Name = "PoseOverlay",
                Visible = false,
                Material = sharedMat,
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmapsAnisotropic,
                Position = Vector2.Zero
            };
            rigRoot.AddChild(st.PoseOverlay);

            if (isRestSite)
            {
                st.RestSeatedRimMask = TryLoadDedicatedPose("res://images/characters/engineer/rest_site/eng_rest_rim_mask.png");
                st.RestSleepRimMask = TryLoadDedicatedPose("res://images/characters/engineer/rest_site/eng_rest_sleep_rim_mask.png");
                st.RestPokeRimMask = TryLoadDedicatedPose("res://images/characters/engineer/rest_site/eng_rest_poke_rim_mask.png");
                Texture2D? initialRim = st.RestSeatedRimMask ?? st.RestSleepRimMask ?? st.RestPokeRimMask;
                if (initialRim != null)
                {
                    st.SeatedRimSprite = new Sprite2D
                    {
                        Name = "SeatedRimMask",
                        Visible = false,
                        Material = AdditiveMaterial,
                        TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmapsAnisotropic,
                        Position = Vector2.Zero
                    };
                    ConfigureBottomAnchoredPose(st.SeatedRimSprite, initialRim);
                    rigRoot.AddChild(st.SeatedRimSprite);
                }
            }
        }

        st.LegScaleY.Reset(isRestSite ? 0.86f : 1.0f);
        st.LegLRot.Reset(isRestSite ? 8f : 0f);
        st.LegRRot.Reset(isRestSite ? 4f : 0f);
        st.TorsoRot.Reset(isRestSite ? 5f : 0f);
        st.ArmRRot.Reset(isRestSite ? 20f : 0f);
        st.ArmLRot.Reset(isRestSite ? 8f : 0f);
        st.ArmLElbowRot.Reset(isRestSite ? 22f : 0f);
        st.WrenchRot.Reset(isRestSite ? 58f : 0f);
        st.WrenchDropBlend.Reset(0f);
        st.RootDx.Reset(0f); st.RootDy.Reset(0f); st.BodyRot.Reset(0f); st.SquashX.Reset(1.0f);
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
        if (!rigRoot.HasMeta("eng_rig_exit_hooked"))
        {
            rigRoot.SetMeta("eng_rig_exit_hooked", true);
            rigRoot.Connect(Node.SignalName.TreeExiting, Callable.From(() =>
            {
                // Defer teardown so synchronous Node.Reparent() on NGameOverScreen preserves live RigStates & death pose!
                Callable.From(() =>
                {
                    if (GodotObject.IsInstanceValid(rigRoot) && rigRoot.IsInsideTree()) return;
                    RigStates.Remove(id);
                    if (GodotObject.IsInstanceValid(rigRoot) && rigRoot.HasMeta("eng_rig_exit_hooked"))
                    {
                        rigRoot.RemoveMeta("eng_rig_exit_hooked");
                    }
                    if (GodotObject.IsInstanceValid(tree) && tree.IsConnected(SceneTree.SignalName.ProcessFrame, tick))
                    {
                        tree.Disconnect(SceneTree.SignalName.ProcessFrame, tick);
                    }
                }).CallDeferred();
            }));
        }
    }

    private static void StepRigFrame(ArticulatedRigState st, Random rng, float dt)
    {
        st.Elapsed += dt;
        float t = st.Elapsed;

        // Smooth shader uniforms
        float targetTorque = st.IsDead ? 0f : st.TargetTorqueGlow;
        if (st.Context == RigContext.RestSite && st.RestHover == RestHoverMode.Smith) targetTorque = 0.72f;
        float targetForm = st.IsDead ? 0f : st.TargetFormGlow;
        st.CurrentTorqueGlow = Mathf.Lerp(st.CurrentTorqueGlow, targetTorque, 1f - Mathf.Exp(-5.5f * dt));
        st.CurrentFormGlow = Mathf.Lerp(st.CurrentFormGlow, targetForm, 1f - Mathf.Exp(-3.6f * dt));
        st.CurrentCampfireGlow = Mathf.Lerp(st.CurrentCampfireGlow, st.TargetCampfireGlow, 1f - Mathf.Exp(-2.8f * dt));
        st.CurrentDesaturate = Mathf.Lerp(st.CurrentDesaturate, st.TargetDesaturate, 1f - Mathf.Exp(-3.5f * dt));

        float flashAmount = 0f;
        if (st.FlashTimer > 0f)
        {
            st.FlashTimer = Math.Max(0f, st.FlashTimer - dt);
            flashAmount = st.FlashDuration > 0.001f ? st.FlashTimer / st.FlashDuration : 0f;
        }

        void SyncCommonShaderParams(ShaderMaterial mat)
        {
            mat.SetShaderParameter("torque_glow", st.CurrentTorqueGlow);
            mat.SetShaderParameter("form_glow", st.CurrentFormGlow);
            mat.SetShaderParameter("campfire_glow", st.CurrentCampfireGlow);
            mat.SetShaderParameter("desaturate", st.CurrentDesaturate);
            if (flashAmount > 0f)
            {
                mat.SetShaderParameter("flash_color", st.FlashColor);
                mat.SetShaderParameter("flash_amount", flashAmount);
            }
            else mat.SetShaderParameter("flash_amount", 0f);
        }

        if (st.SharedMat != null) SyncCommonShaderParams(st.SharedMat);
        for (int i = 0; i < st.ClothMats.Count; i++) SyncCommonShaderParams(st.ClothMats[i].Mat);

        // ------------------------------------------------------------
        // 1. BASE MULTI-LIMB POSTURE TARGETS (ZERO CLIPPING, HUMAN ANATOMY!)
        // ------------------------------------------------------------
        float tRootDx = 0f, tRootDy = 0f, tBodyRot = 0f, tSquashX = 1.0f;
        float tLegSy = 1.0f, tLegL = 0f, tLegR = 0f;
        float tTorso = 0f;
        float tArmR = 0f, tArmL = 0f, tArmLElbow = 0f;
        float tWrenchRot = 0f, tWrenchDrop = 0f, dropArcY = 0f, dropThudRot = 0f;
        bool useTwoHandGrip = false;
        float tHead = 0f, tHeadDy = 0f;
        float tTail = 0f, tHair = 0f, tRib = 0f;
        float tEarL = 0f, tEarR = 0f, tAhoge = 0f;
        float targetGauntletGlow = 0f;
        float stiff = 135f, damp = 15f;

        if (st.IsDead)
        {
            // Grounded Horizontal Lie-Down on Back (躺倒在地): Head left, BOTH legs resting cleanly together, Wrench flat on floor!
            tRootDx = -52f; tRootDy = 102f; tBodyRot = -84f;
            tLegSy = 0.96f; tLegL = -16f; tLegR = 26f;
            tTorso = -6f;
            tArmR = -18f; tArmL = 10f; tArmLElbow = 32f;
            tWrenchRot = 52f; tWrenchDrop = 1f;
            tHead = 12f; tHeadDy = 0f;
            tTail = 36f; tHair = 14f; tRib = 12f;
            tEarL = -26f; tEarR = 26f; tAhoge = -12f;
            stiff = 74f; damp = 13.5f;
        }
        else if (st.Context == RigContext.RestSite && st.IsRestSleeping)
        {
            // Seated peacefully on the campfire log, head gently nodding in sleep, relaxed left arm resting in lap!
            float sb = Mathf.Sin(t * 1.15f);
            tRootDy = 4f;
            tLegSy = 0.85f + sb * 0.012f; tLegL = 10f; tLegR = 6f;
            tTorso = 10f + sb * 1.6f;
            tArmR = 20f + sb * 1.6f;
            tWrenchRot = 58f - sb * 1.4f;
            tArmL = 14f + sb * 1.4f;
            tArmLElbow = 28f + sb * 1.8f;
            tHead = 15f + Mathf.Sin(t * 1.15f - 0.5f) * 2.0f; tHeadDy = 5f + sb * 1.6f;
            tTail = -12f + Mathf.Sin(t * 0.9f) * 4.2f;
            tHair = -5f + Mathf.Sin(t * 1.15f - 0.6f) * 2.2f;
            tRib = -4f + Mathf.Sin(t * 1.15f - 0.8f) * 1.8f;
            tEarL = -20f + sb * 1.8f; tEarR = 20f - sb * 1.8f;
            tAhoge = Mathf.Sin(t * 1.15f) * 3.5f;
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
            // Campfire Log Seat: Shoulder relaxed naturally down, silver forearm extended warmly toward fire!
            float cb = Mathf.Sin(t * 1.62f) + 0.16f * Mathf.Sin(t * 3.24f - 0.55f);
            float cs = Mathf.Sin(t * 0.84f + 0.35f);
            tRootDy = 0f;
            tLegSy = 0.86f + cb * 0.011f; tLegL = 8f; tLegR = 4f;
            tTorso = 5f + cs * 2.1f + cb * 0.6f;
            tArmR = 20f + cb * 1.6f;
            tWrenchRot = 58f - cb * 1.3f;
            tArmL = 8f + cb * 1.8f;
            tArmLElbow = 22f + Mathf.Sin(t * 1.75f) * 5.0f + Mathf.Sin(t * 3.5f) * 1.2f;
            tHead = 3f + Mathf.Sin(t * 1.62f - 0.52f) * 2.4f - cs * 1.1f; tHeadDy = -cb * 1.6f;
            tTail = Mathf.Sin(t * 1.55f - 1.05f) * 13f;
            tHair = Mathf.Sin(t * 1.62f - 0.78f) * 4.5f;
            tRib = Mathf.Sin(t * 1.85f - 0.96f) * 4.0f;
            tEarL = Mathf.Sin(t * 1.25f) * 2.5f; tEarR = -Mathf.Sin(t * 1.25f + 0.45f) * 2.5f;
            tAhoge = Mathf.Sin(t * 2.3f - 0.4f) * 5.0f;

            if (st.RestHover == RestHoverMode.Heal)
            {
                tRootDy = 4f; tLegSy = 0.85f + cb * 0.010f; tTorso += 4.5f; tHead += 10f;
                tArmL = 13f; tArmLElbow = 28f; tEarL -= 14f; tEarR += 14f; tTail *= 0.45f;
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
        else if (st.IsRelaxed)
        {
            // Relaxed Idle (Merchant / Post-Victory): Natural relaxed far shoulder + slightly open silver forearm!
            float b = Mathf.Sin(t * 1.65f) + 0.16f * Mathf.Sin(t * 3.30f - 0.55f);
            float s = Mathf.Sin(t * 0.85f + 0.25f);
            tRootDx = s * 3.0f;
            tLegSy = 0.99f + b * 0.012f; tLegL = 2f + s * 1.2f; tLegR = -2f - s * 1.2f;
            tTorso = s * 2.5f + b * 0.7f;
            tArmR = 18f + b * 1.8f;
            tWrenchRot = 58f - b * 1.5f;
            tArmL = 4f + b * 2.2f;
            tArmLElbow = 16f + Mathf.Sin(t * 1.65f + 0.75f) * 4.5f;
            tHead = -2.2f - s * 1.4f + Mathf.Sin(t * 1.65f - 0.48f) * 2.4f; tHeadDy = -b * 2.0f;
            tTail = Mathf.Sin(t * 1.88f - 1.1f) * 16f;
            tHair = Mathf.Sin(t * 1.75f - 0.78f) * 5.2f;
            tRib = Mathf.Sin(t * 1.98f - 0.95f) * 4.8f;
            tEarL = Mathf.Sin(t * 1.35f) * 2.6f; tEarR = -Mathf.Sin(t * 1.35f + 0.5f) * 2.6f;
            tAhoge = Mathf.Sin(t * 2.45f - 0.35f) * 5.8f;
        }
        else
        {
            // Combat Ready Stance (godot-2d-character-animator):
            // 2-harmonic asymmetric breathing + subtle weight-shift sway + phase-lag cascade (0.0px 2H IK clip!)
            float b = Mathf.Sin(t * 2.35f) + 0.18f * Mathf.Sin(t * 4.70f - 0.60f);
            float s = Mathf.Sin(t * 1.18f + 0.30f);
            tRootDx = s * 3.6f;
            tSquashX = 1.0f - b * 0.010f;
            tLegSy = 0.986f + b * 0.017f;
            tLegL = 1.8f + b * 1.3f + s * 1.4f;
            tLegR = -1.8f - b * 1.3f - s * 1.4f;
            tTorso = s * 2.6f + Mathf.Sin(t * 2.35f - 0.20f) * 1.1f;
            tArmR = 2.0f - b * 2.9f + s * 1.1f;
            tWrenchRot = 2.0f + Mathf.Sin(t * 2.35f - 0.38f) * 3.0f;
            useTwoHandGrip = true;
            tHead = -s * 1.9f + Mathf.Sin(t * 2.35f - 0.48f) * 2.5f; tHeadDy = -b * 2.4f;
            tHair = Mathf.Sin(t * 2.35f - 0.78f) * 6.5f - s * 2.2f;
            tRib = Mathf.Sin(t * 2.55f - 0.95f) * 6.0f - s * 1.8f;
            tTail = Mathf.Sin(t * 2.20f - 1.15f) * 17.5f + s * 3.5f;
            tEarL = Mathf.Sin(t * 1.75f) * 2.8f + b * 1.2f;
            tEarR = -Mathf.Sin(t * 1.75f + 0.55f) * 2.8f - b * 1.2f;
            tAhoge = Mathf.Sin(t * 2.95f - 0.35f) * 7.5f;
        }

        // ------------------------------------------------------------
        // 2. FULL-LIMB CHOREOGRAPHED ACTION TIMELINES (ZERO CLIPPING!)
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
                stiff = 295f; damp = 20.5f;
                switch (st.ActiveAction)
                {
                    case ActionKind.Attack:
                    {
                        useTwoHandGrip = false;
                        // 4-Phase Game-Feel Choreography: right arm cocks cleanly back-left (zero chest clipping, zero layer pop!)
                        if (u < 0.25f)
                        {
                            float e = EaseInCubic(u / 0.25f);
                            tRootDx = -26f * e; tRootDy = 2f * e;
                            tSquashX = Mathf.Lerp(1.0f, 1.038f, e);
                            tLegSy = Mathf.Lerp(1.0f, 0.89f, e);
                            tLegL = 12f * e; tLegR = 5f * e;
                            tTorso = -18f * e; tHead = 13f * e;
                            tArmR = 58f * e; tWrenchRot = -112f * e;
                            tArmL = -10f * e; tArmLElbow = -10f * e;
                            tTail = -24f * e; tEarL = -12f * e; tEarR = 12f * e;
                        }
                        else if (u < 0.44f)
                        {
                            float p = (u - 0.25f) / 0.19f;
                            if (p >= 0.12f && st.ActionMilestone < 1)
                            {
                                st.ActionMilestone = 1;
                                PlayWrenchSlashSweep(st);
                                SpawnBootDust(st.VfxRoot, new Vector2(-14f * st.FacingSign, 152f), new Vector2(-1f * st.FacingSign, -0.22f), 6);
                            }
                            if (p >= 0.42f && st.ActionMilestone < 2)
                            {
                                st.ActionMilestone = 2;
                                SpawnAttackVfx(st.VfxRoot);
                            }
                            float sn = EaseOutQuart(p);
                            tRootDx = Mathf.Lerp(-26f, 58f, sn);
                            tRootDy = -9f * Mathf.Sin(p * Mathf.Pi);
                            tSquashX = Mathf.Lerp(1.038f, 0.968f, sn);
                            tLegSy = Mathf.Lerp(0.89f, 0.96f, sn);
                            tLegL = Mathf.Lerp(12f, 20f, sn);
                            tLegR = Mathf.Lerp(5f, -20f, sn);
                            tTorso = Mathf.Lerp(-18f, 20f, sn);
                            tHead = Mathf.Lerp(13f, -13f, sn);
                            tArmR = Mathf.Lerp(58f, -18f, sn);
                            tWrenchRot = Mathf.Lerp(-112f, 72f, sn);
                            tArmL = Mathf.Lerp(-10f, -16f, sn);
                            tArmLElbow = Mathf.Lerp(-10f, 18f, sn);
                            tTail = 26f * sn; tEarL = -16f * sn; tEarR = 14f * sn;
                            stiff = 335f; damp = 20.5f;
                        }
                        else if (u < 0.56f)
                        {
                            // Local actor impact hold + subtle heavy-wrench recoil (no Engine.time_scale mutation!)
                            float p = (u - 0.44f) / 0.12f;
                            float kick = Mathf.Sin(p * Mathf.Pi);
                            tRootDx = 58f - 4f * kick;
                            tRootDy = 2f * kick;
                            tSquashX = 1.0f + 0.032f * kick;
                            tLegSy = 0.95f - 0.025f * kick;
                            tLegL = 20f; tLegR = -20f;
                            tTorso = 20f - 2.5f * kick; tHead = -13f + 2f * kick;
                            tArmR = -18f + 3f * kick; tWrenchRot = 72f - 8f * kick;
                            tArmL = -16f; tArmLElbow = 18f - 3f * kick;
                            tTail = 28f; tEarL = -14f; tEarR = 12f;
                            stiff = 260f; damp = 21f;
                        }
                        else
                        {
                            float p = (u - 0.56f) / 0.44f;
                            float e = 1f - EaseOutCubic(p);
                            tRootDx = 56f * e; tRootDy = 0f;
                            tSquashX = 1.0f;
                            tLegSy = Mathf.Lerp(0.986f, 0.95f, e);
                            tLegL = 20f * e; tLegR = -20f * e;
                            tTorso = 19f * e; tHead = -12f * e;
                            tArmR = -17f * e; tWrenchRot = 68f * e;
                            tArmL = Mathf.Lerp(SolveArmLGripDeg(2f, 2f), -16f, e);
                            tArmLElbow = 16f * e;
                            stiff = 165f; damp = 15.0f;
                        }
                        break;
                    }
                    case ActionKind.Cast:
                    case ActionKind.PowerUp:
                    {
                        useTwoHandGrip = false;
                        // 3-Phase Anime Cast with natural 2-bone Shoulder + Elbow spell reach (100% attached!)
                        bool isPow = st.ActiveAction == ActionKind.PowerUp;
                        if (u < 0.20f)
                        {
                            float e = EaseInQuad(u / 0.20f);
                            tRootDy = (isPow ? 9f : 6f) * e;
                            tSquashX = 1.0f + (isPow ? 0.035f : 0.025f) * e;
                            tLegSy = 1.0f - (isPow ? 0.07f : 0.05f) * e;
                            tLegL = 6f * e; tLegR = -4f * e;
                            tTorso = 5f * e; tHead = 4f * e;
                            tArmR = 12f * e; tWrenchRot = 36f * e;
                            tArmL = -4f * e; tArmLElbow = -6f * e;
                            tEarL = -6f * e; tEarR = 6f * e;
                            targetGauntletGlow = 0.35f * e;
                        }
                        else if (u < 0.62f)
                        {
                            float p = (u - 0.20f) / 0.42f;
                            float pop = Mathf.Clamp(EaseOutBack(Mathf.Min(1f, p * 1.35f), isPow ? 1.55f : 1.25f), 0f, 1.16f);
                            float hover = Mathf.Sin(p * Mathf.Pi);
                            tRootDy = (isPow ? -28f : -15f) * pop - 3f * hover;
                            tSquashX = 1.0f - (isPow ? 0.032f : 0.022f) * Mathf.Min(1f, pop);
                            tLegSy = 1.0f + (isPow ? 0.038f : 0.018f) * Mathf.Min(1f, pop);
                            tLegL = (isPow ? 12f : 7f) * pop;
                            tLegR = (isPow ? -12f : -7f) * pop;
                            tTorso = (isPow ? -10f : -7f) * pop;
                            tHead = (isPow ? -10f : -7f) * pop;
                            tArmR = 20f * Mathf.Min(1f, pop);
                            tWrenchRot = 60f * Mathf.Min(1f, pop);
                            tArmL = (isPow ? -22f : -14f) * pop;
                            tArmLElbow = (isPow ? -6f : 16f) * pop;
                            tEarL = 13f * pop; tEarR = -13f * pop;
                            tHair = (isPow ? -20f : -13f) * pop;
                            tTail = (isPow ? -22f : -15f) * pop;
                            targetGauntletGlow = Mathf.Min(1f, pop) * (isPow ? 1.0f : 0.90f);
                        }
                        else
                        {
                            float p = (u - 0.62f) / 0.38f;
                            float rem = 1f - EaseInOutSine(p);
                            float landCushion = Mathf.Sin(p * Mathf.Pi);
                            tRootDy = (isPow ? -26f : -14f) * rem + 4f * landCushion;
                            tSquashX = 1.0f + 0.022f * landCushion;
                            tLegSy = 1.0f - 0.035f * landCushion;
                            tLegL = (isPow ? 11f : 7f) * rem;
                            tLegR = (isPow ? -11f : -7f) * rem;
                            tTorso = (isPow ? -9f : -6f) * rem;
                            tHead = (isPow ? -9f : -6f) * rem;
                            tArmR = 20f * rem; tWrenchRot = 60f * rem;
                            tArmL = (isPow ? -20f : -13f) * rem;
                            tArmLElbow = (isPow ? -5f : 14f) * rem;
                            tEarL = 11f * rem; tEarR = -11f * rem;
                            targetGauntletGlow = rem * (isPow ? 0.9f : 0.75f);
                            stiff = 180f; damp = 16.5f;
                        }
                        break;
                    }
                    case ActionKind.Block:
                    {
                        // Snappy 3-Phase Two-Handed Guard Brace (Analytically 2H IK locked, 0.0px clip!)
                        float brace;
                        if (u < 0.24f) brace = EaseOutQuart(u / 0.24f);
                        else if (u < 0.62f) brace = 1.0f + 0.04f * Mathf.Sin(((u - 0.24f) / 0.38f) * Mathf.Pi);
                        else brace = 1f - EaseOutCubic((u - 0.62f) / 0.38f);
                        tRootDx = -10f * brace;
                        tSquashX = 1.0f + 0.034f * brace;
                        tLegSy = 1.0f - 0.085f * brace;
                        tLegL = 10f * brace; tLegR = -12f * brace;
                        tTorso = -6.5f * brace; tHead = 5f * brace;
                        tArmR = -7.5f * brace; tWrenchRot = -3.5f * brace;
                        tEarL = -8f * brace; tEarR = 8f * brace;
                        useTwoHandGrip = true;
                        targetGauntletGlow = brace * 0.92f;
                        stiff = u < 0.24f ? 340f : 220f; damp = 21f;
                        break;
                    }
                    case ActionKind.Hit:
                    {
                        useTwoHandGrip = false;
                        // Instant Frame-1 Knockback + Subtle Trauma Tremor -> Weighted Stagger Recovery!
                        if (u < 0.18f)
                        {
                            if (st.ActionMilestone < 1)
                            {
                                st.ActionMilestone = 1;
                                SpawnBootDust(st.VfxRoot, new Vector2(12f * st.FacingSign, 152f), new Vector2(1f * st.FacingSign, -0.20f), 6);
                            }
                            float sn = EaseOutCubic(u / 0.18f);
                            float tremor = Mathf.Sin(u * 95f) * (1f - sn) * 3.5f;
                            tRootDx = -30f * sn + tremor;
                            tSquashX = 1.0f + 0.038f * sn;
                            tLegSy = Mathf.Lerp(1.0f, 0.90f, sn);
                            tLegL = 14f * sn; tLegR = -14f * sn;
                            tTorso = -15f * sn; tHead = -12f * sn;
                            tArmR = 22f * sn; tWrenchRot = 60f * sn;
                            tArmL = -12f * sn; tArmLElbow = 22f * sn;
                            tEarL = -26f * sn; tEarR = 26f * sn; tTail = 24f * sn;
                            stiff = 360f; damp = 20f;
                        }
                        else
                        {
                            float p = (u - 0.18f) / 0.82f;
                            float dec = Mathf.Exp(-p * 3.4f) * Mathf.Cos(p * Mathf.Pi * 1.4f);
                            float rem = 1f - EaseOutCubic(p);
                            tRootDx = -26f * dec;
                            tSquashX = 1.0f + 0.025f * Math.Max(0f, dec);
                            tLegSy = 1.0f - 0.08f * rem;
                            tLegL = 12f * rem; tLegR = -12f * rem;
                            tTorso = -13f * dec; tHead = -10f * dec;
                            tArmR = 20f * rem; tWrenchRot = 58f * rem;
                            tArmL = -10f * rem; tArmLElbow = 18f * rem;
                            tEarL = -22f * rem; tEarR = 22f * rem;
                            stiff = 175f; damp = 15.5f;
                        }
                        break;
                    }
                    case ActionKind.Victory:
                    {
                        useTwoHandGrip = false;
                        // Anticipation Crouch -> Double Parabolic Cheer Hop with Cute 2-Bone Fist-Pump!
                        if (u < 0.14f)
                        {
                            float e = EaseInQuad(u / 0.14f);
                            tRootDy = 8f * e; tSquashX = 1.0f + 0.036f * e; tLegSy = 1.0f - 0.07f * e;
                            tLegL = 6f * e; tLegR = -4f * e;
                            tTorso = 4f * e; tHead = 4f * e;
                            tArmR = 18f; tWrenchRot = 58f; tArmL = 6f * e; tArmLElbow = 14f * e;
                        }
                        else if (u < 0.88f)
                        {
                            float hu = ((u - 0.14f) / 0.74f) * 2.0f;
                            float f = hu - Mathf.Floor(hu);
                            float air = f < 0.5f ? EaseOutQuad(f * 2f) : (1f - EaseInQuad((f - 0.5f) * 2f));
                            float squash = (f < 0.12f || f > 0.88f) ? 1f : 0f;
                            tRootDy = -38f * air + 4f * squash;
                            tSquashX = 1.0f - 0.034f * air + 0.032f * squash;
                            tLegSy = 0.98f + 0.04f * air - 0.05f * squash;
                            tLegL = 20f * air; tLegR = -6f * air;
                            tTorso = Mathf.Sin(hu * Mathf.Pi * 2f) * 5.2f;
                            tHead = -9f * air;
                            tArmR = 20f; tWrenchRot = 60f;
                            tArmL = -22f * air + 4f * (1f - air);
                            tArmLElbow = -10f * air + 16f * (1f - air);
                            tEarL = 14f * air; tEarR = -14f * air;
                            tTail = Mathf.Sin(u * Mathf.Pi * 6.5f) * 26f;
                            targetGauntletGlow = air * 0.72f;
                        }
                        else
                        {
                            if (st.ActionMilestone < 1)
                            {
                                st.ActionMilestone = 1;
                                SpawnBootDust(st.VfxRoot, new Vector2(0f, 154f), new Vector2(0f, -1f), 6);
                            }
                            float p = (u - 0.88f) / 0.12f;
                            float land = Mathf.Sin(p * Mathf.Pi);
                            tRootDy = 5f * land; tSquashX = 1.0f + 0.030f * land; tLegSy = 1.0f - 0.045f * land;
                            tArmR = 20f; tWrenchRot = 60f; tArmL = 4f; tArmLElbow = 16f;
                            tTail = Mathf.Sin(u * Mathf.Pi * 5f) * 16f * (1f - p);
                        }
                        break;
                    }
                    case ActionKind.Death:
                    {
                        useTwoHandGrip = false;
                        // Grounded Horizontal Back-Fall Lie-Down (躺倒在地) + Great-Wrench clatters cleanly on floor!
                        if (u < 0.22f)
                        {
                            float p = u / 0.22f;
                            tRootDx = -20f * p; tRootDy = -6f * Mathf.Sin(p * Mathf.Pi); tBodyRot = -14f * p;
                            tLegSy = Mathf.Lerp(1.0f, 0.96f, p);
                            tLegL = 8f * p; tLegR = -6f * p;
                            tTorso = -10f * p; tHead = -8f * p;
                            tArmR = 20f * p; tWrenchRot = 52f * p; tArmL = -8f * p; tArmLElbow = 20f * p;
                            tWrenchDrop = 0f;
                            tEarL = -22f * p; tEarR = 22f * p; tTail = 18f * p;
                        }
                        else if (u < 0.64f)
                        {
                            if (st.ActionMilestone < 1)
                            {
                                st.ActionMilestone = 1;
                                SpawnDeathCogScatter(st.VfxRoot);
                            }
                            float p = (u - 0.22f) / 0.42f;
                            float e = p * p;
                            tRootDx = Mathf.Lerp(-20f, -52f, p);
                            tRootDy = Mathf.Lerp(0f, 102f, e);
                            tBodyRot = Mathf.Lerp(-14f, -84f, e);
                            tLegSy = 0.96f;
                            tLegL = Mathf.Lerp(8f, -16f, e);
                            tLegR = Mathf.Lerp(-6f, 26f, e);
                            tTorso = Mathf.Lerp(-10f, -6f, e);
                            tHead = Mathf.Lerp(-8f, 12f, e);
                            tArmR = Mathf.Lerp(20f, -18f, e);
                            tArmL = Mathf.Lerp(-8f, 10f, e);
                            tArmLElbow = Mathf.Lerp(20f, 32f, e);
                            tWrenchRot = 52f;
                            tWrenchDrop = e;
                            dropArcY = 44f * Mathf.Sin(p * Mathf.Pi);
                            tEarL = -26f; tEarR = 26f;
                            tTail = Mathf.Lerp(18f, 36f, e);
                        }
                        else
                        {
                            if (st.ActionMilestone < 2)
                            {
                                st.ActionMilestone = 2;
                                st.ForcedExpr = ExprKind.Dead;
                                st.ForcedExprTimer = 99999f;
                                SpawnDeathWisps(st.VfxRoot);
                                SpawnBootDust(st.VfxRoot, new Vector2(-36f * st.FacingSign, 156f), new Vector2(0f, -1f), 10);
                            }
                            float p = (u - 0.64f) / 0.36f;
                            float thud = Mathf.Sin(p * Mathf.Pi) * Mathf.Exp(-p * 3.8f);
                            tRootDx = -52f; tRootDy = 102f - 8f * thud; tBodyRot = -84f + 4f * thud;
                            tLegSy = 0.96f; tLegL = -16f; tLegR = 26f;
                            tTorso = -6f; tHead = 12f - 4f * thud;
                            tArmR = -18f; tArmL = 10f; tArmLElbow = 32f;
                            tWrenchRot = 52f; tWrenchDrop = 1f;
                            dropArcY = 12f * thud;
                            dropThudRot = -4.5f * thud;
                            tEarL = -26f; tEarR = 26f; tTail = 36f;
                            stiff = 95f; damp = 16f;
                        }
                        break;
                    }
                    case ActionKind.RestSmith:
                    {
                        useTwoHandGrip = false;
                        // 3-Strike Zero-Clip Overhead Forging Sequence + Proud Gauntlet Cheer!
                        if (u < 0.82f)
                        {
                            float cycle = (u / 0.82f) * 3.0f;
                            int beatIdx = (int)cycle;
                            float frac = cycle - beatIdx;
                            if (frac < 0.44f)
                            {
                                float p = frac / 0.44f;
                                tRootDy = Mathf.Lerp(8f, 0f, p);
                                tLegSy = Mathf.Lerp(0.86f, 0.94f, p);
                                tLegL = 10f; tLegR = 4f;
                                tTorso = Mathf.Lerp(6f, -14f, p);
                                tHead = 9f * p;
                                tArmR = Mathf.Lerp(14f, 30f, p);
                                tWrenchRot = Mathf.Lerp(46f, -100f, p);
                                tArmL = Mathf.Lerp(4f, -10f, p); tArmLElbow = Mathf.Lerp(16f, -6f, p);
                                tEarL = 10f * p; tEarR = -10f * p;
                            }
                            else
                            {
                                if (st.ActionMilestone <= beatIdx)
                                {
                                    st.ActionMilestone = beatIdx + 1;
                                    TriggerFlash(st, new Color(1.0f, 0.88f, 0.56f, 1f), 0.16f);
                                    SpawnSmithAnvilHitVfx(st.VfxRoot, isFinalHit: beatIdx == 2);
                                }
                                float p = (frac - 0.44f) / 0.56f;
                                float smash = Mathf.Sin(Mathf.Min(1f, p * 1.85f) * Mathf.Pi * 0.5f);
                                tRootDy = 4f * smash;
                                tLegSy = Mathf.Lerp(0.94f, 0.86f, smash);
                                tLegL = 14f * smash; tLegR = -10f * smash;
                                tTorso = Mathf.Lerp(-14f, 18f, smash);
                                tHead = -10f * smash;
                                tArmR = Mathf.Lerp(30f, -18f, smash);
                                tWrenchRot = Mathf.Lerp(-100f, 54f, smash);
                                tArmL = Mathf.Lerp(-10f, -14f, smash); tArmLElbow = Mathf.Lerp(-6f, 16f, smash);
                                tTail = 22f * smash;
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
                            tRootDy = -18f * hop; tLegSy = 0.90f; tLegL = 14f * hop; tLegR = -4f * hop;
                            tTorso = -4f * hop; tHead = -8f * hop;
                            tArmR = 14f; tWrenchRot = 48f;
                            tArmL = -18f * hop; tArmLElbow = -6f * hop;
                            tEarL = 12f * hop; tEarR = -12f * hop;
                        }
                        break;
                    }
                    case ActionKind.RestTinker:
                    {
                        useTwoHandGrip = false;
                        float hop = Mathf.Sin(u * Mathf.Pi);
                        tRootDy = 8f - 24f * hop; tLegSy = 0.84f + 0.06f * hop;
                        tTorso = Mathf.Sin(u * Mathf.Pi * 2f) * 7f;
                        tArmR = 14f; tWrenchRot = 48f;
                        tArmL = -16f * hop; tArmLElbow = 12f * hop;
                        tHead = -8f * hop; tEarL = 12f * hop; tEarR = -12f * hop;
                        targetGauntletGlow = hop * 0.85f;
                        break;
                    }
                    case ActionKind.RestPoke:
                    {
                        useTwoHandGrip = false;
                        float hop = Mathf.Sin(u * Mathf.Pi);
                        tRootDy = 8f - 28f * hop; tLegSy = 0.90f; tLegL = 14f * hop; tLegR = -4f * hop;
                        tTorso = -6f * Mathf.Sin(u * Mathf.Pi * 2f);
                        tHead = -10f * hop;
                        tArmR = 20f; tWrenchRot = 58f;
                        tArmL = -16f * hop + 6f * (1f - hop);
                        tArmLElbow = -8f * hop + 20f * (1f - hop);
                        tEarL = (u < 0.35f ? -24f : 14f) * hop;
                        tEarR = (u < 0.35f ? 24f : -14f) * hop;
                        tTail = 22f * hop;
                        if (u > 0.32f && st.ActionMilestone < 1)
                        {
                            st.ActionMilestone = 1;
                            SetForcedExpr(st, ExprKind.Happy, 0.90f);
                        }
                        break;
                    }
                    case ActionKind.RestQuirkTinker:
                    {
                        useTwoHandGrip = false;
                        float w = Mathf.Sin(u * Mathf.Pi);
                        float tap = Mathf.Sin(u * Mathf.Pi * 4f);
                        tRootDy = 8f; tLegSy = 0.82f + 0.02f * w; tLegL = 14f; tLegR = 10f;
                        tTorso = 4f - 4f * w;
                        tArmR = 20f; tWrenchRot = 58f;
                        tArmL = 6f - 10f * w; tArmLElbow = 20f + tap * 10f * w;
                        tHead = -6f * w; tEarL = 8f * w; tEarR = -8f * w;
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
                        useTwoHandGrip = false;
                        if (u < 0.72f)
                        {
                            float p = u / 0.72f;
                            float nod = Mathf.Sin(p * Mathf.Pi * 0.5f);
                            tRootDy = Mathf.Lerp(8f, 12f, nod);
                            tLegSy = Mathf.Lerp(0.82f, 0.80f, nod); tLegL = 16f; tLegR = 12f;
                            tTorso = 6f + 6f * nod;
                            tArmR = 20f; tWrenchRot = 58f;
                            tArmL = Mathf.Lerp(8f, 14f, nod);
                            tArmLElbow = Mathf.Lerp(22f, 30f, nod);
                            tHead = 15f * nod; tHeadDy = 5f * nod;
                            tEarL = -18f * nod; tEarR = 18f * nod;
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
                            tRootDy = 8f - 12f * jolt; tHead = -8f * jolt;
                            tArmR = 20f; tWrenchRot = 58f;
                            tArmL = -12f * jolt + 10f * (1f - jolt);
                            tArmLElbow = -6f * jolt + 24f * (1f - jolt);
                            tEarL = 14f * jolt; tEarR = -14f * jolt;
                        }
                        break;
                    }
                }
            }
        }

        // Compute analytically locked two-handed left-arm target when gripping Great-Wrench!
        if (useTwoHandGrip) { tArmL = SolveArmLGripDeg(tArmR, tWrenchRot); tArmLElbow = 0f; }
        tArmL = Mathf.Clamp(tArmL, -34f, 24f);
        tArmLElbow = Mathf.Clamp(tArmLElbow, -24f, 40f);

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
        float bodyRot = st.BodyRot.Step(tBodyRot, stiff * 0.9f, damp, dt);
        float sqx = Mathf.Clamp(st.SquashX.Step(tSquashX, stiff * 0.95f, damp, dt), 0.955f, 1.045f);
        float lsy = Mathf.Clamp(st.LegScaleY.Step(tLegSy, stiff, damp, dt), 0.74f, 1.08f);
        float legL = st.LegLRot.Step(tLegL, stiff * 0.9f, damp, dt);
        float legR = st.LegRRot.Step(tLegR, stiff * 0.9f, damp, dt);
        float trot = st.TorsoRot.Step(tTorso, stiff, damp, dt);
        float armR = st.ArmRRot.Step(tArmR, stiff * 1.08f, damp, dt);
        float wrot = st.WrenchRot.Step(tWrenchRot, stiff * 1.12f, damp * 0.94f, dt);
        float armL = useTwoHandGrip
            ? SolveArmLGripDeg(armR, wrot)
            : Mathf.Clamp(st.ArmLRot.Step(tArmL, stiff * 1.08f, damp, dt), -34f, 24f);
        float armLElbow = useTwoHandGrip
            ? 0f
            : Mathf.Clamp(st.ArmLElbowRot.Step(tArmLElbow, stiff * 1.10f, damp * 0.96f, dt), -24f, 40f);
        if (useTwoHandGrip) { st.ArmLRot.Reset(armL); st.ArmLElbowRot.Reset(0f); }
        float dropBlend = Mathf.Clamp(st.WrenchDropBlend.Step(tWrenchDrop, 110f, 16f, dt), 0f, 1f);

        float torsoVel = (trot - st.PrevTorsoRot) / dt;
        float rootVelX = (rdx - st.PrevRootDx) / dt;
        float rootVelY = (rdy - st.PrevRootDy) / dt;
        st.PrevTorsoRot = trot; st.PrevRootDx = rdx; st.PrevRootDy = rdy;

        float hairInertia = Mathf.Clamp(-torsoVel * 0.095f - rootVelX * 0.038f, -24f, 24f);
        float tailInertia = Mathf.Clamp(torsoVel * 0.10f - rootVelX * 0.040f, -26f, 26f);
        float headInertia = Mathf.Clamp(-torsoVel * 0.040f, -11f, 11f);
        float ahogeInertia = Mathf.Clamp(-torsoVel * 0.125f - rootVelY * 0.050f, -24f, 24f);

        float hrot = st.HeadRot.Step(tHead + headInertia, stiff * 0.85f, damp * 0.90f, dt);
        float hdy = st.HeadDy.Step(tHeadDy, stiff * 0.85f, damp * 0.90f, dt);
        float tail = st.TailRot.Step(tTail + tailInertia, 85f, 9.6f, dt);
        float hair = st.HairRot.Step(tHair + hairInertia, 78f, 9.2f, dt);
        float rib = st.RibbonRot.Step(tRib + hairInertia * 0.82f, 82f, 9.2f, dt);
        float el = st.EarLRot.Step(tEarL + ahogeInertia * 0.38f, 160f, 13f, dt);
        float er = st.EarRRot.Step(tEarR - ahogeInertia * 0.38f, 160f, 13f, dt);
        float ah = st.AhogeRot.Step(tAhoge + ahogeInertia, 125f, 8.2f, dt);

        // ------------------------------------------------------------
        // 5. APPLY CRISP 15-PART HIERARCHICAL BONE TRANSFORMS OR DEDICATED MULTI-POSE FRAME (ALL z_index = 0!)
        // ------------------------------------------------------------
        bool isFallenPose = false;
        Texture2D? dedicatedPose = st.PoseOverlay != null ? ResolveDedicatedActionPose(st, out isFallenPose) : null;
        bool usingDedicatedPose = dedicatedPose != null && st.PoseOverlay != null && GodotObject.IsInstanceValid(st.PoseOverlay);

        if (usingDedicatedPose)
        {
            if (st.Hip != null) st.Hip.Visible = false;
            st.PoseOverlay!.Visible = true;
            ConfigureBottomAnchoredPose(st.PoseOverlay, dedicatedPose!);

            if (st.Context == RigContext.RestSite)
            {
                // Peaceful side-lying donut-curled kitten sleeping breath nestled right on top of the campfire log!
                // Slight -6 deg tilt matches the angled top ridge of the log (auto-mirrors via FacingSign on right log!).
                float sb = Mathf.Sin(t * 1.12f);
                float ss = Mathf.Sin(t * 0.78f + 0.35f);
                st.RigRoot.Position = st.BasePos;
                st.RigRoot.Scale = new Vector2(
                    st.BaseScale.X * (1f - sb * 0.012f) * st.FacingSign,
                    st.BaseScale.Y * (1f + sb * 0.022f));
                st.PoseOverlay.RotationDegrees = -6.0f + ss * 0.65f;

                if (st.SeatedShadow != null && GodotObject.IsInstanceValid(st.SeatedShadow))
                {
                    st.SeatedShadow.Visible = true;
                }
                if (st.SeatedRimSprite != null && GodotObject.IsInstanceValid(st.SeatedRimSprite))
                {
                    Texture2D? matchedRim = st.RestSleepRimMask ?? st.RestSeatedRimMask;
                    if (matchedRim != null && st.CurrentCampfireGlow > 0.02f)
                    {
                        ConfigureBottomAnchoredPose(st.SeatedRimSprite, matchedRim);
                        float flick = 0.78f + 0.14f * Mathf.Sin(t * 5.2f) + 0.08f * Mathf.Sin(t * 9.3f + 1.4f);
                        st.SeatedRimSprite.Visible = true;
                        st.SeatedRimSprite.RotationDegrees = st.PoseOverlay.RotationDegrees;
                        st.SeatedRimSprite.Modulate = new Color(1.0f, 0.68f, 0.38f, st.CurrentCampfireGlow * 0.68f * flick);
                    }
                    else
                    {
                        st.SeatedRimSprite.Visible = false;
                    }
                }
            }
            else if (isFallenPose)
            {
                // Grounded dedicated Death collapse — stays flat on floor without artificial -84 deg rotation!
                st.RigRoot.Position = st.BasePos + new Vector2(rdx * 0.35f * st.FacingSign, 10f);
                st.RigRoot.Scale = new Vector2(st.BaseScale.X * st.FacingSign, st.BaseScale.Y);
                st.PoseOverlay.RotationDegrees = 0f;
            }
            else
            {
                // Dedicated multi-frame Combat / Merchant pose with full dynamic lunge, hop & squash-stretch juice!
                float dyMul = st.ActiveAction == ActionKind.Attack ? 0.55f : 1.0f;
                float dxMul = st.ActiveAction == ActionKind.Attack ? 0.70f : 1.0f;
                st.RigRoot.Position = st.BasePos + new Vector2(rdx * dxMul * st.FacingSign, rdy * dyMul);
                st.RigRoot.Scale = new Vector2(st.BaseScale.X * sqx * st.FacingSign, st.BaseScale.Y * (2f - sqx));
                st.PoseOverlay.RotationDegrees = 0f;
            }
        }
        else
        {
            if (st.Hip != null) st.Hip.Visible = true;
            if (st.PoseOverlay != null && GodotObject.IsInstanceValid(st.PoseOverlay)) st.PoseOverlay.Visible = false;
            if (st.SeatedShadow != null && GodotObject.IsInstanceValid(st.SeatedShadow)) st.SeatedShadow.Visible = false;
            if (st.SeatedRimSprite != null && GodotObject.IsInstanceValid(st.SeatedRimSprite)) st.SeatedRimSprite.Visible = false;

            st.RigRoot.Position = st.BasePos + new Vector2(rdx * st.FacingSign, rdy);
            st.RigRoot.Scale = new Vector2(st.BaseScale.X * sqx * st.FacingSign, st.BaseScale.Y);
        }

        // Drive Spine-like root-pinned cloth/hair/tail wave inertia smoothly inside safe 20px border!
        for (int i = 0; i < st.ClothMats.Count; i++)
        {
            var (cm, sign, isTail) = st.ClothMats[i];
            float rawImp = st.IsDead ? 0f : ((isTail ? tailInertia : hairInertia) * 0.00145f * sign);
            cm.SetShaderParameter("bend_impulse", Mathf.Clamp(rawImp, -0.040f, 0.040f));
        }

        // Drive painterly ground contact shadow (contracts on airborne hops, widens cleanly on Death collapse, hides if dedicated seated shadow is active!)
        if (st.GroundShadow != null && GodotObject.IsInstanceValid(st.GroundShadow))
        {
            bool seatedShadowActive = usingDedicatedPose && st.Context == RigContext.RestSite
                && st.SeatedShadow != null && GodotObject.IsInstanceValid(st.SeatedShadow);
            st.GroundShadow.Visible = !seatedShadowActive;
            float airShrink = Mathf.Clamp(1f + rdy * 0.0065f, 0.70f, 1.05f);
            float deadWidenX = Mathf.Lerp(1f, 1.48f, dropBlend);
            float deadScaleY = Mathf.Lerp(1f, 0.88f, dropBlend);
            float deadShiftX = Mathf.Lerp(0f, -26f, dropBlend);
            float baseAlpha = st.Context == RigContext.Merchant ? 0.82f : 0.88f;
            st.GroundShadow.Position = st.BaseShadowPos + new Vector2((rdx + deadShiftX) * st.FacingSign, 0f);
            st.GroundShadow.Scale = new Vector2(
                st.BaseShadowScale.X * airShrink * deadWidenX,
                st.BaseShadowScale.Y * airShrink * deadScaleY);
            st.GroundShadow.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(baseAlpha * airShrink, 0.42f, 0.92f));
        }

        if (st.Hip != null)
        {
            st.Hip.Position = new Vector2(0f, RestHipY * lsy);
            st.Hip.RotationDegrees = bodyRot;
        }
        if (st.TailPivot != null) st.TailPivot.RotationDegrees = tail;
        if (st.BackHairLPivot != null)
        {
            if (st.BackHairLPivot.GetParent() == st.Hip)
            {
                st.BackHairLPivot.Position = Rot2D(-84f, -267f, trot);
                st.BackHairLPivot.RotationDegrees = trot + hair;
            }
            else st.BackHairLPivot.RotationDegrees = hair;
        }
        if (st.BackHairRPivot != null)
        {
            if (st.BackHairRPivot.GetParent() == st.Hip)
            {
                st.BackHairRPivot.Position = Rot2D(82f, -187f, trot);
                st.BackHairRPivot.RotationDegrees = trot - hair * 0.72f;
            }
            else st.BackHairRPivot.RotationDegrees = -hair * 0.72f;
        }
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
        if (st.WrenchPivot != null && st.TorsoPivot != null)
        {
            // Keep WrenchPivot continuously in front of Torso/Head and directly behind the gripping right hand (ArmR)!
            // Never teleport behind Torso while the near-side right arm holds the handle in front of Torso.
            Vector2 heldInTorso = RestArmRShoulder + Rot2D(RestWrenchPos.X, RestWrenchPos.Y, armR);
            float heldRotInTorso = armR + wrot;
            if (dropBlend > 0.001f)
            {
                // Smoothly detach from ArmR and land 100% HORIZONTALLY FLAT on the floor foreground!
                Vector2 hipPos = new(0f, RestHipY * lsy);
                float worldTorsoRot = bodyRot + trot;
                Vector2 heldInRig = hipPos + Rot2D(heldInTorso.X, heldInTorso.Y, worldTorsoRot);
                float heldRotInRig = worldTorsoRot + heldRotInTorso;
                Vector2 floorInRig = new(FloorWrenchPos.X - rdx, FloorWrenchPos.Y - rdy - dropArcY);
                float floorRotInRig = FloorWrenchRotDeg + dropThudRot;
                Vector2 curInRig = heldInRig.Lerp(floorInRig, dropBlend);
                float curRotInRig = Mathf.Lerp(heldRotInRig, floorRotInRig, dropBlend);
                st.WrenchPivot.Position = Rot2D(curInRig.X - hipPos.X, curInRig.Y - hipPos.Y, -worldTorsoRot);
                st.WrenchPivot.RotationDegrees = curRotInRig - worldTorsoRot;
            }
            else
            {
                st.WrenchPivot.Position = heldInTorso;
                st.WrenchPivot.RotationDegrees = heldRotInTorso;
            }
        }
        if (st.ArmLUpperPivot != null)
        {
            st.ArmLUpperPivot.Position = RestArmLShoulder;
            st.ArmLUpperPivot.RotationDegrees = armL;
        }
        if (st.ArmLPivot != null)
        {
            // True 2-bone FK: Silver forearm mathematically welded to the exact mechanical elbow ball-joint!
            st.ArmLPivot.Position = RestArmLShoulder + Rot2D(RestArmLElbowOffset.X, RestArmLElbowOffset.Y, armL);
            st.ArmLPivot.RotationDegrees = armL + armLElbow;
        }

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
        // 6. PAINTERLY ANIME FACIAL EXPRESSION OVERLAY (9 EXPRESSIONS!)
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
            showExpr = ExprKind.Sleep; exprAlpha = 0.88f;
        }
        else
        {
            // Persistent context baseline expression: Campfire -> Cozy warm smile; Combat -> crisp default!
            ExprKind baseExpr = (st.Context == RigContext.RestSite && st.RestHover != RestHoverMode.Smith)
                ? ExprKind.Cozy
                : ExprKind.None;

            if (st.BlinkPhase >= 0f)
            {
                st.BlinkPhase += dt;
                const float closeDur = 0.055f, holdDur = 0.045f, openDur = 0.095f;
                float total = closeDur + holdDur + openDur;
                if (st.BlinkPhase < closeDur) { showExpr = ExprKind.Blink; exprAlpha = st.BlinkPhase / closeDur; }
                else if (st.BlinkPhase < closeDur + holdDur) { showExpr = ExprKind.Blink; exprAlpha = 1f; }
                else if (st.BlinkPhase < total)
                {
                    float openP = (st.BlinkPhase - closeDur - holdDur) / openDur;
                    if (baseExpr != ExprKind.None && openP > 0.5f) { showExpr = baseExpr; exprAlpha = 1f; }
                    else { showExpr = ExprKind.Blink; exprAlpha = 1f - openP; }
                }
                else
                {
                    st.BlinkPhase = -1f;
                    showExpr = baseExpr; exprAlpha = baseExpr != ExprKind.None ? 1f : 0f;
                    if (st.DoubleBlinkQueued) { st.DoubleBlinkQueued = false; st.BlinkCooldown = 0.12f; }
                    else { st.BlinkCooldown = 2.6f + (float)rng.NextDouble() * 3.6f; st.DoubleBlinkQueued = rng.NextDouble() < 0.24; }
                }
            }
            else
            {
                st.BlinkCooldown -= dt;
                if (st.BlinkCooldown <= 0f) st.BlinkPhase = 0f;
                showExpr = baseExpr;
                exprAlpha = baseExpr != ExprKind.None ? 1f : 0f;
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
        // 7. 3-LAYER DEPTH-OCCLUDED TORQUE & CLOCKWORK FORM AURA (COMBAT, z_index = 0!)
        //    Back Layer (TorqueAura + BackOrbitalArc + ClockworkWingsBack)
        //      -> Middle Layer (%Visuals)
        //      -> Foreground Occlusion Layer (VfxAnchor/FrontOrbitalArc + FrontOrbitSparks)
        // ------------------------------------------------------------
        if (st.Context == RigContext.Combat && st.TorqueAura != null && GodotObject.IsInstanceValid(st.TorqueAura))
        {
            float tg = st.CurrentTorqueGlow;
            float fg = st.CurrentFormGlow;
            float spinSpeed = st.IsDead ? 0f : (0.30f + tg * 1.95f + fg * 0.65f);
            float breathe = 1.0f + 0.03f * Mathf.Sin(t * 2.55f);

            if (st.OuterGear != null && GodotObject.IsInstanceValid(st.OuterGear))
            {
                st.OuterGear.Rotation += dt * spinSpeed;
                float s = (0.48f + 0.16f * tg + 0.08f * fg) * breathe;
                st.OuterGear.Scale = new Vector2(s, s);
                st.OuterGear.Modulate = new Color(
                    Mathf.Lerp(0.90f, 1.0f, fg),
                    Mathf.Lerp(0.54f + 0.18f * tg, 0.82f, fg),
                    Mathf.Lerp(1.0f, 0.54f, fg),
                    st.IsDead ? 0f : Mathf.Clamp(0.12f + 0.56f * tg + 0.22f * fg, 0f, 0.82f));
            }
            if (st.InnerGear != null && GodotObject.IsInstanceValid(st.InnerGear))
            {
                st.InnerGear.Rotation -= dt * spinSpeed * 1.48f;
                float s = (0.64f + 0.22f * tg + 0.10f * fg) * breathe;
                st.InnerGear.Scale = new Vector2(s, s);
                st.InnerGear.Modulate = new Color(1.0f, 0.80f + 0.12f * Mathf.Max(tg, fg), 0.56f, st.IsDead ? 0f : Mathf.Clamp(0.10f + 0.60f * tg + 0.24f * fg, 0f, 0.86f));
            }
            if (st.TorqueSparks != null && GodotObject.IsInstanceValid(st.TorqueSparks))
            {
                st.TorqueSparks.Emitting = !st.IsDead;
                st.TorqueSparks.SpeedScale = 0.75f + tg * 1.35f + fg * 0.45f;
                st.TorqueSparks.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(0.35f + 0.65f * Mathf.Max(tg, fg), 0f, 1f));
            }

            // Synchronized Back + Front Tilted Orbital Ring (wraps cleanly behind & in front of the Engineer!)
            float actionPulse = (st.ActiveAction == ActionKind.Cast || st.ActiveAction == ActionKind.PowerUp)
                ? Mathf.Sin(Mathf.Clamp(st.ActionTime / Math.Max(0.01f, st.ActionDuration), 0f, 1f) * Mathf.Pi) * 0.78f
                : 0f;
            float orbitIntensity = st.IsDead
                ? 0f
                : Mathf.Clamp(Mathf.Max(Mathf.Max(0f, (tg - 0.20f) * 1.15f), fg * 0.92f) + actionPulse, 0f, 1.0f);
            float orbitSpin = 1.05f + tg * 1.35f + fg * 0.75f;
            float orbitBobY = Mathf.Sin(t * 2.35f) * 3.5f;
            float orbitTilt = -0.174533f + Mathf.Sin(t * 1.15f) * 0.035f;

            if (st.BackOrbitalArc != null && GodotObject.IsInstanceValid(st.BackOrbitalArc) && st.BackOrbitalMat != null)
            {
                st.BackOrbitalArc.Visible = orbitIntensity > 0.01f;
                st.BackOrbitalArc.Position = new Vector2(0f, 20f + orbitBobY);
                st.BackOrbitalArc.Rotation = orbitTilt;
                st.BackOrbitalMat.SetShaderParameter("intensity", orbitIntensity);
                st.BackOrbitalMat.SetShaderParameter("spin_speed", orbitSpin);
                st.BackOrbitalMat.SetShaderParameter("form_mix", fg);
            }
            if (st.FrontOrbitalArc != null && GodotObject.IsInstanceValid(st.FrontOrbitalArc) && st.FrontOrbitalMat != null)
            {
                st.FrontOrbitalArc.Visible = orbitIntensity > 0.01f;
                st.FrontOrbitalArc.Position = new Vector2(0f, 7f + orbitBobY);
                st.FrontOrbitalArc.Rotation = orbitTilt;
                st.FrontOrbitalMat.SetShaderParameter("intensity", orbitIntensity);
                st.FrontOrbitalMat.SetShaderParameter("spin_speed", orbitSpin);
                st.FrontOrbitalMat.SetShaderParameter("form_mix", fg);
            }
            if (st.FrontOrbitSparks != null && GodotObject.IsInstanceValid(st.FrontOrbitSparks))
            {
                st.FrontOrbitSparks.Emitting = !st.IsDead && orbitIntensity > 0.14f;
                st.FrontOrbitSparks.SpeedScale = 0.85f + tg * 0.85f + fg * 0.55f;
                st.FrontOrbitSparks.Modulate = new Color(1f, 1f, 1f, Mathf.Clamp(orbitIntensity * 0.92f, 0f, 0.95f));
            }

            // Kitbashed Clockwork Form (天工形态) Back Wings & Celestial Core (unfurls behind shoulders!)
            if (st.ClockworkWingsBack != null && GodotObject.IsInstanceValid(st.ClockworkWingsBack))
            {
                bool showWings = !st.IsDead && fg > 0.01f;
                st.ClockworkWingsBack.Visible = showWings;
                if (showWings)
                {
                    float flap = Mathf.Sin(t * 2.15f);
                    float spread = 0.72f + 0.28f * fg;
                    st.ClockworkWingsBack.Scale = new Vector2(spread, spread * (0.98f + 0.04f * flap));
                    st.ClockworkWingsBack.Position = new Vector2(0f, -14f - 5f * flap);

                    if (st.WingGearL != null && GodotObject.IsInstanceValid(st.WingGearL))
                    {
                        st.WingGearL.Rotation += dt * 1.15f;
                        st.WingGearL.Modulate = new Color(1.0f, 0.84f, 0.48f, fg * 0.76f);
                    }
                    if (st.WingGearR != null && GodotObject.IsInstanceValid(st.WingGearR))
                    {
                        st.WingGearR.Rotation -= dt * 1.15f;
                        st.WingGearR.Modulate = new Color(1.0f, 0.84f, 0.48f, fg * 0.76f);
                    }
                    if (st.WingPinionL != null && GodotObject.IsInstanceValid(st.WingPinionL))
                    {
                        st.WingPinionL.Rotation -= dt * 2.05f;
                        st.WingPinionL.Position = new Vector2(-114f - 8f * flap, -56f - 6f * flap);
                        st.WingPinionL.Modulate = new Color(1.0f, 0.92f, 0.64f, fg * 0.82f);
                    }
                    if (st.WingPinionR != null && GodotObject.IsInstanceValid(st.WingPinionR))
                    {
                        st.WingPinionR.Rotation += dt * 2.05f;
                        st.WingPinionR.Position = new Vector2(114f + 8f * flap, -56f - 6f * flap);
                        st.WingPinionR.Modulate = new Color(1.0f, 0.92f, 0.64f, fg * 0.82f);
                    }
                    if (st.FormStarCore != null && GodotObject.IsInstanceValid(st.FormStarCore))
                    {
                        float pulse = 0.88f + 0.14f * Mathf.Sin(t * 3.6f);
                        st.FormStarCore.Scale = new Vector2(0.95f * pulse, 0.95f * pulse);
                        st.FormStarCore.Rotation = Mathf.Sin(t * 0.9f) * 0.22f;
                        st.FormStarCore.Modulate = new Color(1.0f, 0.88f, 0.56f, fg * 0.46f);
                    }
                }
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

    public static void SetFormVisual(NCreatureVisuals? visuals, bool hasClockworkForm)
    {
        if (visuals == null || !GodotObject.IsInstanceValid(visuals)) return;
        Node2D? rigRoot = visuals.GetNodeOrNull<Node2D>("%Visuals");
        if (rigRoot != null && RigStates.TryGetValue(rigRoot.GetInstanceId(), out var st))
        {
            st.TargetFormGlow = hasClockworkForm ? 1.0f : 0.0f;
        }
    }

    public static void SetFacingFlipped(Node2D rigRoot, bool flipped)
    {
        var st = EnsureState(rigRoot, isCombat: false, isRestSite: true);
        if (st == null) return;
        float desired = flipped ? -1f : 1f;
        if (Mathf.Sign(st.FacingSign) != Mathf.Sign(desired))
        {
            ToggleFacingFlipped(rigRoot);
        }
    }

    public static void ToggleFacingFlipped(Node2D rigRoot)
    {
        var st = EnsureState(rigRoot, isCombat: false, isRestSite: true);
        if (st == null) return;
        st.FacingSign = -st.FacingSign;
        st.BasePos = new Vector2(-st.BasePos.X, st.BasePos.Y);
        if (st.VfxRoot != null && st.VfxRoot != st.RigRoot && GodotObject.IsInstanceValid(st.VfxRoot))
        {
            st.VfxRoot.Position = new Vector2(-st.VfxRoot.Position.X, st.VfxRoot.Position.Y);
        }
    }

    public static void SetCampfireFlame(Node2D rigRoot, bool lit)
    {
        var st = EnsureState(rigRoot, isCombat: false, isRestSite: true);
        if (st != null) st.TargetCampfireGlow = lit ? 0.88f : 0f;
    }

    public static void SetRestSiteHover(Node2D rigRoot, string? optionId)
    {
        var st = EnsureState(rigRoot, isCombat: false, isRestSite: true);
        if (st == null || st.IsDead) return;
        // Dedicated donut-curled sleep pose stays peacefully asleep beside the fire without hover interruptions.
        if (st.RestSleepPose != null) return;
        if (st.IsRestSleeping) return;
        if (string.IsNullOrEmpty(optionId)) { st.RestHover = RestHoverMode.None; return; }
        string id = optionId.ToUpperInvariant();
        if (id == "HEAL") st.RestHover = RestHoverMode.Heal;
        else if (id == "SMITH") st.RestHover = RestHoverMode.Smith;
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
            if (st.IsRestSleeping) return;
            st.IsRestSleeping = true;
            st.ActiveAction = ActionKind.None;
            st.SleepZzzTimer = 0.25f;
            TriggerFlash(st, new Color(1.0f, 0.84f, 0.68f, 1f), 0.45f);
            SpawnStarBurst(st.VfxRoot, new Vector2(0f, -20f), 16, 120f, new Color(1.0f, 0.86f, 0.62f, 1f));
            SpawnFloatingZzz(st);
        }
    }

    public static void PlayRestSiteReaction(Node2D rigRoot) => PlayRestSiteOption(rigRoot, null);

    public static void PlayRestSitePoke(Node2D rigRoot)
    {
        // Campfire sleep-only mode: clicking the sleeping catgirl intentionally does not wake or poke-react.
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
                SetForcedExpr(st, ExprKind.Focus, 0.46f);
                TriggerFlash(st, new Color(1.0f, 0.88f, 0.58f, 1f), 0.22f);
                StartAction(st, ActionKind.Attack, 0.56f);
                break;

            case "Cast":
                if (st.IsDead) return;
                st.IsRelaxed = false;
                TriggerFlash(st, new Color(0.98f, 0.72f, 1.0f, 1f), 0.28f);
                SpawnCastVfx(st.VfxRoot, isPowerUp: false);
                StartAction(st, ActionKind.Cast, 0.50f);
                break;

            case "PowerUp":
                if (st.IsDead) return;
                st.IsRelaxed = false;
                SetForcedExpr(st, ExprKind.Happy, 0.54f);
                TriggerFlash(st, new Color(1.0f, 0.88f, 0.56f, 1f), 0.42f);
                SpawnCastVfx(st.VfxRoot, isPowerUp: true);
                StartAction(st, ActionKind.PowerUp, 0.62f);
                break;

            case "Hit":
                if (st.IsDead) return;
                SetForcedExpr(st, ExprKind.Wince, 0.38f);
                TriggerFlash(st, new Color(1.0f, 0.48f, 0.62f, 1f), 0.22f);
                SpawnHitSparks(st.VfxRoot);
                StartAction(st, ActionKind.Hit, 0.44f);
                break;

            case "Block":
                if (st.IsDead) return;
                if (st.Elapsed - st.LastBlockVfxTime < 0.26f) return;
                st.LastBlockVfxTime = st.Elapsed;
                SetForcedExpr(st, ExprKind.Focus, 0.36f);
                TriggerFlash(st, new Color(0.92f, 0.68f, 1.0f, 1f), 0.18f);
                if (st.ActiveAction == ActionKind.None) StartAction(st, ActionKind.Block, 0.38f);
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
                SetForcedExpr(st, ExprKind.Happy, 1.45f);
                TriggerFlash(st, new Color(1.0f, 0.90f, 0.62f, 1f), 0.45f);
                SpawnStarBurst(st.VfxRoot, new Vector2(0f, -24f), 26, 210f, new Color(1.0f, 0.86f, 0.56f, 1f));
                StartAction(st, ActionKind.Victory, 0.88f);
                break;

            case "Relaxed":
            case "relaxed_loop":
                if (st.IsDead) return;
                st.IsRelaxed = true;
                break;

            case "Idle":
                // CreatureCmd.Heal triggers "Idle" mid-action or right after Victory — never cancel active combat/victory animations!
                if (st.IsDead)
                {
                    st.IsDead = false;
                    st.TargetDesaturate = 0f;
                    st.ActiveAction = ActionKind.None;
                    st.ForcedExpr = ExprKind.None;
                    st.ForcedExprTimer = 0f;
                }
                break;

            case "ForceIdle":
            case "Revive":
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
    // VFX SPAWNERS (strict IsInsideTree() guard prevents CreateTween leaks!)
    // ============================================================

    private static Tween? AttachAndCreateTween(Node2D? parent, Node child)
    {
        if (parent == null || !GodotObject.IsInstanceValid(parent) || !parent.IsInsideTree())
        {
            child.QueueFree();
            return null;
        }
        parent.AddChild(child);
        if (!child.IsInsideTree())
        {
            child.QueueFree();
            return null;
        }
        return child.CreateTween();
    }

    private static void SpawnFloatingZzz(ArticulatedRigState st)
    {
        if (st.VfxRoot == null || !GodotObject.IsInstanceValid(st.VfxRoot) || !st.VfxRoot.IsInsideTree()) return;
        Texture2D? tex = EngineerTextureCache.Load("res://images/vfx/engineer/eng_vfx_zzz.png");
        if (tex == null) return;
        bool donutSleepActive = st.Context == RigContext.RestSite && st.RestSleepPose != null;
        bool curledPoseActive = st.Context == RigContext.RestSite && st.RestSeatedPose != null;
        float startY = donutSleepActive ? -78f : (curledPoseActive ? -112f : -165f);
        float endY = donutSleepActive ? -168f : (curledPoseActive ? -202f : -260f);
        var z = new Sprite2D
        {
            Texture = tex,
            Position = new Vector2(28f * st.FacingSign, startY),
            Scale = new Vector2(0.14f, 0.14f),
            Modulate = new Color(1.0f, 0.94f, 0.80f, 0f)
        };
        Tween? tw = AttachAndCreateTween(st.VfxRoot, z);
        if (tw == null) return;
        tw.TweenProperty(z, "modulate:a", 0.92f, 0.25);
        tw.Parallel().TweenProperty(z, "scale", new Vector2(0.36f, 0.36f), 1.45).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tw.Parallel().TweenProperty(z, "position", new Vector2(72f * st.FacingSign, endY), 1.45).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        tw.Parallel().TweenProperty(z, "rotation_degrees", 14f * st.FacingSign, 1.45);
        tw.TweenProperty(z, "modulate:a", 0f, 0.35);
        tw.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(z)) z.QueueFree(); }));
    }

    private static void SpawnSmithAnvilHitVfx(Node2D? root, bool isFinalHit)
    {
        if (root == null || !GodotObject.IsInstanceValid(root) || !root.IsInsideTree()) return;
        Texture2D? burstTex = EngineerTextureCache.Load("res://images/vfx/engineer/eng_vfx_smith_burst.png");
        if (burstTex != null)
        {
            var burst = new Sprite2D
            {
                Texture = burstTex, Material = AdditiveMaterial,
                Position = new Vector2(95f, -35f), Scale = new Vector2(0.20f, 0.20f),
                Modulate = new Color(1.0f, 0.90f, 0.62f, 1f)
            };
            Tween? bt = AttachAndCreateTween(root, burst);
            if (bt != null)
            {
                float endS = isFinalHit ? 1.35f : 0.92f;
                bt.TweenProperty(burst, "scale", new Vector2(endS, endS), 0.16).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                bt.Parallel().TweenProperty(burst, "rotation_degrees", 35f, 0.26);
                bt.Parallel().TweenProperty(burst, "modulate:a", 0f, 0.26).SetDelay(0.06);
                bt.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(burst)) burst.QueueFree(); }));
            }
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
            Tween? rt = AttachAndCreateTween(root, ring);
            if (rt != null)
            {
                rt.TweenProperty(ring, "scale", new Vector2(isFinalHit ? 1.25f : 0.88f, isFinalHit ? 1.25f : 0.88f), 0.28).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                rt.Parallel().TweenProperty(ring, "modulate:a", 0f, 0.28);
                rt.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(ring)) ring.QueueFree(); }));
            }
        }
        SpawnDirectionalSparks(root, new Vector2(95f, -35f), new Vector2(0.55f, -0.85f), isFinalHit ? 18 : 11, isFinalHit ? 310f : 230f,
            new Color(1.0f, 0.90f, 0.54f, 1f), new Color(1.0f, 0.58f, 0.88f, 0f));
        SpawnCogBurst(root, new Vector2(95f, -35f), isFinalHit ? 5 : 2, 220f);
    }

    private static void SpawnDeathCogScatter(Node2D? root)
    {
        if (root == null || !GodotObject.IsInstanceValid(root) || !root.IsInsideTree()) return;
        SpawnCogBurst(root, new Vector2(0f, -45f), 8, 250f);
        SpawnDirectionalSparks(root, new Vector2(0f, -35f), new Vector2(-0.4f, -0.9f), 16, 240f,
            new Color(1.0f, 0.68f, 0.86f, 1f), new Color(0.84f, 0.52f, 0.98f, 0f));
    }

    private static void SpawnDeathWisps(Node2D? root)
    {
        if (root == null || !GodotObject.IsInstanceValid(root) || !root.IsInsideTree()) return;
        SpawnStarBurst(root, new Vector2(0f, 45f), 16, 95f, new Color(0.88f, 0.66f, 1.0f, 0.80f));
    }

    private static void SpawnCogBurst(Node2D? root, Vector2 pos, int amount, float velocity)
    {
        if (root == null || !GodotObject.IsInstanceValid(root) || !root.IsInsideTree()) return;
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
        Tween? cleanup = AttachAndCreateTween(root, p);
        if (cleanup != null)
        {
            cleanup.TweenInterval(1.25);
            cleanup.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(p)) p.QueueFree(); }));
        }
    }

    private static void PlayWrenchSlashSweep(ArticulatedRigState st)
    {
        if (st.WrenchSlash == null || !GodotObject.IsInstanceValid(st.WrenchSlash) || !st.WrenchSlash.IsInsideTree() || st.WrenchSlashMat == null)
        {
            return;
        }
        if (st.SlashTween != null && GodotObject.IsInstanceValid(st.SlashTween))
        {
            st.SlashTween.Kill();
        }
        st.WrenchSlash.Visible = true;
        st.WrenchSlash.Scale = new Vector2(0.78f * st.FacingSign, 0.78f);
        st.WrenchSlash.Position = new Vector2(176f * st.FacingSign, 10f);
        st.WrenchSlashMat.SetShaderParameter("progress", 0.0f);

        Tween tw = st.WrenchSlash.CreateTween();
        st.SlashTween = tw;
        tw.TweenMethod(
            Callable.From<float>(v =>
            {
                if (st.WrenchSlashMat != null && GodotObject.IsInstanceValid(st.WrenchSlashMat))
                {
                    st.WrenchSlashMat.SetShaderParameter("progress", v);
                }
            }),
            0.0f, 1.0f, 0.24)
            .SetTrans(Tween.TransitionType.Quad)
            .SetEase(Tween.EaseType.Out);
        tw.TweenCallback(Callable.From(() =>
        {
            if (st.WrenchSlash != null && GodotObject.IsInstanceValid(st.WrenchSlash))
            {
                st.WrenchSlash.Visible = false;
            }
        }));
    }

    private static void SpawnBootDust(Node2D? root, Vector2 pos, Vector2 dir, int amount)
    {
        if (root == null || !GodotObject.IsInstanceValid(root) || !root.IsInsideTree()) return;
        Texture2D? tex = EngineerTextureCache.LoadMipmapped("res://images/characters/engineer/rig/eng_ground_shadow.png");
        if (tex == null) return;
        var grad = new Gradient
        {
            Offsets = new[] { 0f, 0.35f, 1f },
            Colors = new[]
            {
                new Color(0.92f, 0.84f, 0.90f, 0.0f),
                new Color(0.88f, 0.78f, 0.86f, 0.52f),
                new Color(0.78f, 0.68f, 0.78f, 0.0f)
            }
        };
        var p = new CpuParticles2D
        {
            Position = pos, Texture = tex, Amount = amount, OneShot = true, Explosiveness = 0.88f, Lifetime = 0.42,
            Direction = dir.Normalized(), Spread = 52f, Gravity = new Vector2(0f, -35f),
            InitialVelocityMin = 45f, InitialVelocityMax = 115f,
            DampingMin = 120f, DampingMax = 180f,
            ScaleAmountMin = 0.06f, ScaleAmountMax = 0.14f, ColorRamp = grad, Emitting = true
        };
        Tween? cleanup = AttachAndCreateTween(root, p);
        if (cleanup != null)
        {
            cleanup.TweenInterval(0.65);
            cleanup.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(p)) p.QueueFree(); }));
        }
    }

    private static void SpawnAttackVfx(Node2D? root)
    {
        if (root == null || !GodotObject.IsInstanceValid(root) || !root.IsInsideTree()) return;
        Texture2D? flareTex = EngineerTextureCache.Load("res://images/vfx/engineer/engineer_star_flare.png");
        if (flareTex != null)
        {
            var flare = new Sprite2D
            {
                Texture = flareTex, Material = AdditiveMaterial,
                Position = new Vector2(132f, -48f), Scale = new Vector2(0.25f, 0.25f),
                Modulate = new Color(1.0f, 0.92f, 0.70f, 1f)
            };
            Tween? ft = AttachAndCreateTween(root, flare);
            if (ft != null)
            {
                ft.TweenProperty(flare, "scale", new Vector2(0.95f, 0.95f), 0.09).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                ft.Parallel().TweenProperty(flare, "rotation_degrees", 45f, 0.22);
                ft.TweenProperty(flare, "scale", new Vector2(0.15f, 0.15f), 0.15);
                ft.Parallel().TweenProperty(flare, "modulate:a", 0f, 0.15);
                ft.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(flare)) flare.QueueFree(); }));
            }
        }
        SpawnDirectionalSparks(root, new Vector2(115f, -20f), new Vector2(1f, -0.35f), 14, 290f,
            new Color(1.0f, 0.88f, 0.56f, 1f), new Color(0.98f, 0.60f, 0.96f, 0f));
        SpawnCogBurst(root, new Vector2(120f, -25f), 3, 210f);
    }

    private static void SpawnCastVfx(Node2D? root, bool isPowerUp)
    {
        if (root == null || !GodotObject.IsInstanceValid(root) || !root.IsInsideTree()) return;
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
            Tween? rt = AttachAndCreateTween(root, ring);
            if (rt != null)
            {
                float endScale = isPowerUp ? 1.15f : 1.05f, dur = isPowerUp ? 0.55f : 0.38f;
                rt.TweenProperty(ring, "scale", new Vector2(endScale, endScale), dur).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                rt.Parallel().TweenProperty(ring, "rotation_degrees", isPowerUp ? 110f : 70f, dur);
                rt.Parallel().TweenProperty(ring, "modulate:a", 0f, dur).SetDelay(dur * 0.25f);
                rt.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(ring)) ring.QueueFree(); }));
            }
        }
        if (isPowerUp)
        {
            Texture2D? smallGear = EngineerTextureCache.Load("res://images/vfx/engineer/engineer_holo_gear_small.png");
            if (smallGear != null)
            {
                var inner = new Sprite2D { Texture = smallGear, Material = AdditiveMaterial, Position = Vector2.Zero, Scale = new Vector2(0.30f, 0.30f), Modulate = new Color(1.0f, 0.66f, 0.94f, 0.92f) };
                Tween? it = AttachAndCreateTween(root, inner);
                if (it != null)
                {
                    it.TweenProperty(inner, "scale", new Vector2(1.45f, 1.45f), 0.52).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                    it.Parallel().TweenProperty(inner, "rotation_degrees", -135f, 0.52);
                    it.Parallel().TweenProperty(inner, "modulate:a", 0f, 0.42).SetDelay(0.10f);
                    it.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(inner)) inner.QueueFree(); }));
                }
            }
            Texture2D? beamTex = EngineerTextureCache.Load("res://images/vfx/vfx_power_up/beam.png");
            if (beamTex != null)
            {
                var beam = new Sprite2D { Texture = beamTex, Material = AdditiveMaterial, Position = new Vector2(0f, -45f), Scale = new Vector2(0.35f, 1.15f), Modulate = new Color(0.96f, 0.68f, 1.0f, 0.78f) };
                Tween? bt = AttachAndCreateTween(root, beam);
                if (bt != null)
                {
                    bt.TweenProperty(beam, "scale", new Vector2(1.05f, 1.30f), 0.22).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                    bt.TweenProperty(beam, "scale:x", 0.10f, 0.30);
                    bt.Parallel().TweenProperty(beam, "modulate:a", 0f, 0.30);
                    bt.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(beam)) beam.QueueFree(); }));
                }
            }
        }
        SpawnStarBurst(root, new Vector2(0f, -10f), isPowerUp ? 22 : 12, isPowerUp ? 210f : 145f,
            isPowerUp ? new Color(1.0f, 0.88f, 0.56f, 1f) : new Color(0.96f, 0.68f, 1.0f, 1f));
    }

    private static void SpawnHitSparks(Node2D? root)
    {
        if (root == null || !GodotObject.IsInstanceValid(root) || !root.IsInsideTree()) return;
        SpawnDirectionalSparks(root, new Vector2(12f, -15f), new Vector2(-1f, -0.55f), 12, 260f,
            new Color(1.0f, 0.78f, 0.52f, 1f), new Color(1.0f, 0.45f, 0.75f, 0f));
    }

    private static void SpawnBlockAegisVfx(Node2D? root)
    {
        if (root == null || !GodotObject.IsInstanceValid(root) || !root.IsInsideTree()) return;
        Texture2D? ringTex = EngineerTextureCache.Load("res://images/vfx/vfx_smith/impact_circle_smith.png")
                          ?? EngineerTextureCache.Load("res://images/vfx/engineer/engineer_holo_gear_ring.png");
        if (ringTex == null) return;
        var shield = new Sprite2D { Texture = ringTex, Material = AdditiveMaterial, Position = new Vector2(28f, -10f), Scale = new Vector2(0.45f, 0.45f), Modulate = new Color(0.92f, 0.64f, 1.0f, 0.82f) };
        Tween? t = AttachAndCreateTween(root, shield);
        if (t == null) return;
        t.TweenProperty(shield, "scale", new Vector2(0.95f, 0.95f), 0.28).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        t.Parallel().TweenProperty(shield, "rotation_degrees", 35f, 0.28);
        t.Parallel().TweenProperty(shield, "modulate:a", 0f, 0.28);
        t.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(shield)) shield.QueueFree(); }));
    }

    private static void SpawnStarBurst(Node2D? root, Vector2 pos, int amount, float velocity, Color startColor)
    {
        if (root == null || !GodotObject.IsInstanceValid(root) || !root.IsInsideTree()) return;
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
        Tween? cleanup = AttachAndCreateTween(root, p);
        if (cleanup != null)
        {
            cleanup.TweenInterval(0.9);
            cleanup.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(p)) p.QueueFree(); }));
        }
    }

    private static void SpawnDirectionalSparks(Node2D? root, Vector2 pos, Vector2 dir, int amount, float velocity, Color c0, Color c1)
    {
        if (root == null || !GodotObject.IsInstanceValid(root) || !root.IsInsideTree()) return;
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
        Tween? cleanup = AttachAndCreateTween(root, p);
        if (cleanup != null)
        {
            cleanup.TweenInterval(0.75);
            cleanup.TweenCallback(Callable.From(() => { if (GodotObject.IsInstanceValid(p)) p.QueueFree(); }));
        }
    }
}
