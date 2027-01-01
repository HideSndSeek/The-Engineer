using System;
using Godot;

namespace TheEngineer.Core;

/// <summary>
/// Vanilla-matched living Character Select animator for char_select_bg_engineer.tscn (v5.2):
/// - Zero layout thrashing: sets liveStage.Size ONCE on attach and caches viewport-to-local
///   transforms, only recomputing when viewport dimensions or parent canvas transform change.
/// - Zero per-frame StringName allocations & zero synchronous GetLocalMousePosition() flush.
/// - Smooth clamped delta-time accumulation pushed via shader anim_time uniform for silky 60fps.
/// - Cohesive zero-tear hair flow, curved pivot cat-tail wag, elastic cat-ear spring twitch,
///   calm Spine-style breathing, pixel-exact eye blink, and tasteful 2.5D mouse parallax.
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

    // Cached StringNames to avoid per-frame Godot Variant/StringName marshaling overhead
    private static readonly StringName ParamAnimTime = new("anim_time");
    private static readonly StringName ParamRevealFlash = new("reveal_flash");
    private static readonly StringName ParamHoverGlow = new("hover_glow");
    private static readonly StringName ParamBlinkAmount = new("blink_amount");
    private static readonly StringName ParamEarTwitchL = new("ear_twitch_l");
    private static readonly StringName ParamEarTwitchR = new("ear_twitch_r");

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

        // Set fixed art-space Control size ONCE on attach (never dirty Control layout per frame!)
        Vector2 fixedArtSize = new(ArtWidth, ArtHeight);
        if (Mathf.Abs(liveStage.Size.X - ArtWidth) > 0.5f || Mathf.Abs(liveStage.Size.Y - ArtHeight) > 0.5f)
        {
            liveStage.Size = fixedArtSize;
        }

        ShaderMaterial? mat = backdrop.Material as ShaderMaterial;
        CpuParticles2D? goldEmbers = liveStage.GetNodeOrNull<CpuParticles2D>("GoldEmbers");
        CpuParticles2D? starTwinkles = liveStage.GetNodeOrNull<CpuParticles2D>("StarTwinkles");
        CpuParticles2D? hoverBurst = liveStage.GetNodeOrNull<CpuParticles2D>("HoverBurst");

        Vector2 embersBasePos = goldEmbers?.Position ?? new Vector2(1480f, 1080f);
        Vector2 starsBasePos = starTwinkles?.Position ?? new Vector2(1260f, 560f);

        var rng = new Random();
        float animTime = 0f;
        float smoothDt = 1f / 60f;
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

        // Subtle spring-damper cat-ear elastic twitch state
        float earCooldown = 1.15f + (float)rng.NextDouble() * 1.1f;
        float earTimerL = -1f;
        float earTimerR = -1f;
        float earVelL = 0f, earPosL = 0f;
        float earVelR = 0f, earPosR = 0f;

        // Smooth 2.5D mouse parallax & hover response
        Vector2 smoothParallax = Vector2.Zero;
        Vector2 lastAppliedParallax = new(float.NaN, float.NaN);
        float hoverGlow = 0f;
        bool wasHovering = false;
        float hoverBurstCooldown = 0f;

        // Cached viewport/parent transform geometry (recomputed ONLY when viewport or parent xform changes)
        bool hasCachedMetrics = false;
        Rect2 cachedVpRect = default;
        Transform2D cachedParentXform = Transform2D.Identity;
        Transform2D cachedToLocal = Transform2D.Identity;
        Vector2 cachedVisOrigin = Vector2.Zero;
        Vector2 cachedVisSize = new(1920f, 1080f);
        float cachedBaseCoverScale = 1f;

        // Last applied liveStage transform & shader uniform values to skip redundant native writes
        float lastStageScale = -1f;
        Vector2 lastStagePos = new(float.NaN, float.NaN);
        float lastRevealFlash = -1f;
        float lastHoverGlow = -1f;
        float lastBlinkAmount = -1f;
        float lastEarL = float.NaN;
        float lastEarR = float.NaN;

        static bool TransformChanged(in Transform2D a, in Transform2D b)
        {
            return Mathf.Abs(a.X.X - b.X.X) > 1e-4f || Mathf.Abs(a.X.Y - b.X.Y) > 1e-4f
                || Mathf.Abs(a.Y.X - b.Y.X) > 1e-4f || Mathf.Abs(a.Y.Y - b.Y.Y) > 1e-4f
                || Mathf.Abs(a.Origin.X - b.Origin.X) > 0.05f || Mathf.Abs(a.Origin.Y - b.Origin.Y) > 0.05f;
        }

        static bool RectChanged(in Rect2 a, in Rect2 b)
        {
            return Mathf.Abs(a.Position.X - b.Position.X) > 0.5f || Mathf.Abs(a.Position.Y - b.Position.Y) > 0.5f
                || Mathf.Abs(a.Size.X - b.Size.X) > 0.5f || Mathf.Abs(a.Size.Y - b.Size.Y) > 0.5f;
        }

        void RefreshViewportCacheIfNeeded(in Rect2 vpRect)
        {
            Transform2D parentXform = root.GetGlobalTransformWithCanvas();
            if (hasCachedMetrics && !RectChanged(vpRect, cachedVpRect) && !TransformChanged(parentXform, cachedParentXform))
            {
                return;
            }

            cachedVpRect = vpRect;
            cachedParentXform = parentXform;
            cachedToLocal = parentXform.AffineInverse();

            Vector2 tl = cachedToLocal * vpRect.Position;
            Vector2 br = cachedToLocal * (vpRect.Position + vpRect.Size);
            cachedVisOrigin = new Vector2(Mathf.Min(tl.X, br.X), Mathf.Min(tl.Y, br.Y));
            cachedVisSize = new Vector2(Mathf.Abs(br.X - tl.X), Mathf.Abs(br.Y - tl.Y));
            if (cachedVisSize.X < 10f || cachedVisSize.Y < 10f)
            {
                cachedVisOrigin = Vector2.Zero;
                cachedVisSize = root.Size.X > 10f ? root.Size : new Vector2(1920f, 1080f);
            }

            cachedBaseCoverScale = Mathf.Max(cachedVisSize.X / ArtWidth, cachedVisSize.Y / ArtHeight) * ShakeOverscan;
            hasCachedMetrics = true;

            // Only re-ensure fixed size if an external container ever altered it
            if (Mathf.Abs(liveStage.Size.X - ArtWidth) > 0.5f || Mathf.Abs(liveStage.Size.Y - ArtHeight) > 0.5f)
            {
                liveStage.Size = fixedArtSize;
            }
        }

        void ApplyStageTransform(in Rect2 vpRect, float revealZoom, Vector2 parallaxArtPx)
        {
            RefreshViewportCacheIfNeeded(vpRect);

            float coverScale = cachedBaseCoverScale * revealZoom;
            float drawW = ArtWidth * coverScale;
            float drawH = ArtHeight * coverScale;

            float posX = cachedVisOrigin.X + (cachedVisSize.X - drawW) * HorizontalAlign + parallaxArtPx.X * coverScale;
            float posY = cachedVisOrigin.Y + (cachedVisSize.Y - drawH) * 0.56f + parallaxArtPx.Y * coverScale;
            Vector2 targetPos = new(posX, posY);

            if (Mathf.Abs(coverScale - lastStageScale) > 1e-4f)
            {
                liveStage.Scale = new Vector2(coverScale, coverScale);
                lastStageScale = coverScale;
            }
            if (float.IsNaN(lastStagePos.X) || (targetPos - lastStagePos).LengthSquared() > 0.0004f)
            {
                liveStage.Position = targetPos;
                lastStagePos = targetPos;
            }
        }

        // Apply layout immediately on attach so frame 0 is already 100% framed!
        ApplyStageTransform(root.GetViewportRect(), 1.022f, Vector2.Zero);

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

            // Smooth clamped frame delta so single-frame stalls never cause jerky time jumps
            float rawDt = Mathf.Clamp((float)root.GetProcessDeltaTime(), 0.001f, 0.033f);
            smoothDt = Mathf.Lerp(smoothDt, rawDt, 0.35f);
            float dt = rawDt;
            animTime += smoothDt;
            mat?.SetShaderParameter(ParamAnimTime, animTime);

            // 1. Clean subtle entrance ease (1.022 -> 1.000, zero harsh flash)
            float revealZoom = 1.0f;
            float revealFlash = 0f;
            if (revealTimer > 0f)
            {
                revealTimer = Math.Max(0f, revealTimer - dt);
                float u = revealTimer / 0.42f;
                float ease = u * u * u;
                revealZoom = 1.0f + 0.022f * ease;
                revealFlash = ease;
            }
            if (Mathf.Abs(revealFlash - lastRevealFlash) > 1e-4f)
            {
                mat?.SetShaderParameter(ParamRevealFlash, revealFlash);
                lastRevealFlash = revealFlash;
            }

            // 2. Subtle 2.5D Mouse Parallax in viewport coordinates
            Viewport? vp = root.GetViewport();
            Rect2 vpRect = root.GetViewportRect();
            Vector2 vpMouse = vp != null ? vp.GetMousePosition() : Vector2.Zero;
            Vector2 normMouse = vpRect.Size.X > 1f && vpRect.Size.Y > 1f
                ? new Vector2(
                    Mathf.Clamp((vpMouse.X / vpRect.Size.X) * 2f - 1f, -1f, 1f),
                    Mathf.Clamp((vpMouse.Y / vpRect.Size.Y) * 2f - 1f, -1f, 1f))
                : Vector2.Zero;

            Vector2 targetParallax = new(-normMouse.X * 12f, -normMouse.Y * 7f);
            smoothParallax = smoothParallax.Lerp(targetParallax, 1f - Mathf.Exp(-5.5f * dt));

            ApplyStageTransform(vpRect, revealZoom, smoothParallax);

            // Subtle foreground depth parallax on ambient sparkles (only write when moved!)
            if (float.IsNaN(lastAppliedParallax.X) || (smoothParallax - lastAppliedParallax).LengthSquared() > 0.0025f)
            {
                if (goldEmbers != null) goldEmbers.Position = embersBasePos + smoothParallax * 1.4f;
                if (starTwinkles != null) starTwinkles.Position = starsBasePos + smoothParallax * 2.0f;
                lastAppliedParallax = smoothParallax;
            }

            // 3. Analytic Hover Detection in exact 2180x1200 art UV space
            //    (Avoids liveStage.GetLocalMousePosition() synchronous dirty-tree transform flush!)
            Vector2 rootLocalMouse = cachedToLocal * vpMouse;
            float invScale = lastStageScale > 1e-4f ? 1f / lastStageScale : 1f;
            Vector2 mouseArt = (rootLocalMouse - lastStagePos) * invScale;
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
            if (Mathf.Abs(hoverGlow - lastHoverGlow) > 5e-4f)
            {
                mat?.SetShaderParameter(ParamHoverGlow, hoverGlow);
                lastHoverGlow = hoverGlow;
            }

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
            if (Mathf.Abs(blinkAlpha - lastBlinkAmount) > 5e-4f)
            {
                mat?.SetShaderParameter(ParamBlinkAmount, blinkAlpha);
                lastBlinkAmount = blinkAlpha;
            }

            // 5. Lively Elastic Pivot-Rotated Cat-Ear Wiggle & Double-Flick (sub-stepped spring!)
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
                return sign * Mathf.Sin(p * Mathf.Pi * 3.0f) * Mathf.Exp(-p * 2.6f) * 1.25f;
            }

            float targetL = Mathf.Sin(animTime * 1.45f) * 0.22f + Mathf.Sin(animTime * 0.68f + 1.1f) * 0.12f
                          + EvalFlick(ref earTimerL, -1f) - hoverGlow * 0.42f;
            float targetR = Mathf.Sin(animTime * 1.45f + 0.65f) * 0.22f + Mathf.Sin(animTime * 0.64f + 2.3f) * 0.12f
                          + EvalFlick(ref earTimerR, 1f) + hoverGlow * 0.42f;

            // 2 substeps when dt > 18ms so spring damper stays silky-stable at any FPS
            int subSteps = dt > 0.018f ? 2 : 1;
            float subDt = dt / subSteps;
            for (int s = 0; s < subSteps; s++)
            {
                earVelL += ((targetL - earPosL) * 155f - earVelL * 12.5f) * subDt;
                earPosL += earVelL * subDt;
                earVelR += ((targetR - earPosR) * 155f - earVelR * 12.5f) * subDt;
                earPosR += earVelR * subDt;
            }

            float clampedL = Mathf.Clamp(earPosL, -1.45f, 1.45f);
            float clampedR = Mathf.Clamp(earPosR, -1.45f, 1.45f);
            if (float.IsNaN(lastEarL) || Mathf.Abs(clampedL - lastEarL) > 5e-4f)
            {
                mat?.SetShaderParameter(ParamEarTwitchL, clampedL);
                lastEarL = clampedL;
            }
            if (float.IsNaN(lastEarR) || Mathf.Abs(clampedR - lastEarR) > 5e-4f)
            {
                mat?.SetShaderParameter(ParamEarTwitchR, clampedR);
                lastEarR = clampedR;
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
