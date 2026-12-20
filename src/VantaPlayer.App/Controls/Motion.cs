using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using VantaPlayer.Core.Models;

namespace VantaPlayer.Desktop.Controls;

/// <summary>Small fade/slide helpers. Respects the "interface animations" setting.</summary>
public static class Motion
{
    public static AnimationLevel Level { get; set; } = AnimationLevel.Full;

    private sealed class Transition { public int Generation; }
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<UIElement,Transition> States = new();
    private static bool Disabled => Level == AnimationLevel.Off || !SystemParameters.ClientAreaAnimation;
    private static Duration D(int ms) => Level switch
    {
        AnimationLevel.Off => new Duration(TimeSpan.Zero),
        AnimationLevel.Reduced => new Duration(TimeSpan.FromMilliseconds(ms * 0.5)),
        _ => new Duration(TimeSpan.FromMilliseconds(ms))
    };

    private static TranslateTransform EnsureTranslate(UIElement e)
    {
        if (e.RenderTransform is TranslateTransform t && !t.IsFrozen) return t;
        var nt = new TranslateTransform();
        e.RenderTransform = nt;
        return nt;
    }

    /// <summary>Makes the element visible with a fade (and a small upward slide).</summary>
    public static void Show(FrameworkElement e, int ms = 180, double slide = 8)
    {
        States.GetOrCreateValue(e).Generation++;
        bool reversing = e.Visibility == Visibility.Visible && e.HasAnimatedProperties;
        double from = reversing ? e.Opacity : 0;
        // Preserve a category's binding. The view model owns section visibility.
        if (!System.Windows.Data.BindingOperations.IsDataBound(e, UIElement.VisibilityProperty))
            e.SetCurrentValue(UIElement.VisibilityProperty, Visibility.Visible);
        e.BeginAnimation(UIElement.OpacityProperty, null);
        var t = EnsureTranslate(e);
        if (reversing) slide = t.Y;
        t.BeginAnimation(TranslateTransform.YProperty, null);

        if (Disabled)
        {
            e.Opacity = 1;
            t.Y = 0;
            return;
        }
        e.Opacity = 1;
        t.Y = Level == AnimationLevel.Reduced ? 0 : slide;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(from, 1, D(ms)) { EasingFunction = ease });
        if (Level == AnimationLevel.Full)
            t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(slide, 0, D(ms)) { EasingFunction = ease });
    }

    /// <summary>Fades the element out and then collapses it.</summary>
    public static void Hide(FrameworkElement e, int ms = 140)
    {
        if (e.Visibility != Visibility.Visible) return;
        int token = ++States.GetOrCreateValue(e).Generation;
        double from = e.Opacity;
        e.BeginAnimation(UIElement.OpacityProperty, null);
        if (Disabled)
        {
            e.Visibility = Visibility.Collapsed;
            e.Opacity = 1;
            return;
        }
        var anim = new DoubleAnimation(from, 0, D(ms));
        anim.Completed += (_, _) =>
        {
            if (token != States.GetOrCreateValue(e).Generation) return;
            e.BeginAnimation(UIElement.OpacityProperty, null);
            e.Visibility = Visibility.Collapsed;
            e.Opacity = 1;
        };
        e.BeginAnimation(UIElement.OpacityProperty, anim);
    }

    /// <summary>Fade the opacity only (no visibility change). Used for the auto-hiding player controls.</summary>
    public static void FadeTo(UIElement e, double to, int ms = 180)
    {
        double from = e.Opacity;
        e.BeginAnimation(UIElement.OpacityProperty, null);
        if (Disabled)
        {
            e.Opacity = to;
            return;
        }
        e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(from, to, D(ms)) { FillBehavior = FillBehavior.HoldEnd });
    }

    /// <summary>Entrance animation for a freshly loaded screen.</summary>
    public static void EnterScreen(FrameworkElement e) => Show(e, 155, 5);
}
