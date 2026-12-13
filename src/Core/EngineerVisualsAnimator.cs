using Godot;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace TheEngineer.Core;

/// <summary>
/// Provides smooth procedural 2D animation for The Engineer's non-Spine Sprite2D
/// (idle breathing bob, forward lunge on Attack, brass glow pulse on Cast/PowerUp,
/// knockback flash on Hit, and fade-drop on Dead).
/// </summary>
public static class EngineerVisualsAnimator
{
    private const string BasePosMeta = "eng_base_pos";
    private const string BaseScaleMeta = "eng_base_scale";
    private const string IdleTweenMeta = "eng_idle_tween";

    public static void AttachIdleBreathing(Node2D sprite)
    {
        if (!GodotObject.IsInstanceValid(sprite))
        {
            return;
        }
        if (!sprite.HasMeta(BasePosMeta))
        {
            sprite.SetMeta(BasePosMeta, sprite.Position);
            sprite.SetMeta(BaseScaleMeta, sprite.Scale);
        }
        Vector2 baseScale = sprite.GetMeta(BaseScaleMeta).AsVector2();
        Vector2 basePos = sprite.GetMeta(BasePosMeta).AsVector2();

        Tween tween = sprite.CreateTween();
        tween.SetLoops();
        tween.TweenProperty(sprite, "scale", new Vector2(baseScale.X * 1.015f, baseScale.Y * 0.985f), 1.35)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        tween.Parallel().TweenProperty(sprite, "position", basePos + new Vector2(0f, 3f), 1.35)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        tween.TweenProperty(sprite, "scale", baseScale, 1.35)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        tween.Parallel().TweenProperty(sprite, "position", basePos, 1.35)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        sprite.SetMeta(IdleTweenMeta, tween);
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
        if (!sprite.HasMeta(BasePosMeta))
        {
            sprite.SetMeta(BasePosMeta, sprite.Position);
            sprite.SetMeta(BaseScaleMeta, sprite.Scale);
        }

        Vector2 basePos = sprite.GetMeta(BasePosMeta).AsVector2();
        Vector2 baseScale = sprite.GetMeta(BaseScaleMeta).AsVector2();

        switch (trigger)
        {
            case "Attack":
            {
                Tween t = sprite.CreateTween();
                t.TweenProperty(sprite, "position", basePos + new Vector2(46f, -8f), 0.11)
                    .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                t.Parallel().TweenProperty(sprite, "rotation_degrees", 6f, 0.11);
                t.TweenProperty(sprite, "position", basePos, 0.22)
                    .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
                t.Parallel().TweenProperty(sprite, "rotation_degrees", 0f, 0.22);
                break;
            }
            case "Cast":
            case "PowerUp":
            {
                Tween t = sprite.CreateTween();
                t.TweenProperty(sprite, "scale", baseScale * 1.07f, 0.12)
                    .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                t.Parallel().TweenProperty(sprite, "modulate", new Color(1.25f, 1.18f, 0.95f, 1f), 0.12);
                t.TweenProperty(sprite, "scale", baseScale, 0.22)
                    .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
                t.Parallel().TweenProperty(sprite, "modulate", Colors.White, 0.22);
                break;
            }
            case "Hit":
            {
                Tween t = sprite.CreateTween();
                t.TweenProperty(sprite, "position", basePos + new Vector2(-24f, 0f), 0.07);
                t.Parallel().TweenProperty(sprite, "modulate", new Color(1.3f, 0.6f, 0.6f, 1f), 0.07);
                t.TweenProperty(sprite, "position", basePos, 0.18)
                    .SetTrans(Tween.TransitionType.Elastic).SetEase(Tween.EaseType.Out);
                t.Parallel().TweenProperty(sprite, "modulate", Colors.White, 0.18);
                break;
            }
            case "Dead":
            {
                Tween t = sprite.CreateTween();
                t.TweenProperty(sprite, "rotation_degrees", -75f, 0.35)
                    .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
                t.Parallel().TweenProperty(sprite, "position", basePos + new Vector2(-30f, 70f), 0.35);
                t.Parallel().TweenProperty(sprite, "modulate", new Color(0.55f, 0.55f, 0.55f, 0.7f), 0.35);
                break;
            }
            case "Revive":
            case "Idle":
            {
                sprite.Position = basePos;
                sprite.RotationDegrees = 0f;
                sprite.Scale = baseScale;
                sprite.Modulate = Colors.White;
                break;
            }
        }
    }
}
