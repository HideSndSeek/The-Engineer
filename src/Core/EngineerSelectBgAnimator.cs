using System;
using Godot;

namespace TheEngineer.Core;

/// <summary>
/// Zero-blur crisp Live2D animator for char_select_bg_engineer.tscn:
/// - ZERO destructive UV warping on the 1920x1080 hero illustration (100% razor-sharp ink lines!)
/// - Articulated crisp pivot overlays for Left Cat Ear, Right Cat Ear, and Ahoge (spring-damper physics)
/// - Crisp pixel-exact anime Blink and Happy (^^) Smile expression overlays
/// - Subtle 2.5D multi-plane parallax across holo gears & 3 particle depths
/// - Interactive hover easter egg over her cat ears, gauntlet, or ✦ Great-Wrench star-core!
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
        SceneTree? tree = root.GetTree();
        if (tree == null)
        {
            return;
        }
        Control? liveStage = root.GetNodeOrNull<Control>("LiveStage");
        TextureRect? backdrop = root.GetNodeOrNull<TextureRect>("LiveStage/Backdrop");
        Node2D? artOverlay = root.GetNodeOrNull<Node2D>("LiveStage/ArtOverlayLayer");
        Node2D? holoLayer = root.GetNodeOrNull<Node2D>("LiveStage/HoloFxLayer");
        if (liveStage == null || backdrop == null)
        {
            return;
        }
        root.SetMeta(AttachedMeta, true);

        ShaderMaterial? mat = backdrop.Material as ShaderMaterial;

        // Articulated zero-blur character overlays
        Node2D? earLPivot = artOverlay?.GetNodeOrNull<Node2D>("SelEarLPivot");
        Node2D? earRPivot = artOverlay?.GetNodeOrNull<Node2D>("SelEarRPivot");
        Node2D? ahogePivot = artOverlay?.GetNodeOrNull<Node2D>("SelAhogePivot");
        Sprite2D? exprOverlay = artOverlay?.GetNodeOrNull<Sprite2D>("SelExprOverlay");

        Texture2D? blinkTex = EngineerTextureCache.Load("res://images/characters/engineer/rig/sel_expr_blink.png");
        Texture2D? happyTex = EngineerTextureCache.Load("res://images/characters/engineer/rig/sel_expr_happy.png");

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

        // Entrance transition state (0.48s smooth zoom-settle + starlight bloom)
        float revealTimer = 0.48f;
        root.Connect(CanvasItem.SignalName.VisibilityChanged, Callable.From(() =>
        {
            if (GodotObject.IsInstanceValid(root) && root.IsVisibleInTree())
            {
                revealTimer = 0.45f;
            }
        }));

        // Blink / Happy smile state machine
        float blinkCooldown = 1.8f + (float)rng.NextDouble() * 1.8f;
        float blinkPhase = -1f;
        bool doubleBlinkQueued = false;
        float smileHoldTimer = 0f;

        // Ear & ahoge spring-damper state
        float earCooldown = 2.4f + (float)rng.NextDouble() * 3.0f;
        float earTimerL = -1f;
        float earTimerR = -1f;
        float earVelL = 0f, earAngL = 0f;
        float earVelR = 0f, earAngR = 0f;

        // Subtle crisp 2.5D parallax & hover easter egg
        Vector2 smoothParallax = Vector2.Zero;
        float hoverGlow = 0f;
        bool wasHoveringInteractive = false;
        float hoverBurstCooldown = 0f;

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

            // 1. Entrance reveal zoom-settle & bloom (settles cleanly to exact 1.000 scale!)
            if (revealTimer > 0f)
            {
                revealTimer = Math.Max(0f, revealTimer - dt);
                float u = revealTimer / 0.48f;
                float ease = u * u * u;
                liveStage.PivotOffset = root.Size * 0.5f;
                float zoom = 1.0f + 0.032f * ease;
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

            // Lock ArtOverlayLayer 1:1 onto the exact 1920x1080 artwork pixel grid!
            if (artOverlay != null)
            {
                artOverlay.Position = drawOrigin;
                artOverlay.Scale = new Vector2(uniformScale, uniformScale);
            }

            // 3. Crisp subtle 2.5D Mouse Parallax (small crisp backdrop travel, rich foreground depth!)
            Vector2 mouseLocal = root.GetLocalMousePosition();
            Vector2 rootSize = root.Size;
            Vector2 normMouse = rootSize.X > 1f && rootSize.Y > 1f
                ? new Vector2(
                    Mathf.Clamp((mouseLocal.X / rootSize.X) * 2f - 1f, -1f, 1f),
                    Mathf.Clamp((mouseLocal.Y / rootSize.Y) * 2f - 1f, -1f, 1f))
                : Vector2.Zero;

            Vector2 targetParallax = new Vector2(-normMouse.X * 8f, -normMouse.Y * 5f);
            smoothParallax = smoothParallax.Lerp(targetParallax, 1f - Mathf.Exp(-6.0f * dt));
            // Pixel-snap the hero backdrop stage so 1080p ink lines stay razor-sharp even while moving!
            liveStage.Position = new Vector2(Mathf.Round(smoothParallax.X), Mathf.Round(smoothParallax.Y));

            if (nebulaMotes != null) nebulaMotes.Position = motesBasePos + smoothParallax * 0.55f;
            if (forgeSparks != null) forgeSparks.Position = sparksBasePos + smoothParallax * 2.1f;
            if (starTwinkles != null) starTwinkles.Position = starsBasePos + smoothParallax * 2.8f;

            // Interactive Hover Detection (Cat Ears / Head, ✦ Wrench Core, Silver Gauntlet)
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
                hoverBurstCooldown = 1.25f;
                earTimerL = 0f;
                earTimerR = 0.055f;
                earVelL -= 160f;
                earVelR += 160f;
                if (hoverEars)
                {
                    smileHoldTimer = 0.72f;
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

            // 4. Crisp Articulated Blink & Happy (^^) Smile Overlay
            float exprAlpha = 0f;
            Texture2D? exprTex = blinkTex;
            if (smileHoldTimer > 0f)
            {
                smileHoldTimer = Math.Max(0f, smileHoldTimer - dt);
                exprTex = happyTex ?? blinkTex;
                exprAlpha = Mathf.Clamp(smileHoldTimer > 0.10f ? 1f : smileHoldTimer / 0.10f, 0f, 1f);
            }
            else if (blinkPhase >= 0f)
            {
                blinkPhase += dt;
                const float closeDur = 0.055f;
                const float holdDur = 0.045f;
                const float openDur = 0.095f;
                float total = closeDur + holdDur + openDur;
                if (blinkPhase < closeDur) exprAlpha = blinkPhase / closeDur;
                else if (blinkPhase < closeDur + holdDur) exprAlpha = 1f;
                else if (blinkPhase < total) exprAlpha = 1f - (blinkPhase - closeDur - holdDur) / openDur;
                else
                {
                    exprAlpha = 0f;
                    blinkPhase = -1f;
                    if (doubleBlinkQueued)
                    {
                        doubleBlinkQueued = false;
                        blinkCooldown = 0.12f;
                    }
                    else
                    {
                        blinkCooldown = 2.8f + (float)rng.NextDouble() * 3.4f;
                        doubleBlinkQueued = rng.NextDouble() < 0.24;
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

            if (exprOverlay != null)
            {
                if (exprAlpha > 0.01f && exprTex != null)
                {
                    if (exprOverlay.Texture != exprTex) exprOverlay.Texture = exprTex;
                    exprOverlay.Visible = true;
                    exprOverlay.Modulate = new Color(1f, 1f, 1f, exprAlpha);
                }
                else
                {
                    exprOverlay.Visible = false;
                }
            }

            // 5. Crisp Articulated Cat-Ear & Ahoge Spring-Damper Physics (ZERO UV blur!)
            earCooldown -= dt;
            if (earCooldown <= 0f && earTimerL < 0f && earTimerR < 0f)
            {
                earCooldown = 3.2f + (float)rng.NextDouble() * 4.2f;
                int pick = rng.Next(3);
                if (pick == 0) earTimerL = 0f;
                else if (pick == 1) earTimerR = 0f;
                else { earTimerL = 0f; earTimerR = 0.05f; }
            }

            float EvalFlick(ref float timer, float sign)
            {
                if (timer < 0f) return 0f;
                timer += dt;
                const float dur = 0.30f;
                if (timer >= dur) { timer = -1f; return 0f; }
                float p = timer / dur;
                return sign * Mathf.Sin(p * Mathf.Pi * 2.0f) * Mathf.Exp(-p * 3.2f) * 14.0f;
            }

            float targetL = Mathf.Sin(elapsed * 1.45f) * 1.8f + EvalFlick(ref earTimerL, -1f) - hoverGlow * 4.5f;
            float targetR = Mathf.Sin(elapsed * 1.45f + 0.5f) * 1.8f + EvalFlick(ref earTimerR, 1f) + hoverGlow * 4.5f;

            // Spring integration
            earVelL += ((targetL - earAngL) * 140f - earVelL * 14f) * dt;
            earAngL += earVelL * dt;
            earVelR += ((targetR - earAngR) * 140f - earVelR * 14f) * dt;
            earAngR += earVelR * dt;

            if (earLPivot != null) earLPivot.RotationDegrees = earAngL;
            if (earRPivot != null) earRPivot.RotationDegrees = earAngR;
            if (ahogePivot != null)
            {
                ahogePivot.RotationDegrees = Mathf.Sin(elapsed * 2.65f) * 5.2f + (earAngL + earAngR) * 0.25f;
            }

            // 6. UV-Locked Rotating Holographic Clockwork Gears & Pulsing ✦ Wrench Star-Core
            float gearBobPx = Mathf.Sin(elapsed * 2.35f) * 0.0052f * drawH;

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
                floatingGear.Position = UvToLocal(0.560f, 0.245f) + new Vector2(0f, gearBobPx);
                float fPulse = 0.64f + 0.05f * Mathf.Sin(elapsed * 2.6f);
                floatingGear.Scale = Vector2.One * (fPulse * uniformScale);
                floatingGear.Rotation = elapsed * 0.52f;
                floatingGear.Modulate = new Color(1.0f, 0.68f, 0.96f, 0.34f + 0.14f * Mathf.Sin(elapsed * 2.6f));
            }
            if (gauntletOuter != null)
            {
                gauntletOuter.Position = UvToLocal(0.828f, 0.452f);
                float gScale = (0.37f + 0.05f * hoverGlow) * uniformScale;
                gauntletOuter.Scale = new Vector2(gScale, gScale * 0.74f);
                gauntletOuter.Rotation = elapsed * (0.68f + hoverGlow * 1.1f);
                gauntletOuter.Modulate = new Color(0.90f, 0.60f, 1.0f, 0.36f + 0.22f * hoverGlow);
            }
            if (gauntletInner != null)
            {
                gauntletInner.Position = UvToLocal(0.828f, 0.452f);
                float giScale = (0.42f + 0.06f * hoverGlow) * uniformScale;
                gauntletInner.Scale = new Vector2(giScale, giScale * 0.74f);
                gauntletInner.Rotation = -elapsed * (0.95f + hoverGlow * 1.4f);
                gauntletInner.Modulate = new Color(1.0f, 0.85f, 0.62f, 0.44f + 0.26f * hoverGlow);
            }
            if (wrenchFlare != null)
            {
                wrenchFlare.Position = UvToLocal(0.885f, 0.176f);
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
            Callable.From(() =>
            {
                bool stillInTree = GodotObject.IsInstanceValid(root) && root.IsInsideTree();
                if (stillInTree) return;
                if (GodotObject.IsInstanceValid(root) && root.HasMeta(AttachedMeta))
                {
                    root.RemoveMeta(AttachedMeta);
                }
                if (GodotObject.IsInstanceValid(tree) && tree.IsConnected(SceneTree.SignalName.ProcessFrame, tick))
                {
                    tree.Disconnect(SceneTree.SignalName.ProcessFrame, tick);
                }
            }).CallDeferred();
        }));
    }
}
