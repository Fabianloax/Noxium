using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Noxium;

/// <summary>
/// Small, fast micro-motion helpers for the native chrome. Only opacity and render transforms are
/// animated (never layout), every animation stops at its base value so it is interruptible, and all
/// helpers are a no-op when Settings.ReduceMotion is on. Kept deliberately quiet: the chrome should
/// feel instant, with motion only where something appears, opens or confirms an action.
/// </summary>
public static class Motion
{
    public static bool On
    {
        get
        {
            try { return App.Store == null || !App.Store.Settings.ReduceMotion; }
            catch { return true; }
        }
    }

    static Duration Ms(double ms) => new(TimeSpan.FromMilliseconds(Math.Max(1, ms)));
    static IEasingFunction EaseOut => new QuinticEase { EasingMode = EasingMode.EaseOut };
    static IEasingFunction SoftOut => new CubicEase { EasingMode = EasingMode.EaseOut };

    static DoubleAnimation Fade(double from, double to, double ms, IEasingFunction? ease = null) =>
        new(from, to, Ms(ms))
        {
            EasingFunction = ease ?? EaseOut,
            FillBehavior = FillBehavior.Stop,
        };

    /// <summary>Fade in while sliding up (and optionally scaling up) into place.</summary>
    public static void Rise(FrameworkElement? el, double dy = 10, double scaleFrom = 1.0, double ms = 230)
    {
        if (el == null || !On) return;

        var slide = new TranslateTransform(0, 0);
        var scaled = Math.Abs(scaleFrom - 1.0) > 0.0001;
        if (scaled)
        {
            var scale = new ScaleTransform(scaleFrom, scaleFrom);
            var group = new TransformGroup();
            group.Children.Add(scale);
            group.Children.Add(slide);
            el.RenderTransformOrigin = new Point(0.5, 0.5);
            el.RenderTransform = group;

            scale.BeginAnimation(ScaleTransform.ScaleXProperty, Fade(scaleFrom, 1.0, ms));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, Fade(scaleFrom, 1.0, ms));
        }
        else
        {
            el.RenderTransform = slide;
        }

        el.Opacity = 1;
        el.BeginAnimation(UIElement.OpacityProperty, Fade(0, 1, ms));
        slide.BeginAnimation(TranslateTransform.YProperty, Fade(dy, 0, ms));
    }

    /// <summary>Fade in while sliding in from the right — for docked side panels.</summary>
    public static void SlideInFromRight(FrameworkElement? el, double dx = 22, double ms = 260)
    {
        if (el == null || !On) return;

        var slide = new TranslateTransform(0, 0);
        el.RenderTransform = slide;
        el.Opacity = 1;
        el.BeginAnimation(UIElement.OpacityProperty, Fade(0, 1, ms));
        slide.BeginAnimation(TranslateTransform.XProperty, Fade(dx, 0, ms));
    }

    /// <summary>Quick scale pop (1 → scale → 1) to confirm a toggle, like bookmarking or a blocked count.</summary>
    public static void Pop(FrameworkElement? el, double scale = 1.14, double ms = 260)
    {
        if (el == null || !On) return;

        var st = new ScaleTransform(1, 1);
        el.RenderTransformOrigin = new Point(0.5, 0.5);
        el.RenderTransform = st;

        var anim = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(scale, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms * 0.36)), new CubicEase { EasingMode = EasingMode.EaseOut }));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)), EaseOut));

        st.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
        st.BeginAnimation(ScaleTransform.ScaleYProperty, anim.Clone());
    }

    /// <summary>Gentle horizontal shake for rejected input (e.g. an invalid name or empty selection).</summary>
    public static void Shake(FrameworkElement? el, double dx = 7, double ms = 320)
    {
        if (el == null || !On) return;

        var slide = new TranslateTransform(0, 0);
        el.RenderTransform = slide;

        var anim = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        double step = ms / 6.0;
        double[] offsets = { dx, -dx, dx * 0.6, -dx * 0.6, dx * 0.25, 0 };
        for (int i = 0; i < offsets.Length; i++)
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(offsets[i], KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(step * (i + 1))), SoftOut));

        slide.BeginAnimation(TranslateTransform.XProperty, anim);
    }
}
