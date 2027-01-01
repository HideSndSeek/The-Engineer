using System;
using Godot;

namespace TheEngineer.Core;

/// <summary>
/// Vanilla-matched living Character Select animator for char_select_bg_engineer.tscn (v5):
/// - Viewport-accurate framing compensating for NCharacterSelectScreenBg's 1.10x–1.27x parent scale
///   so Engineer's head, cat ears, ahoge, giant starlight wrench & cat tail stay 100% framed
///   with generous cosmic headroom across 16:9, 16:10, 21:9, and 4:3 displays.
/// - Organic flowing lavender hair, ahoge, skirt ribbon & cat tail wind physics driven in shader.
/// - Calm vanilla-Spine breathing loop + UV-locked pixel-exact eye blink + elastic cat-ear twitch.
/// - Subtle 2.5D mouse parallax & tasteful interactive starlight reaction on ears / wrench / gauntlet.
/// </summary>
public static class EngineerSelectBgAnimator
{
    private const string AttachedMeta = "eng_select_live_attached";
    private const float ArtWidth = 2180f;
    private const float ArtHeight = 1200f;

    // Right-biased horizontal framing (0.68): on narrower 16:10 / 4:3 monitors,
    // the left cosmic sky absorbs the crop while Engineer + giant wrench + tail stay 100% visible!
    private const float HorizontalAlign = 0.68f;
    private const float ShakeOverscan = 1.038f;

    // Interactive hotspots in 2180x1200 wide-canvas UV coordinates
    private static readonly Vector2 WrenchUv = new(1838f / ArtWidth, 306f / ArtHeight);
    private static readonly Vector2 EarsUv = new(1425f / ArtWidth, 232f / ArtHeight);
    private static readonly Vector2 GauntletUv = new(1725f / ArtWidth, 576f / ArtHeight);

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
        if (liveStage == null || backdrop == null)
        {
            return;
        }
        root.SetMeta(AttachedMeta, true);

        ShaderMaterial? mat = backdrop.Material as ShaderMaterial;
        CpuParticles2D? goldEmbers = liveStage.GetNodeOrNull<CpuParticles2D>("GoldEmbers");
        CpuParticles2D? starTwinkles = liveStage.GetNodeOrNull<CpuParticles2D>("StarTwinkles");
        CpuParticles2D? hoverBurst = liveStage.GetNodeOrNull<CpuParticles2D>("HoverBurst");

        Vector2 embersBasePos = goldEmbers?.Position ?? new Vector2(1480f, 1080f);
        Vector2 starsBasePos = starTwinkles?.Position ?? new Vector2(1260f, 560f);

        var rng = new Random();
        float elapsed = 0f;
        float revealTimer = 0.42f;

        root.Connect(CanvasItem.SignalName.VisibilityChanged, Callable.From(() =>
        {
            if (GodotObject.IsInstanceValid(root) && root.IsVisibleInTree())
            {
                revealTimer = 0.40f;
            }
        }));

        // Natural blink / double-blink state machine
        float blinkCooldown = 1.9f + (float)rng.NextDouble() * 1.8f;
        float blinkPhase = -1f;
        bool doubleBlinkQueued = false;

        // Subtle spring-damper cat-ear elastic twitch state (lively & adorable!)
        float earCooldown = 1.15f + (float)rng.NextDouble() * 1.1f;
        float earTimerL = -1f;
        float earTimerR = -1f;
        float earVelL = 0f, earPosL = 0f;
        float earVelR = 0f, earPosR = 0f;

        // Smooth 2.5D mouse parallax & hover response
        Vector2 smoothParallax = Vector2.Zero;
        float hoverGlow = 0f;
        bool wasHovering = false;
        float hoverBurstCooldown = 0f;

        void UpdateLayout(float revealZoom, Vector2 parallaxArtPx)
        {
            // Compute actual viewport rect in root-local coordinates so NCharacterSelectScreenBg's
            // 1.10x–1.268x parent scale never over-zooms or crops the top of her head!
            Rect2 vpRect = root.GetViewportRect();
            Transform2D toLocal = root.GetGlobalTransformWithCanvas().AffineInverse();
            Vector2 tl = toLocal * vpRect.Position;
            Vector2 br = toLocal * (vpRect.Position + vpRect.Size);
            Vector2 visOrigin = new(Mathf.Min(tl.X, br.X), Mathf.Min(tl.Y, br.Y));
            Vector2 visSize = new(Mathf.Abs(br.X - tl.X), Mathf.Abs(br.Y - tl.Y));
            if (visSize.X < 10f || visSize.Y < 10f)
            {
                visOrigin = Vector2.Zero;
                visSize = root.Size.X > 10f ? root.Size : new Vector2(1920f, 1080f);
            }

            // Cover visible viewport with clean shake-safe overscan (1.038x)
            float coverScale = Mathf.Max(visSize.X / ArtWidth, visSize.Y / ArtHeight) * ShakeOverscan * revealZoom;
            float drawW = ArtWidth * coverScale;
            float drawH = ArtHeight * coverScale;

            // Right-biased X alignment (0.68) keeps Engineer + giant wrench + tail 100% framed on 16:10 & 16:9!
            // Vertical alignment anchors bottom cleanly while preserving generous starry headroom above cat ears!
            float posX = visOrigin.X + (visSize.X - drawW) * HorizontalAlign + parallaxArtPx.X * coverScale;
            float posY = visOrigin.Y + (visSize.Y - drawH) * 0.56f + parallaxArtPx.Y * coverScale;

            liveStage.Size = new Vector2(ArtWidth, ArtHeight);
            liveStage.Scale = new Vector2(coverScale, coverScale);
            liveStage.Position = new Vector2(posX, posY);
        }

        // Apply layout immediately on attach so frame 0 is already 100% framed!
        UpdateLayout(1.022f, Vector2.Zero);

        Callable tick = default;
        tick = Callable.From(() =>
        {
            if (!GodotObject.IsInstanceValid(root) || !GodotObject.IsInstanceValid(liveStage))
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

            // 1. Clean subtle entrance ease (1.022 -> 1.000, zero harsh flash)
            float revealZoom = 1.0f;
            if (revealTimer > 0f)
            {
                revealTimer = Math.Max(0f, revealTimer - dt);
                float u = revealTimer / 0.42f;
                float ease = u * u * u;
                revealZoom = 1.0f + 0.022f * ease;
                mat?.SetShaderParameter("reveal_flash", ease);
            }
            else
            {
                mat?.SetShaderParameter("reveal_flash", 0f);
            }

            // 2. Subtle 2.5D Mouse Parallax in viewport coordinates
            Rect2 vpRect = root.GetViewportRect();
            Vector2 vpMouse = root.GetViewport().GetMousePosition();
            Vector2 normMouse = vpRect.Size.X > 1f && vpRect.Size.Y > 1f
                ? new Vector2(
                    Mathf.Clamp((vpMouse.X / vpRect.Size.X) * 2f - 1f, -1f, 1f),
                    Mathf.Clamp((vpMouse.Y / vpRect.Size.Y) * 2f - 1f, -1f, 1f))
                : Vector2.Zero;

            Vector2 targetParallax = new(-normMouse.X * 12f, -normMouse.Y * 7f);
            smoothParallax = smoothParallax.Lerp(targetParallax, 1f - Mathf.Exp(-5.5f * dt));

            UpdateLayout(revealZoom, smoothParallax);

            // Subtle foreground depth parallax on ambient sparkles
            if (goldEmbers != null) goldEmbers.Position = embersBasePos + smoothParallax * 1.4f;
            if (starTwinkles != null) starTwinkles.Position = starsBasePos + smoothParallax * 2.0f;

            // 3. Interactive Hover Detection in exact 2180x1200 art UV space
            Vector2 mouseArt = liveStage.GetLocalMousePosition();
            float mu = mouseArt.X / ArtWidth;
            float mv = mouseArt.Y / ArtHeight;
            bool hoverWrench = Mathf.Abs(mu - WrenchUv.X) < 0.058f && Mathf.Abs(mv - WrenchUv.Y) < 0.085f;
            bool hoverEars = Mathf.Abs(mu - EarsUv.X) < 0.075f && Mathf.Abs(mv - EarsUv.Y) < 0.085f;
            bool hoverGauntlet = Mathf.Abs(mu - GauntletUv.X) < 0.052f && Mathf.Abs(mv - GauntletUv.Y) < 0.075f;
            bool isHovering = hoverWrench || hoverEars || hoverGauntlet;

            hoverBurstCooldown = Math.Max(0f, hoverBurstCooldown - dt);
            if (isHovering && !wasHovering && hoverBurstCooldown <= 0f)
            {
                hoverBurstCooldown = 1.35f;
                earTimerL = 0f;
                earTimerR = 0.06f;
                earVelL -= 9.5f;
                earVelR += 9.5f;
                if (hoverBurst != null)
                {
                    Vector2 hitUv = hoverEars ? EarsUv : (hoverGauntlet ? GauntletUv : WrenchUv);
                    hoverBurst.Position = new Vector2(hitUv.X * ArtWidth, hitUv.Y * ArtHeight);
                    hoverBurst.Restart();
                    hoverBurst.Emitting = true;
                }
            }
            wasHovering = isHovering;

            hoverGlow = Mathf.Lerp(hoverGlow, isHovering ? 1f : 0f, 1f - Mathf.Exp(-7.0f * dt));
            mat?.SetShaderParameter("hover_glow", hoverGlow);

            // 4. Pixel-Exact In-Shader Eye Blink
            float blinkAlpha = 0f;
            if (blinkPhase >= 0f)
            {
                blinkPhase += dt;
                const float closeDur = 0.055f;
                const float holdDur = 0.048f;
                const float openDur = 0.095f;
                float total = closeDur + holdDur + openDur;
                if (blinkPhase < closeDur) blinkAlpha = blinkPhase / closeDur;
                else if (blinkPhase < closeDur + holdDur) blinkAlpha = 1f;
                else if (blinkPhase < total) blinkAlpha = 1f - (blinkPhase - closeDur - holdDur) / openDur;
                else
                {
                    blinkAlpha = 0f;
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
            mat?.SetShaderParameter("blink_amount", blinkAlpha);

            // 5. Lively Elastic Pivot-Rotated Cat-Ear Wiggle & Double-Flick (shader-driven — 0% detachment!)
            earCooldown -= dt;
            if (earCooldown <= 0f && earTimerL < 0f && earTimerR < 0f)
            {
                earCooldown = 2.1f + (float)rng.NextDouble() * 2.4f;
                int pick = rng.Next(4);
                if (pick == 0) earTimerL = 0f;
                else if (pick == 1) earTimerR = 0f;
                else if (pick == 2) { earTimerL = 0f; earTimerR = 0.065f; }
                else { earTimerR = 0f; earTimerL = 0.065f; }
            }

            float EvalFlick(ref float timer, float sign)
            {
                if (timer < 0f) return 0f;
                timer += dt;
                const float dur = 0.44f;
                if (timer >= dur) { timer = -1f; return 0f; }
                float p = timer / dur;
                // Crisp double-flick cat-ear bounce (damped sinusoidal twitch!)
                return sign * Mathf.Sin(p * Mathf.Pi * 3.0f) * Mathf.Exp(-p * 2.6f) * 1.25f;
            }

            // Gentle curious idle ear breathing sway + snappy random flick + reactive hover perk-up!
            float targetL = Mathf.Sin(elapsed * 1.55f) * 0.22f + Mathf.Sin(elapsed * 0.72f + 1.1f) * 0.12f
                          + EvalFlick(ref earTimerL, -1f) - hoverGlow * 0.42f;
            float targetR = Mathf.Sin(elapsed * 1.55f + 0.65f) * 0.22f + Mathf.Sin(elapsed * 0.68f + 2.3f) * 0.12f
                          + EvalFlick(ref earTimerR, 1f) + hoverGlow * 0.42f;

            earVelL += ((targetL - earPosL) * 155f - earVelL * 12.5f) * dt;
            earPosL += earVelL * dt;
            earVelR += ((targetR - earPosR) * 155f - earVelR * 12.5f) * dt;
            earPosR += earVelR * dt;

            mat?.SetShaderParameter("ear_twitch_l", Mathf.Clamp(earPosL, -1.45f, 1.45f));
            mat?.SetShaderParameter("ear_twitch_r", Mathf.Clamp(earPosR, -1.45f, 1.45f));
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
