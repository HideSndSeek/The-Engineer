using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.TestSupport;

namespace TheEngineer.Core;

/// <summary>
/// Dedicated anime clockwork card VFX system for The Engineer (strict zero-blue amethyst-plum /
/// sakura-pink / champagne-gold palette, modeled on vanilla StS2 Regent / Defect / Ironclad signature VFX).
/// All VFX nodes spawn strictly at z_index = 0 inside NCombatRoom.CombatVfxContainer and auto-free.
/// Every public entrypoint is wrapped in SafePlay + NoInlining isolation so a VFX or cross-version
/// runtime issue can NEVER throw out of CardModel.OnPlay or softlock combat!
/// </summary>
public static class EngineerCardVfx
{
    private static CanvasItemMaterial? _addMat;

    private static CanvasItemMaterial Additive
    {
        get
        {
            if (_addMat == null || !GodotObject.IsInstanceValid(_addMat))
            {
                _addMat = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
            }
            return _addMat;
        }
    }

    private static void SafePlay(string name, Action impl)
    {
        try
        {
            SafePlayInner(name, impl);
        }
        catch (Exception ex)
        {
            Log.Warn($"[TheEngineer] Card VFX '{name}' safely skipped: {ex.GetType().Name}: {ex.Message}");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void SafePlayInner(string name, Action impl)
    {
        if (TestMode.IsOn) return;
        if (!NGame.IsMainThread())
        {
            Callable.From(() => SafePlay(name, impl)).CallDeferred();
            return;
        }
        impl();
    }

    private static Control? GetVfxContainer()
    {
        NCombatRoom? room = NCombatRoom.Instance;
        if (room == null || !GodotObject.IsInstanceValid(room)) return null;
        Control? container = room.CombatVfxContainer;
        return container != null && GodotObject.IsInstanceValid(container) && container.IsInsideTree() ? container : null;
    }

    private static Vector2? GetCreatureCenter(Creature? creature, Control container)
    {
        if (creature == null) return null;
        NCreature? node = NCombatRoom.Instance?.GetCreatureNode(creature);
        if (node == null || !GodotObject.IsInstanceValid(node)) return null;
        Vector2 globalPos;
        if (node.Visuals != null
            && GodotObject.IsInstanceValid(node.Visuals)
            && node.Visuals.VfxSpawnPosition != null
            && GodotObject.IsInstanceValid(node.Visuals.VfxSpawnPosition))
        {
            globalPos = node.VfxSpawnPosition;
        }
        else
        {
            globalPos = node.GlobalPosition + new Vector2(0f, -80f);
        }
        return container.GetGlobalTransformWithCanvas().AffineInverse() * globalPos;
    }

    private static void TryPlaySfx(string eventPath)
    {
        if (string.IsNullOrEmpty(eventPath)) return;
        try { SfxCmd.Play(eventPath); } catch { }
    }

    private static Tween? AttachAndCreateTween(Node parent, Node child)
    {
        if (!GodotObject.IsInstanceValid(parent) || !parent.IsInsideTree())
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

    private static Callable SafeCallback(Action body) =>
        Callable.From(() =>
        {
            try { body(); }
            catch (Exception ex) { Log.Warn($"[TheEngineer] VFX callback skipped: {ex.Message}"); }
        });

    private static void SpawnCogSparks(Node parent, Vector2 pos, int cogCount, int sparkCount, float vel = 290f)
    {
        if (!GodotObject.IsInstanceValid(parent) || !parent.IsInsideTree()) return;

        Texture2D? cogTex = EngineerTextureCache.Load("res://images/vfx/engineer/eng_vfx_cog_particle.png");
        if (cogTex != null && cogCount > 0)
        {
            var grad = new Gradient
            {
                Offsets = new[] { 0f, 0.7f, 1f },
                Colors = new[] { new Color(1f, 0.94f, 0.78f, 1f), new Color(1f, 0.84f, 0.66f, 0.9f), new Color(0.92f, 0.62f, 0.96f, 0f) }
            };
            var p = new CpuParticles2D
            {
                Position = pos, Texture = cogTex, Amount = cogCount, OneShot = true, Explosiveness = 0.94f,
                Lifetime = 0.78, Direction = new Vector2(0f, -1f), Spread = 105f, Gravity = new Vector2(0f, 560f),
                InitialVelocityMin = vel * 0.45f, InitialVelocityMax = vel,
                AngularVelocityMin = -420f, AngularVelocityMax = 420f,
                ScaleAmountMin = 0.14f, ScaleAmountMax = 0.28f, ColorRamp = grad
            };
            Tween? t = AttachAndCreateTween(parent, p);
            if (t != null)
            {
                p.Emitting = true;
                t.TweenInterval(1.0);
                t.TweenCallback(SafeCallback(() => { if (GodotObject.IsInstanceValid(p)) p.QueueFree(); }));
            }
        }

        Texture2D? sparkTex = EngineerTextureCache.Load("res://images/vfx/characters/regent_sparkle.png");
        if (sparkTex != null && sparkCount > 0)
        {
            var grad = new Gradient
            {
                Offsets = new[] { 0f, 0.55f, 1f },
                Colors = new[] { new Color(1f, 0.94f, 0.72f, 1f), new Color(1f, 0.64f, 0.92f, 0.9f), new Color(0.82f, 0.42f, 0.98f, 0f) }
            };
            var p = new CpuParticles2D
            {
                Position = pos, Texture = sparkTex, Material = Additive, Amount = sparkCount,
                OneShot = true, Explosiveness = 0.96f, Lifetime = 0.52,
                Direction = new Vector2(0f, -0.5f), Spread = 180f, Gravity = new Vector2(0f, 220f),
                InitialVelocityMin = vel * 0.4f, InitialVelocityMax = vel * 1.25f,
                AngularVelocityMin = -240f, AngularVelocityMax = 240f,
                ScaleAmountMin = 0.06f, ScaleAmountMax = 0.18f, ColorRamp = grad
            };
            Tween? t = AttachAndCreateTween(parent, p);
            if (t != null)
            {
                p.Emitting = true;
                t.TweenInterval(0.75);
                t.TweenCallback(SafeCallback(() => { if (GodotObject.IsInstanceValid(p)) p.QueueFree(); }));
            }
        }
    }

    private static void SpawnShockRing(Node parent, Vector2 pos, float startScale, float endScale, float dur, Color col)
    {
        if (!GodotObject.IsInstanceValid(parent) || !parent.IsInsideTree()) return;
        Texture2D? tex = EngineerTextureCache.Load("res://images/vfx/engineer/engineer_holo_gear_small.png");
        if (tex == null) return;
        var sp = new Sprite2D
        {
            Texture = tex, Material = Additive, Position = pos,
            Scale = new Vector2(startScale, startScale), Modulate = col
        };
        Tween? tw = AttachAndCreateTween(parent, sp);
        if (tw == null) return;
        tw.TweenProperty(sp, "scale", new Vector2(endScale, endScale), dur).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        tw.Parallel().TweenProperty(sp, "rotation_degrees", 85f, dur);
        tw.Parallel().TweenProperty(sp, "modulate:a", 0f, dur);
        tw.TweenCallback(SafeCallback(() => { if (GodotObject.IsInstanceValid(sp)) sp.QueueFree(); }));
    }

    /// <summary>1. Titan Rivet / Rivet: Colossal gilded starlight rivet plunges from above into target!</summary>
    public static void PlayTitanRivetSlam(Creature? target, bool mega = true) =>
        SafePlay(nameof(PlayTitanRivetSlam), () => PlayTitanRivetSlamImpl(target, mega));

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void PlayTitanRivetSlamImpl(Creature? target, bool mega)
    {
        Control? c = GetVfxContainer();
        if (c == null) return;
        Vector2? posOpt = GetCreatureCenter(target, c);
        if (posOpt == null) return;
        Vector2 pos = posOpt.Value;

        TryPlaySfx("event:/sfx/characters/regent/regent_forge");

        Texture2D? rivetTex = EngineerTextureCache.Load("res://images/vfx/engineer/eng_vfx_rivet_mega.png");
        if (rivetTex != null)
        {
            float sc = mega ? 0.92f : 0.56f;
            var rivet = new Sprite2D
            {
                Texture = rivetTex,
                Position = pos + new Vector2(0f, mega ? -340f : -220f),
                Scale = new Vector2(sc * 0.85f, sc * 1.15f),
                Modulate = new Color(1f, 0.96f, 0.90f, 0f)
            };
            Tween? tw = AttachAndCreateTween(c, rivet);
            if (tw == null) return;
            tw.TweenProperty(rivet, "modulate:a", 1f, 0.05);
            tw.Parallel().TweenProperty(rivet, "position", pos + new Vector2(0f, -18f), 0.14).SetTrans(Tween.TransitionType.Quart).SetEase(Tween.EaseType.In);
            tw.Parallel().TweenProperty(rivet, "scale", new Vector2(sc * 1.12f, sc * 0.86f), 0.14);
            tw.TweenCallback(SafeCallback(() =>
            {
                if (!GodotObject.IsInstanceValid(c) || !c.IsInsideTree()) return;
                SpawnShockRing(c, pos, 0.25f, mega ? 1.55f : 0.95f, 0.36f, new Color(1f, 0.86f, 0.54f, 0.95f));
                SpawnShockRing(c, pos, 0.18f, mega ? 1.25f : 0.75f, 0.32f, new Color(1f, 0.62f, 0.92f, 0.90f));
                SpawnCogSparks(c, pos, mega ? 10 : 5, mega ? 24 : 12, mega ? 380f : 260f);
                Texture2D? burstTex = EngineerTextureCache.Load("res://images/vfx/engineer/eng_vfx_smith_burst.png");
                if (burstTex != null)
                {
                    var b = new Sprite2D { Texture = burstTex, Material = Additive, Position = pos, Scale = new Vector2(0.25f, 0.25f), Modulate = new Color(1f, 0.90f, 0.62f, 1f) };
                    Tween? bt = AttachAndCreateTween(c, b);
                    if (bt != null)
                    {
                        bt.TweenProperty(b, "scale", new Vector2(mega ? 1.75f : 1.05f, mega ? 1.75f : 1.05f), 0.22).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                        bt.Parallel().TweenProperty(b, "modulate:a", 0f, 0.28).SetDelay(0.05);
                        bt.TweenCallback(SafeCallback(() => { if (GodotObject.IsInstanceValid(b)) b.QueueFree(); }));
                    }
                }
            }));
            tw.TweenProperty(rivet, "scale", new Vector2(sc, sc), 0.10);
            tw.TweenProperty(rivet, "modulate:a", 0f, 0.24).SetDelay(0.14);
            tw.TweenCallback(SafeCallback(() => { if (GodotObject.IsInstanceValid(rivet)) rivet.QueueFree(); }));
        }
    }

    /// <summary>2. Perpetual Engine / Celestial Craft Form: Grand double counter-rotating celestial gear mandala!</summary>
    public static void PlayCelestialMandala(Creature? owner, bool grand = true) =>
        SafePlay(nameof(PlayCelestialMandala), () => PlayCelestialMandalaImpl(owner, grand));

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void PlayCelestialMandalaImpl(Creature? owner, bool grand)
    {
        Control? c = GetVfxContainer();
        if (c == null) return;
        Vector2? posOpt = GetCreatureCenter(owner, c);
        if (posOpt == null) return;
        Vector2 pos = posOpt.Value;

        TryPlaySfx("event:/sfx/characters/regent/regent_guiding_star");

        Texture2D? bigGear = EngineerTextureCache.Load("res://images/vfx/engineer/engineer_holo_gear_ring.png");
        Texture2D? smGear = EngineerTextureCache.Load("res://images/vfx/engineer/engineer_holo_gear_small.png");
        Texture2D? flareTex = EngineerTextureCache.Load("res://images/vfx/engineer/engineer_star_flare.png");

        if (bigGear != null)
        {
            var g1 = new Sprite2D { Texture = bigGear, Material = Additive, Position = pos, Scale = new Vector2(0.2f, 0.2f), Modulate = new Color(0.95f, 0.62f, 1.0f, 0.92f) };
            Tween? t1 = AttachAndCreateTween(c, g1);
            if (t1 != null)
            {
                float sEnd = grand ? 1.65f : 1.15f;
                t1.TweenProperty(g1, "scale", new Vector2(sEnd, sEnd), 0.58).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                t1.Parallel().TweenProperty(g1, "rotation_degrees", 160f, 0.72);
                t1.Parallel().TweenProperty(g1, "modulate:a", 0f, 0.42).SetDelay(0.30);
                t1.TweenCallback(SafeCallback(() => { if (GodotObject.IsInstanceValid(g1)) g1.QueueFree(); }));
            }
        }
        if (smGear != null)
        {
            var g2 = new Sprite2D { Texture = smGear, Material = Additive, Position = pos, Scale = new Vector2(0.25f, 0.25f), Modulate = new Color(1.0f, 0.88f, 0.56f, 0.95f) };
            Tween? t2 = AttachAndCreateTween(c, g2);
            if (t2 != null)
            {
                float sEnd = grand ? 1.35f : 0.95f;
                t2.TweenProperty(g2, "scale", new Vector2(sEnd, sEnd), 0.52).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                t2.Parallel().TweenProperty(g2, "rotation_degrees", -210f, 0.70);
                t2.Parallel().TweenProperty(g2, "modulate:a", 0f, 0.38).SetDelay(0.26);
                t2.TweenCallback(SafeCallback(() => { if (GodotObject.IsInstanceValid(g2)) g2.QueueFree(); }));
            }
        }
        if (flareTex != null)
        {
            var fl = new Sprite2D { Texture = flareTex, Material = Additive, Position = pos, Scale = new Vector2(0.3f, 0.3f), Modulate = new Color(1f, 0.94f, 0.82f, 1f) };
            Tween? tf = AttachAndCreateTween(c, fl);
            if (tf != null)
            {
                tf.TweenProperty(fl, "scale", new Vector2(grand ? 1.8f : 1.2f, grand ? 1.8f : 1.2f), 0.28).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                tf.Parallel().TweenProperty(fl, "modulate:a", 0f, 0.42).SetDelay(0.12);
                tf.TweenCallback(SafeCallback(() => { if (GodotObject.IsInstanceValid(fl)) fl.QueueFree(); }));
            }
        }
        SpawnCogSparks(c, pos, grand ? 8 : 4, grand ? 26 : 16, 310f);
    }

    /// <summary>3. Thermal Lance / Prototype Cannon / Siege Engine: Piercing sakura-gold starlight hyperbeam!</summary>
    public static void PlayThermalBeam(Creature? owner, IEnumerable<Creature> targets, bool wide = false)
    {
        var snapshot = targets?.Where(t => t != null && t.IsAlive).ToList() ?? new List<Creature>();
        SafePlay(nameof(PlayThermalBeam), () => PlayThermalBeamImpl(owner, snapshot, wide));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void PlayThermalBeamImpl(Creature? owner, List<Creature> tList, bool wide)
    {
        if (tList.Count == 0) return;
        Control? c = GetVfxContainer();
        if (c == null) return;
        Vector2? fromOpt = GetCreatureCenter(owner, c);
        if (fromOpt == null) return;
        Vector2 from = fromOpt.Value + new Vector2(68f, -12f);

        Vector2 farPos = from + new Vector2(960f, 0f);
        float maxDist = 0f;
        var hitPositions = new List<Vector2>();
        foreach (Creature t in tList)
        {
            Vector2? tp = GetCreatureCenter(t, c);
            if (tp != null)
            {
                hitPositions.Add(tp.Value);
                float d = from.DistanceTo(tp.Value);
                if (d > maxDist) { maxDist = d; farPos = tp.Value; }
            }
        }
        if (hitPositions.Count == 0) return;

        TryPlaySfx("event:/sfx/characters/defect/defect_hyperbeam");

        Texture2D? beamTex = EngineerTextureCache.Load("res://images/vfx/engineer/eng_vfx_beam_core.png");
        if (beamTex != null)
        {
            Vector2 dir = farPos - from;
            float len = Math.Max(320f, dir.Length() + 180f);
            float ang = dir.Angle();
            var beam = new Sprite2D
            {
                Texture = beamTex, Material = Additive, Centered = false,
                Offset = new Vector2(0f, -beamTex.GetHeight() * 0.5f),
                Position = from, Rotation = ang,
                Scale = new Vector2(len / beamTex.GetWidth(), wide ? 1.55f : 1.05f),
                Modulate = new Color(1f, 0.90f, 0.94f, 0f)
            };
            Tween? tw = AttachAndCreateTween(c, beam);
            if (tw != null)
            {
                tw.TweenProperty(beam, "modulate:a", 1f, 0.05);
                tw.Parallel().TweenProperty(beam, "scale:y", wide ? 1.95f : 1.35f, 0.14).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                tw.TweenProperty(beam, "scale:y", 0.08f, 0.24).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
                tw.Parallel().TweenProperty(beam, "modulate:a", 0f, 0.24);
                tw.TweenCallback(SafeCallback(() => { if (GodotObject.IsInstanceValid(beam)) beam.QueueFree(); }));
            }
        }

        SpawnShockRing(c, from, 0.18f, 0.85f, 0.24f, new Color(1f, 0.86f, 0.56f, 0.95f));
        foreach (Vector2 hp in hitPositions)
        {
            SpawnShockRing(c, hp, 0.20f, wide ? 1.25f : 0.92f, 0.30f, new Color(1f, 0.64f, 0.92f, 0.92f));
            SpawnCogSparks(c, hp, wide ? 5 : 3, wide ? 16 : 12, 300f);
        }
    }

    /// <summary>4. Discharge: Branching sakura-pink & white-gold Tesla lightning arcs across targets!</summary>
    public static void PlayTeslaDischarge(Creature? owner, Creature? primary, IEnumerable<Creature> others)
    {
        var snapshot = others?.Where(o => o != null && o != primary && o.IsAlive).ToList() ?? new List<Creature>();
        SafePlay(nameof(PlayTeslaDischarge), () => PlayTeslaDischargeImpl(owner, primary, snapshot));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void PlayTeslaDischargeImpl(Creature? owner, Creature? primary, List<Creature> others)
    {
        Control? c = GetVfxContainer();
        if (c == null) return;
        Vector2? fromOpt = GetCreatureCenter(owner, c);
        Vector2? priOpt = GetCreatureCenter(primary, c);
        if (fromOpt == null || priOpt == null) return;

        TryPlaySfx("event:/sfx/characters/defect/defect_cast");
        SpawnLightningSegment(c, fromOpt.Value + new Vector2(45f, -35f), priOpt.Value, 1.15f, 0f);
        SpawnShockRing(c, priOpt.Value, 0.2f, 1.15f, 0.30f, new Color(1f, 0.72f, 0.96f, 0.95f));
        SpawnCogSparks(c, priOpt.Value, 4, 18, 300f);

        float delay = 0.06f;
        foreach (Creature o in others)
        {
            Vector2? op = GetCreatureCenter(o, c);
            if (op == null) continue;
            SpawnLightningSegment(c, priOpt.Value, op.Value, 0.85f, delay);
            SpawnCogSparks(c, op.Value, 2, 10, 240f);
            delay += 0.04f;
        }
    }

    private static void SpawnLightningSegment(Control c, Vector2 a, Vector2 b, float thickScale, float delay)
    {
        Texture2D? tex = EngineerTextureCache.Load("res://images/vfx/engineer/eng_vfx_lightning_bolt.png");
        if (tex == null) return;
        Vector2 dir = b - a;
        float len = Math.Max(40f, dir.Length());
        var bolt = new Sprite2D
        {
            Texture = tex, Material = Additive, Centered = false,
            Offset = new Vector2(0f, -tex.GetHeight() * 0.5f),
            Position = a, Rotation = dir.Angle(),
            Scale = new Vector2(len / tex.GetWidth(), thickScale),
            Modulate = new Color(1f, 0.88f, 0.98f, 0f)
        };
        Tween? tw = AttachAndCreateTween(c, bolt);
        if (tw == null) return;
        if (delay > 0f) tw.TweenInterval(delay);
        tw.TweenProperty(bolt, "modulate:a", 1f, 0.03);
        tw.TweenProperty(bolt, "scale:y", thickScale * 1.35f, 0.08);
        tw.TweenProperty(bolt, "modulate:a", 0f, 0.22);
        tw.TweenCallback(SafeCallback(() => { if (GodotObject.IsInstanceValid(bolt)) bolt.QueueFree(); }));
    }

    /// <summary>5. Gyro Slash / Chain Saw: Spinning golden-sakura saw-disc sweeping across enemies!</summary>
    public static void PlayGyroSawSweep(Creature? owner, IEnumerable<Creature> targets)
    {
        var snapshot = targets?.Where(t => t != null).ToList() ?? new List<Creature>();
        SafePlay(nameof(PlayGyroSawSweep), () => PlayGyroSawSweepImpl(owner, snapshot));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void PlayGyroSawSweepImpl(Creature? owner, List<Creature> targets)
    {
        Control? c = GetVfxContainer();
        if (c == null) return;
        Vector2? fromOpt = GetCreatureCenter(owner, c);
        if (fromOpt == null) return;
        var hitPos = targets.Select(t => GetCreatureCenter(t, c)).Where(p => p != null).Select(p => p!.Value).ToList();
        if (hitPos.Count == 0) return;

        TryPlaySfx("event:/sfx/characters/ironclad/ironclad_whirlwind");

        Vector2 start = fromOpt.Value + new Vector2(55f, -20f);
        Vector2 end = new Vector2(hitPos.Max(p => p.X) + 120f, hitPos.Average(p => p.Y));

        Texture2D? discTex = EngineerTextureCache.Load("res://images/vfx/engineer/eng_vfx_saw_disc.png");
        if (discTex != null)
        {
            var disc = new Sprite2D { Texture = discTex, Position = start, Scale = new Vector2(0.75f, 0.75f), Modulate = new Color(1f, 0.95f, 0.98f, 0.98f) };
            Tween? tw = AttachAndCreateTween(c, disc);
            if (tw != null)
            {
                tw.TweenProperty(disc, "position", end, 0.34).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
                tw.Parallel().TweenProperty(disc, "rotation_degrees", 1080f, 0.42);
                tw.Parallel().TweenProperty(disc, "scale", new Vector2(1.05f, 1.05f), 0.18);
                tw.TweenProperty(disc, "modulate:a", 0f, 0.12);
                tw.TweenCallback(SafeCallback(() => { if (GodotObject.IsInstanceValid(disc)) disc.QueueFree(); }));
            }
        }

        foreach (Vector2 hp in hitPos)
        {
            PlayCrescentSlashAt(c, hp, -22f, 0.85f);
            SpawnCogSparks(c, hp, 3, 12, 260f);
        }
    }

    /// <summary>6. Precision Cut / Masterwork Strike / Heavy Wrench: Crisp anime crescent slash!</summary>
    public static void PlayCrescentSlash(Creature? target, bool surgical = false) =>
        SafePlay(nameof(PlayCrescentSlash), () => PlayCrescentSlashImpl(target, surgical));

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void PlayCrescentSlashImpl(Creature? target, bool surgical)
    {
        Control? c = GetVfxContainer();
        if (c == null) return;
        Vector2? posOpt = GetCreatureCenter(target, c);
        if (posOpt == null) return;
        if (surgical) TryPlaySfx("event:/sfx/characters/regent/regent_sovereign_blade");
        PlayCrescentSlashAt(c, posOpt.Value, surgical ? -38f : 18f, surgical ? 1.15f : 0.92f);
        SpawnCogSparks(c, posOpt.Value, surgical ? 3 : 4, surgical ? 18 : 14, 280f);
    }

    private static void PlayCrescentSlashAt(Control c, Vector2 pos, float angleDeg, float sc)
    {
        Texture2D? tex = EngineerTextureCache.Load("res://images/vfx/engineer/eng_vfx_slash_arc.png");
        if (tex == null) return;
        var arc = new Sprite2D
        {
            Texture = tex, Material = Additive, Position = pos + new Vector2(-36f, -18f),
            RotationDegrees = angleDeg - 28f, Scale = new Vector2(sc * 0.55f, sc * 0.55f),
            Modulate = new Color(1f, 0.90f, 0.96f, 0.98f)
        };
        Tween? tw = AttachAndCreateTween(c, arc);
        if (tw == null) return;
        tw.TweenProperty(arc, "position", pos + new Vector2(36f, 16f), 0.18).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        tw.Parallel().TweenProperty(arc, "rotation_degrees", angleDeg + 36f, 0.18);
        tw.Parallel().TweenProperty(arc, "scale", new Vector2(sc * 1.15f, sc * 1.15f), 0.18);
        tw.Parallel().TweenProperty(arc, "modulate:a", 0f, 0.16).SetDelay(0.08);
        tw.TweenCallback(SafeCallback(() => { if (GodotObject.IsInstanceValid(arc)) arc.QueueFree(); }));
    }

    /// <summary>7. Hydraulic Press / Hammer Down / Wrecking Ball / Demolish: Heavy crushing burst + gear shrapnel!</summary>
    public static void PlayHeavyCrusherImpact(IEnumerable<Creature> targets, bool mega = true)
    {
        var snapshot = targets?.Where(t => t != null).ToList() ?? new List<Creature>();
        SafePlay(nameof(PlayHeavyCrusherImpact), () => PlayHeavyCrusherImpactImpl(snapshot, mega));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void PlayHeavyCrusherImpactImpl(List<Creature> targets, bool mega)
    {
        Control? c = GetVfxContainer();
        if (c == null) return;
        TryPlaySfx("event:/sfx/characters/regent/regent_forge");
        Texture2D? burstTex = EngineerTextureCache.Load("res://images/vfx/engineer/eng_vfx_smith_burst.png");
        foreach (Creature t in targets)
        {
            Vector2? posOpt = GetCreatureCenter(t, c);
            if (posOpt == null) continue;
            Vector2 pos = posOpt.Value;
            SpawnShockRing(c, pos, 0.22f, mega ? 1.40f : 1.0f, 0.32f, new Color(1f, 0.84f, 0.52f, 0.95f));
            SpawnCogSparks(c, pos, mega ? 7 : 4, mega ? 20 : 12, mega ? 340f : 260f);
            if (burstTex != null)
            {
                var b = new Sprite2D { Texture = burstTex, Material = Additive, Position = pos, Scale = new Vector2(0.25f, 0.25f), Modulate = new Color(1f, 0.86f, 0.62f, 1f) };
                Tween? bt = AttachAndCreateTween(c, b);
                if (bt != null)
                {
                    bt.TweenProperty(b, "scale", new Vector2(mega ? 1.55f : 1.10f, mega ? 1.55f : 1.10f), 0.20).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                    bt.Parallel().TweenProperty(b, "rotation_degrees", 45f, 0.24);
                    bt.Parallel().TweenProperty(b, "modulate:a", 0f, 0.24).SetDelay(0.05);
                    bt.TweenCallback(SafeCallback(() => { if (GodotObject.IsInstanceValid(b)) b.QueueFree(); }));
                }
            }
        }
    }

    /// <summary>8. Scrap Cannon / Shrapnel Blast / Rivet Gun / Prototype Mortar: Flying brass cog & rivet barrage!</summary>
    public static void PlayShrapnelBarrage(Creature? owner, IEnumerable<Creature> targets)
    {
        var snapshot = targets?.Where(t => t != null).ToList() ?? new List<Creature>();
        SafePlay(nameof(PlayShrapnelBarrage), () => PlayShrapnelBarrageImpl(owner, snapshot));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void PlayShrapnelBarrageImpl(Creature? owner, List<Creature> targets)
    {
        Control? c = GetVfxContainer();
        if (c == null) return;
        Vector2? fromOpt = GetCreatureCenter(owner, c);
        if (fromOpt == null) return;
        Vector2 from = fromOpt.Value + new Vector2(58f, -15f);
        var hitPos = targets.Select(t => GetCreatureCenter(t, c)).Where(p => p != null).Select(p => p!.Value).ToList();
        if (hitPos.Count == 0) return;

        TryPlaySfx("event:/sfx/characters/silent/silent_dagger_spray");

        Texture2D? cogTex = EngineerTextureCache.Load("res://images/vfx/engineer/eng_vfx_cog_particle.png");
        if (cogTex != null)
        {
            var rng = new Random();
            for (int i = 0; i < Math.Min(9, hitPos.Count * 3 + 2); i++)
            {
                Vector2 dest = hitPos[i % hitPos.Count] + new Vector2((float)(rng.NextDouble() - 0.5) * 65f, (float)(rng.NextDouble() - 0.5) * 65f);
                float delay = i * 0.025f;
                Color baseCol = (i % 2 == 0) ? new Color(1f, 0.92f, 0.68f, 1f) : new Color(1f, 0.74f, 0.94f, 1f);
                var proj = new Sprite2D
                {
                    Texture = cogTex, Position = from,
                    Scale = new Vector2(0.32f, 0.32f),
                    Modulate = delay > 0f ? new Color(baseCol.R, baseCol.G, baseCol.B, 0f) : baseCol
                };
                Tween? tw = AttachAndCreateTween(c, proj);
                if (tw == null) continue;
                if (delay > 0f)
                {
                    tw.TweenInterval(delay);
                    tw.TweenProperty(proj, "modulate:a", 1f, 0.01);
                }
                tw.TweenProperty(proj, "position", dest, 0.20).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
                tw.Parallel().TweenProperty(proj, "rotation_degrees", 540f, 0.22);
                tw.TweenCallback(SafeCallback(() => { if (GodotObject.IsInstanceValid(c) && c.IsInsideTree()) SpawnCogSparks(c, dest, 1, 6, 220f); }));
                tw.TweenProperty(proj, "modulate:a", 0f, 0.06);
                tw.TweenCallback(SafeCallback(() => { if (GodotObject.IsInstanceValid(proj)) proj.QueueFree(); }));
            }
        }
    }

    /// <summary>9. Iron Fortress / Emergency Bulkhead / Piston Shield / Prototype Vault: Hexagonal clockwork aegis!</summary>
    public static void PlayHexAegisShield(Creature? owner, bool mega = false) =>
        SafePlay(nameof(PlayHexAegisShield), () => PlayHexAegisShieldImpl(owner, mega));

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void PlayHexAegisShieldImpl(Creature? owner, bool mega)
    {
        Control? c = GetVfxContainer();
        if (c == null) return;
        Vector2? posOpt = GetCreatureCenter(owner, c);
        if (posOpt == null) return;
        Vector2 pos = posOpt.Value;

        TryPlaySfx("event:/sfx/characters/regent/regent_refine");

        Texture2D? hexTex = EngineerTextureCache.Load("res://images/vfx/engineer/eng_vfx_shield_hex.png");
        if (hexTex != null)
        {
            var hex = new Sprite2D
            {
                Texture = hexTex, Material = Additive, Position = pos,
                Scale = new Vector2(0.35f, 0.35f),
                Modulate = new Color(1f, 0.88f, 1f, 0.95f)
            };
            Tween? tw = AttachAndCreateTween(c, hex);
            if (tw != null)
            {
                float endS = mega ? 1.55f : 1.15f;
                tw.TweenProperty(hex, "scale", new Vector2(endS, endS), 0.32).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                tw.Parallel().TweenProperty(hex, "modulate:a", 0f, 0.32).SetDelay(0.16);
                tw.TweenCallback(SafeCallback(() => { if (GodotObject.IsInstanceValid(hex)) hex.QueueFree(); }));
            }
        }
        SpawnShockRing(c, pos, 0.25f, mega ? 1.35f : 0.95f, 0.38f, new Color(1f, 0.86f, 0.56f, 0.88f));
        SpawnCogSparks(c, pos, mega ? 5 : 2, mega ? 18 : 10, 220f);
    }

    /// <summary>10. Overdrive / Overclock Engine / Master Blueprint / Overhaul: Harmonic clockwork surge!</summary>
    public static void PlayOverclockSurge(Creature? owner) =>
        SafePlay(nameof(PlayOverclockSurge), () => PlayOverclockSurgeImpl(owner));

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void PlayOverclockSurgeImpl(Creature? owner)
    {
        Control? c = GetVfxContainer();
        if (c == null) return;
        Vector2? posOpt = GetCreatureCenter(owner, c);
        if (posOpt == null) return;
        Vector2 pos = posOpt.Value;

        TryPlaySfx("event:/sfx/characters/regent/regent_refine");
        SpawnShockRing(c, pos, 0.22f, 1.35f, 0.42f, new Color(1f, 0.68f, 0.94f, 0.92f));
        SpawnShockRing(c, pos, 0.16f, 1.05f, 0.36f, new Color(1f, 0.88f, 0.56f, 0.95f));
        SpawnCogSparks(c, pos, 5, 20, 270f);
    }
}
