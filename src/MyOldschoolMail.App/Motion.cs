using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace MyOldschoolMail.App;

/// <summary>Die Bewegungen am Spieltisch. Jedes Element steht schon an seinem Ziel, die Bewegung verschiebt nur die Anzeige.</summary>
public static class Motion
{
    public const int Normal = 380;

    /// <summary>Kommt von einem anderen Platz geflogen.</summary>
    public static void FlyIn(FrameworkElement e, Vector from, double scale, int delay)
    {
        // Bis die Pause um ist, gelten die Anfangswerte, sonst läge die Karte kurz schon am Ziel.
        var (size, move) = Transforms(e, scale, from);
        Run(size, ScaleTransform.ScaleXProperty, 1, delay);
        Run(size, ScaleTransform.ScaleYProperty, 1, delay);
        Run(move, TranslateTransform.XProperty, 0, delay);
        Run(move, TranslateTransform.YProperty, 0, delay);
    }

    /// <summary>Fliegt weg und wird unsichtbar.</summary>
    public static void FlyOut(FrameworkElement e, Vector to, double scale, int delay = 0)
    {
        var (size, move) = Transforms(e, 1, default);
        Run(size, ScaleTransform.ScaleXProperty, scale, delay);
        Run(size, ScaleTransform.ScaleYProperty, scale, delay);
        Run(move, TranslateTransform.XProperty, to.X, delay);
        Run(move, TranslateTransform.YProperty, to.Y, delay);
        e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, Time(80)) { BeginTime = Time(delay + Normal - 80) });
    }

    /// <summary>Bleibt bis dahin unsichtbar.</summary>
    public static void Appear(FrameworkElement e, int delay)
    {
        e.Opacity = 0;
        e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, Time(100)) { BeginTime = Time(delay) });
    }

    /// <summary>Dreht eine Karte auf oder zu.</summary>
    public static void Turn(CardFace card, bool up, int delay)
    {
        card.FaceUp = up ? 0 : 1;
        card.BeginAnimation(CardFace.FaceUpProperty, new DoubleAnimation(up ? 1 : 0, Time(Normal)) { BeginTime = Time(delay) });
    }

    /// <summary>Springt auf, z. B. eine Sprechblase.</summary>
    public static void Pop(FrameworkElement e)
    {
        var (size, _) = Transforms(e, 0.4, default);
        var ease = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 };
        Run(size, ScaleTransform.ScaleXProperty, 1, 0, ease);
        Run(size, ScaleTransform.ScaleYProperty, 1, 0, ease);
    }

    /// <summary>Hüpft zweimal vor Freude.</summary>
    public static void Hop(FrameworkElement e)
    {
        var (_, move) = Transforms(e, 1, default);
        move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-9, Time(170))
            { AutoReverse = true, RepeatBehavior = new(2), EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
    }

    /// <summary>Leuchtet eine Weile auf und ab. Nicht endlos, damit ein offenes Spiel den Computer nicht beschäftigt.</summary>
    public static void Glow(UIElement e) => e.BeginAnimation(UIElement.OpacityProperty,
        new DoubleAnimation(1, 0.25, Time(700)) { AutoReverse = true, RepeatBehavior = new(12), FillBehavior = FillBehavior.Stop });

    /// <summary>Steigt groß auf und verschwindet, z. B. „40“.</summary>
    public static void Rise(FrameworkElement e, Action done)
    {
        var (size, move) = Transforms(e, 0.3, default);
        var ease = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.6 };
        Run(size, ScaleTransform.ScaleXProperty, 1, 0, ease);
        Run(size, ScaleTransform.ScaleYProperty, 1, 0, ease);
        move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-40, Time(1700)));
        Last(e, UIElement.OpacityProperty, new DoubleAnimation(0, Time(500)) { BeginTime = Time(1200) }, done);
    }

    /// <summary>Fällt taumelnd vom Himmel.</summary>
    public static void Fall(FrameworkElement e, double height, double turn, int delay, int duration, Action done)
    {
        var (spin, move) = (new RotateTransform(turn / 5), new TranslateTransform());
        e.RenderTransformOrigin = new(0.5, 0.5);
        e.RenderTransform = new TransformGroup { Children = { spin, move } };
        Appear(e, delay);
        spin.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(turn, Time(duration)) { BeginTime = Time(delay) });
        Last(move, TranslateTransform.YProperty, new DoubleAnimation(height, Time(duration)) { BeginTime = Time(delay), EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } }, done);
    }

    private static TimeSpan Time(int ms) => TimeSpan.FromMilliseconds(ms);

    private static (ScaleTransform Size, TranslateTransform Move) Transforms(FrameworkElement e, double scale, Vector at)
    {
        var (size, move) = (new ScaleTransform(scale, scale), new TranslateTransform(at.X, at.Y));
        e.RenderTransformOrigin = new(0.5, 0.5);
        e.RenderTransform = new TransformGroup { Children = { size, move } };
        return (size, move);
    }

    private static void Run(Animatable target, DependencyProperty property, double to, int delay, IEasingFunction? ease = null) => target.BeginAnimation(property,
        new DoubleAnimation(to, Time(Normal)) { BeginTime = Time(delay), EasingFunction = ease ?? new CubicEase { EasingMode = EasingMode.EaseOut } });

    private static void Last(IAnimatable target, DependencyProperty property, DoubleAnimation animation, Action done)
    {
        animation.Completed += (_, _) => done();
        target.BeginAnimation(property, animation);
    }
}
