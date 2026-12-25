using System;
using Godot;

namespace TheEngineer.Core;

/// <summary>
/// Drives Live2D-style character select animation on char_select_bg_engineer.tscn:
/// - Smooth dramatic entrance zoom-settle + starlight shimmer on select
/// - Natural randomized eye blinking (with occasional cute double-blink)
/// - Periodic adorable cat-ear twitches
/// - UV-locked rotating holographic clockwork gears & pulsing ✦ Great-Wrench star-core
/// - Subtle 2.5D mouse parallax across backdrop, holo gears, and starlight particles
/// - Interactive hover easter egg (like vanilla Regent): hovering over her cat ears or
///   ✦ Great-Wrench core triggers a joyful ear flick, smile-blink, and starlight burst!
/// Uses SceneTree.ProcessFrame signal (no Godot source-generator dependency).
/// </summary>
public static class EngineerSelectBgAnimator
{
    private const string AttachedMeta = "eng_select_live_attached";
    private const float ArtWidth = 1920f;
    private const float ArtHeight = 1080f;

    public static void Attach(Control root)
    {
        if (!GodotObject.IsInstanceValid(root) || root.HasMeta(AttachedMeta))
        {
            return;
        }
        root.SetMeta(AttachedMeta, true);

        Control? liveStage = root.GetNodeOrNull<Control>("LiveStage");
        TextureRect? backdrop = root.GetNodeOrNull<TextureRect>("LiveStage/Backdrop");
        Node2D? holoLayer = root.GetNodeOrNull<Node2D>("LiveStage/HoloFxLayer");
        if (liveStage == null || backdrop == null)
        {
            return;
        }

        ShaderMaterial? mat = backdrop.Material as ShaderMaterial;
        Sprite2D? cornerGearTop = holoLayer?.GetNodeOrNull<Sprite2D>("CornerGearTopRight");
        Sprite2D? cornerGearBot = holoLayer?.GetNodeOrNull<Sprite2D>("CornerGearBottomRight");
        Sprite2D? floatingGear = holoLayer?.GetNodeOrNull<Sprite2D>("FloatingGearHalo");
        Sprite2D? gauntletOuter = holoLayer?.GetNodeOrNull<Sprite2D>("GauntletHoloOuter");
        Sprite2D? gauntletInner = holoLayer?.GetNodeOrNull<Sprite2D>("GauntletHoloInner");
        Sprite2D? wrenchFlare = holoLayer?.GetNodeOrNull<Sprite2D>("WrenchStarFlare");
        CpuParticles2D? hoverBurst = holoLayer?.GetNodeOrNull<CpuParticles2D>("HoverBurst");
        CpuParticles2D? nebulaMotes = root.GetNodeOrNull<CpuParticles2D>("NebulaMotes");
        CpuParticles2D? forgeSparks = root.GetNodeOrNull<CpuParticles2D>("ForgeSparks");
        CpuParticles2D? starTwinkles = root.GetNodeOrNull<CpuParticles2D>("StarTwinkles");

        Vector2 motesBasePos = nebulaMotes?.Position ?? Vector2.Zero;
        Vector2 sparksBasePos = forgeSparks?.Position ?? Vector2.Zero;
        Vector2 starsBasePos = starTwinkles?.Position ?? Vector2.Zero;

        var rng = new Random();
        float elapsed = 0f;

        // Entrance transition state (0.55s smooth zoom-settle + starlight bloom)
        float revealTimer = 0.55f;
        root.Connect(CanvasItem.SignalName.VisibilityChanged, Callable.From(() =>
        {
            if (GodotObject.IsInstanceValid(root) && root.IsVisibleInTree())
            {
                revealTimer = 0.50f;
            }
        }));

        // Blink state machine
        float blinkCooldown = 1.9f + (float)rng.NextDouble() * 1.8f;
        float blinkPhase = -1f; // >= 0 while blinking
        bool doubleBlinkQueued = false;
        float smileHoldTimer = 0f;

        // Ear twitch state machine
        float earCooldown = 2.6f + (float)rng.NextDouble() * 3.0f;
        float earTimerL = -1f;
        float earTimerR = -1f;

        // Mouse 2.5D parallax & hover easter egg
        Vector2 smoothParallax = Vector2.Zero;
        float hoverGlow = 0f;
        bool wasHoveringInteractive = false;
        float hoverBurstCooldown = 0f;

        SceneTree? tree = root.GetTree();
        if (tree == null)
        {
            return;
        }

        Callable tick = default;
        tick = Callable.From(() =>
        {
            if (!GodotObject.IsInstanceValid(root) || !GodotObject.IsInstanceValid(backdrop))
            {
                if (GodotObject.IsInstanceValid(tree) && tree.IsConnected(SceneTree.SignalName.ProcessFrame, tick))
                {
                    tree.Disconnect(SceneTree.SignalName.ProcessFrame, tick);
                }
                return;
            }
            if (!root.IsVisibleInTree())
            {
                return;
            }

            float dt = Mathf.Clamp((float)root.GetProcessDeltaTime(), 0.001f, 0.05f);
            elapsed += dt;

            // 1. Entrance reveal zoom-settle & bloom
            if (revealTimer > 0f)
            {
                revealTimer = Math.Max(0f, revealTimer - dt);
                float u = revealTimer / 0.55f;
                float ease = u * u * u;
                liveStage.PivotOffset = root.Size * 0.5f;
                float zoom = 1.0f + 0.042f * ease;
                liveStage.Scale = new Vector2(zoom, zoom);
                mat?.SetShaderParameter("reveal_flash", ease);
            }
            else
            {
                liveStage.Scale = Vector2.One;
                mat?.SetShaderParameter("reveal_flash", 0f);
            }

            // 2. Compute exact COVER-fitted Rect2 of the 1920x1080 art inside Backdrop
            Vector2 bdSize = backdrop.Size;
            Vector2 bdPos = backdrop.Position;
            float artAspect = ArtWidth / ArtHeight;
            float boxAspect = bdSize.Y > 1f ? bdSize.X / bdSize.Y : artAspect;
            float drawW, drawH;
            if (boxAspect >= artAspect)
            {
                drawW = bdSize.X;
                drawH = bdSize.X / artAspect;
            }
            else
            {
                drawH = bdSize.Y;
                drawW = bdSize.Y * artAspect;
            }
            Vector2 drawOrigin = bdPos + (bdSize - new Vector2(drawW, drawH)) * 0.5f;
            float uniformScale = drawW / ArtWidth;
            Vector2 UvToLocal(float u, float v) => drawOrigin + new Vector2(u * drawW, v * drawH);

            // 3. Smooth 2.5D Mouse Parallax + Interactive Hover Detection
            Vector2 mouseLocal = root.GetLocalMousePosition();
            Vector2 rootSize = root.Size;
            Vector2 normMouse = rootSize.X > 1f && rootSize.Y > 1f
                ? new Vector2(
                    Mathf.Clamp((mouseLocal.X / rootSize.X) * 2f - 1f, -1f, 1f),
                    Mathf.Clamp((mouseLocal.Y / rootSize.Y) * 2f - 1f, -1f, 1f))
                : Vector2.Zero;

            Vector2 targetParallax = new Vector2(-normMouse.X * 16f, -normMouse.Y * 10f);
            smoothParallax = smoothParallax.Lerp(targetParallax, 1f - Mathf.Exp(-5.5f * dt));
            liveStage.Position = smoothParallax;

            if (nebulaMotes != null) nebulaMotes.Position = motesBasePos + smoothParallax * 0.45f;
            if (forgeSparks != null) forgeSparks.Position = sparksBasePos + smoothParallax * 1.45f;
            if (starTwinkles != null) starTwinkles.Position = starsBasePos + smoothParallax * 1.85f;

            // Convert mouse position into artwork UV to check hover over Cat Ears / Head or ✦ Wrench Core!
            Vector2 mouseInStage = mouseLocal - liveStage.Position;
            float mu = drawW > 1f ? (mouseInStage.X - drawOrigin.X) / drawW : -1f;
            float mv = drawH > 1f ? (mouseInStage.Y - drawOrigin.Y) / drawH : -1f;
            bool hoverWrench = Mathf.Abs(mu - 0.885f) < 0.065f && Mathf.Abs(mv - 0.176f) < 0.095f;
            bool hoverEars = Mathf.Abs(mu - 0.665f) < 0.085f && Mathf.Abs(mv - 0.145f) < 0.095f;
            bool hoverGauntlet = Mathf.Abs(mu - 0.828f) < 0.055f && Mathf.Abs(mv - 0.452f) < 0.085f;
            bool isHovering = hoverWrench || hoverEars || hoverGauntlet;

            hoverBurstCooldown = Math.Max(0f, hoverBurstCooldown - dt);
            if (isHovering && !wasHoveringInteractive && hoverBurstCooldown <= 0f)
            {
                hoverBurstCooldown = 1.35f;
                // Playful double ear twitch + happy smile-blink + starlight burst!
                earTimerL = 0f;
                earTimerR = 0.06f;
                if (hoverEars)
                {
                    smileHoldTimer = 0.42f;
                }
                if (hoverBurst != null)
                {
                    hoverBurst.Position = hoverEars
                        ? UvToLocal(0.668f, 0.155f)
                        : hoverGauntlet
                            ? UvToLocal(0.828f, 0.452f)
                            : UvToLocal(0.885f, 0.176f);
                    hoverBurst.Restart();
                    hoverBurst.Emitting = true;
                }
            }
            wasHoveringInteractive = isHovering;

            float targetHover = isHovering ? 1f : 0f;
            hoverGlow = Mathf.Lerp(hoverGlow, targetHover, 1f - Mathf.Exp(-7.5f * dt));
            mat?.SetShaderParameter("hover_glow", hoverGlow);

            // 4. Natural Blinking State Machine
            float blinkVal = 0f;
            if (smileHoldTimer > 0f)
            {
                smileHoldTimer = Math.Max(0f, smileHoldTimer - dt);
                blinkVal = Mathf.Clamp(smileHoldTimer > 0.08f ? 1f : smileHoldTimer / 0.08f, 0f, 1f);
            }
            else if (blinkPhase >= 0f)
            {
                blinkPhase += dt;
                const float closeDur = 0.065f;
                const float holdDur = 0.045f;
                const float openDur = 0.115f;
                float total = closeDur + holdDur + openDur;
                if (blinkPhase < closeDur)
                {
                    blinkVal = blinkPhase / closeDur;
                }
                else if (blinkPhase < closeDur + holdDur)
                {
                    blinkVal = 1f;
                }
                else if (blinkPhase < total)
                {
                    blinkVal = 1f - (blinkPhase - closeDur - holdDur) / openDur;
                }
                else
                {
                    blinkVal = 0f;
                    blinkPhase = -1f;
                    if (doubleBlinkQueued)
                    {
                        doubleBlinkQueued = false;
                        blinkCooldown = 0.13f;
                    }
                    else
                    {
                        blinkCooldown = 2.9f + (float)rng.NextDouble() * 3.4f;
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

            // 5. Adorable Periodic Cat-Ear Twitches
            earCooldown -= dt;
            if (earCooldown <= 0f && earTimerL < 0f && earTimerR < 0f)
            {
                earCooldown = 3.6f + (float)rng.NextDouble() * 4.4f;
                int pick = rng.Next(3);
                if (pick == 0) earTimerL = 0f;
                else if (pick == 1) earTimerR = 0f;
                else { earTimerL = 0f; earTimerR = 0.05f; }
            }

            float EvalEarTwitch(ref float timer)
            {
                if (timer < 0f) return 0f;
                timer += dt;
                const float dur = 0.28f;
                if (timer >= dur)
                {
                    timer = -1f;
                    return 0f;
                }
                float p = timer / dur;
                // Snappy damped flick
                return Mathf.Sin(p * Mathf.Pi * 2.0f) * Mathf.Exp(-p * 3.2f) * 1.15f;
            }
            mat?.SetShaderParameter("ear_twitch_l", EvalEarTwitch(ref earTimerL));
            mat?.SetShaderParameter("ear_twitch_r", EvalEarTwitch(ref earTimerR));

            // 6. UV-Locked Rotating Holographic Clockwork Gears & Pulsing ✦ Wrench Star-Core
            float breathLiftPx = -Mathf.Sin(elapsed * 1.75f) * 0.0024f * drawH;
            float gearBobPx = Mathf.Sin(elapsed * 2.35f) * 0.0048f * drawH;

            if (cornerGearTop != null)
            {
                cornerGearTop.Position = UvToLocal(0.895f, 0.105f);
                cornerGearTop.Scale = Vector2.One * (0.90f * uniformScale);
                cornerGearTop.Rotation = elapsed * 0.14f;
            }
            if (cornerGearBot != null)
            {
                cornerGearBot.Position = UvToLocal(0.945f, 0.945f);
                cornerGearBot.Scale = Vector2.One * (0.84f * uniformScale);
                cornerGearBot.Rotation = -elapsed * 0.11f;
            }
            if (floatingGear != null)
            {
                floatingGear.Position = UvToLocal(0.560f, 0.245f) + new Vector2(0f, gearBobPx + breathLiftPx * 0.4f);
                float fPulse = 0.64f + 0.05f * Mathf.Sin(elapsed * 2.6f);
                floatingGear.Scale = Vector2.One * (fPulse * uniformScale);
                floatingGear.Rotation = elapsed * 0.52f;
                floatingGear.Modulate = new Color(1.0f, 0.68f, 0.96f, 0.34f + 0.14f * Mathf.Sin(elapsed * 2.6f));
            }
            if (gauntletOuter != null)
            {
                gauntletOuter.Position = UvToLocal(0.828f, 0.452f) + new Vector2(0f, breathLiftPx);
                float gScale = (0.37f + 0.05f * hoverGlow) * uniformScale;
                gauntletOuter.Scale = new Vector2(gScale, gScale * 0.74f);
                gauntletOuter.Rotation = elapsed * (0.68f + hoverGlow * 1.1f);
                gauntletOuter.Modulate = new Color(0.90f, 0.60f, 1.0f, 0.36f + 0.22f * hoverGlow);
            }
            if (gauntletInner != null)
            {
                gauntletInner.Position = UvToLocal(0.828f, 0.452f) + new Vector2(0f, breathLiftPx);
                float giScale = (0.42f + 0.06f * hoverGlow) * uniformScale;
                gauntletInner.Scale = new Vector2(giScale, giScale * 0.74f);
                gauntletInner.Rotation = -elapsed * (0.95f + hoverGlow * 1.4f);
                gauntletInner.Modulate = new Color(1.0f, 0.85f, 0.62f, 0.44f + 0.26f * hoverGlow);
            }
            if (wrenchFlare != null)
            {
                wrenchFlare.Position = UvToLocal(0.885f, 0.176f) + new Vector2(0f, breathLiftPx);
                float wPulse = 0.5f + 0.5f * Mathf.Sin(elapsed * 3.1f);
                float wScale = (0.66f + 0.18f * wPulse + 0.26f * hoverGlow) * uniformScale;
                wrenchFlare.Scale = Vector2.One * wScale;
                wrenchFlare.Rotation = Mathf.Sin(elapsed * 0.85f) * 0.16f;
                wrenchFlare.Modulate = new Color(1.0f, 0.86f + 0.10f * wPulse, 0.96f, 0.65f + 0.25f * wPulse + 0.10f * hoverGlow);
            }
        });

        tree.Connect(SceneTree.SignalName.ProcessFrame, tick);
        root.Connect(Node.SignalName.TreeExiting, Callable.From(() =>
        {
            if (GodotObject.IsInstanceValid(tree) && tree.IsConnected(SceneTree.SignalName.ProcessFrame, tick))
            {
                tree.Disconnect(SceneTree.SignalName.ProcessFrame, tick);
            }
        }));
    }
}
