using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Core.Launcher;

/// <summary>
/// The question and the tour on screen: him, his card with the buttons, and for the tour everything else dimmed but what he
/// is showing. The question dims and blocks nothing.
/// </summary>
internal sealed class TourView : Canvas
{
    private readonly AppActivity _activity;
    private readonly WelcomeFlow _flow;
    private readonly Func<string, Rect?> _find;
    private readonly Func<Rect?> _home;
    private readonly bool _corey;
    private readonly Ticker _ticker;
    private readonly Dim _dim = new();
    private readonly SpriteView _body = new(TourPlan.Scale) { IsHitTestVisible = false };
    private readonly Border _card = new() { Width = 318, Padding = new Thickness(16, 13, 10, 10), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1) };
    private readonly TextBlock _text = new() { FontSize = 15, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 6, 12), LineHeight = 21 };
    private readonly TextBlock _count = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _skip = new() { Content = "Skip" };
    private readonly Button _back = new() { Content = "Back" };
    private readonly Button _next = new() { MinWidth = 72 };
    private Point? _feet;
    private Point _from, _to;
    private double _walked, _walk;
    private double _now, _since;
    private bool _placed;

    /// <param name="find">The place of a <c>Spot.Tour</c> in the window, or null when it isn't on screen.</param>
    /// <param name="home">His place on Home, where he asks.</param>
    public TourView(WelcomeFlow flow, AppActivity activity, bool corey, IReadOnlyList<string> outfit, Func<string, Rect?> find, Func<Rect?> home)
    {
        (_flow, _activity, _corey, _find, _home) = (flow, activity, corey, find, home);
        _body.Visibility = corey ? Visibility.Visible : Visibility.Hidden;
        _body.Wear(outfit, 0);
        _count.SetResourceReference(StyleProperty, "Subtle");
        _skip.SetResourceReference(StyleProperty, "GhostButton");
        _next.SetResourceReference(StyleProperty, "PrimaryButton");
        _card.SetResourceReference(Border.BackgroundProperty, "PopupBrush");
        _card.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        AutomationProperties.SetLiveSetting(_text, AutomationLiveSetting.Polite);
        // The card also works where the window is otherwise dragged.
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(_card, true);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var button in new[] { _skip, _back, _next })
        {
            button.Margin = new Thickness(6, 0, 0, 0);
            buttons.Children.Add(button);
        }

        _skip.Click += (_, _) => _flow.Skip();
        _back.Click += (_, _) => _flow.Back();
        _next.Click += (_, _) => Forward();
        var row = new DockPanel { Children = { _count, buttons } };
        _card.Child = new StackPanel { Children = { _text, row } };
        KeyboardNavigation.SetTabNavigation(_card, KeyboardNavigationMode.Cycle);
        FocusManager.SetIsFocusScope(this, true);

        foreach (var layer in new UIElement[] { _dim, _body, _card })
        {
            Children.Add(layer);
        }

        _ticker = new Ticker(Tick);
        SizeChanged += (_, _) => Arrange(moving: false);
    }

    /// <summary>Where he stands or is going.</summary>
    public Point Feet => _to;

    public void Start()
    {
        _activity.Changed += Follow;
        Follow();
    }

    public void Stop()
    {
        _activity.Changed -= Follow;
        _ticker.Running = false;
    }

    /// <summary>The flow moved on: other words, and he goes there.</summary>
    public void Refresh()
    {
        var asking = _flow.Step == WelcomeStep.Question;
        _dim.Visibility = asking ? Visibility.Collapsed : Visibility.Visible;
        _text.Text = asking ? "Want a quick tour?" : TourPlan.Stops[_flow.Index].Text;
        _count.Text = asking ? "" : $"{_flow.Index + 1} of {TourPlan.Stops.Count}";
        _next.Content = asking ? "Yes" : _flow.Last ? "Done" : "Next";
        _back.Visibility = asking ? Visibility.Collapsed : Visibility.Visible;
        _back.IsEnabled = _flow.Index > 0;
        _skip.Visibility = !asking && _flow.Last ? Visibility.Collapsed : Visibility.Visible;
        _card.Width = asking ? 236 : 318;
        Arrange(moving: true);
        if (!asking)
        {
            _next.Focus();
        }
    }

    public void OnKey(KeyEventArgs e)
    {
        if (_flow.Step != WelcomeStep.Tour && !_card.IsKeyboardFocusWithin)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Escape:
                _flow.Skip();
                break;
            case Key.Right or Key.Down when _flow.Step == WelcomeStep.Tour:
                _flow.Next();
                break;
            case Key.Left or Key.Up when _flow.Step == WelcomeStep.Tour:
                _flow.Back();
                break;
            // Enter goes on even when a click beside the card took the focus away.
            case Key.Enter when !_card.IsKeyboardFocusWithin:
                _flow.Next();
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void Forward()
    {
        if (_flow.Step == WelcomeStep.Question)
        {
            _flow.Answer(true);
        }
        else
        {
            _flow.Next();
        }
    }

    private void Arrange(bool moving)
    {
        if (ActualWidth < 1 || ActualHeight < 1)
        {
            return;
        }

        var window = new Size(ActualWidth, ActualHeight);
        (_dim.Width, _dim.Height) = (window.Width, window.Height);

        _card.Measure(new Size(_card.Width, double.PositiveInfinity));
        var card = new Size(_card.Width, _card.DesiredSize.Height);
        TourPlace place;
        var stop = TourPlan.Stops[_flow.Index];
        if (_flow.Step == WelcomeStep.Question)
        {
            place = _home() is { } spot ? Asking(spot, card) : Middle(card, window);
        }
        else
        {
            place = _find(stop.Stand) is { } target ? TourPlan.Place(target, card, window) : Middle(card, window);
            _dim.Show([.. stop.Show.Select(_find).OfType<Rect>()]);
        }

        SetLeft(_card, Math.Round(place.Card.X));
        SetTop(_card, Math.Round(place.Card.Y));
        Go(new Point(Math.Round(place.Feet.X), Math.Round(place.Feet.Y)), moving && _activity.Animate);
    }

    private static TourPlace Asking(Rect spot, Size card)
    {
        var feet = new Point(spot.Left + spot.Width / 2, spot.Top);
        // Over his head: beside him is the build's name.
        return new(feet, new Point(feet.X - card.Width / 2, feet.Y - TourPlan.Headroom + 18 - card.Height));
    }

    private static TourPlace Middle(Size card, Size window)
    {
        var corner = new Point((window.Width - card.Width) / 2, (window.Height - card.Height) / 2);
        return new(corner + new Vector(52, 0), corner);
    }

    private void Go(Point feet, bool moving)
    {
        if (moving && _feet is { } from && from != feet)
        {
            (_from, _to, _walked, _walk, _placed) = (from, feet, 0, TourPlan.Walk(from, feet), false);
            Play(TourPlan.On(from, feet, 0).Anim);
        }
        else
        {
            var first = _feet is null;
            (_feet, _to, _placed) = (feet, feet, true);
            if (first || !moving)
            {
                Play(first && moving ? "wave" : "idle");
            }
        }

        _body.MoveTo(_feet!.Value);
    }

    /// <summary>One step of his clock.</summary>
    internal void Tick(double step)
    {
        _now += step;
        if (!_placed)
        {
            _walked += step;
            var part = Math.Min(1, _walked / _walk);
            var (feet, anim) = TourPlan.On(_from, _to, part);
            _feet = feet;
            _body.MoveTo(feet);
            if (part >= 1)
            {
                _placed = true;
                Play(anim == "run" ? Shows() : "land");
            }
            else if (anim != _body.Animation && !(anim == "jump" && _body.Animation == "fall"))
            {
                Play(anim);
            }
        }

        _body.Update(_now);
        if (_placed && _body.Animation == "wave" && _flow.Step == WelcomeStep.Tour)
        {
            // Landing leads into a wave by itself; here he shows something instead.
            Play(Shows());
        }
        else if (_placed && _body.Animation is "talk" or "point_left" && _now - _since > 2400)
        {
            Play("idle");
        }
    }

    /// <summary>What he does when he gets there: points at the menu entry left of him, or tells.</summary>
    private string Shows() => _flow.Step == WelcomeStep.Tour && _feet is { } feet && _find(TourPlan.Stops[_flow.Index].Stand) is { } target && target.Right < feet.X ? "point_left" : "talk";

    private void Play(string anim)
    {
        _since = _now;
        _body.Play(anim, _now, again: true);
    }

    private void Follow()
    {
        _ticker.Running = _corey && _activity.Animate;
        if (!_ticker.Running && !_placed && _flow.Step != WelcomeStep.Nothing)
        {
            Go(_to, moving: false);
        }
    }

    /// <summary>The dark over everything but the holes. It takes the clicks, except on the window's own buttons.</summary>
    private sealed class Dim : FrameworkElement
    {
        private const double CaptionButtons = 150;

        private static readonly Brush Dark = Frozen(new SolidColorBrush(Color.FromArgb(0xB4, 0x08, 0x03, 0x10)));
        private static readonly Pen Edge = Frozen(new Pen(Frozen(new SolidColorBrush(Color.FromRgb(0, 174, 239))), 2));

        private IReadOnlyList<Rect> _holes = [];

        public void Show(IReadOnlyList<Rect> holes)
        {
            _holes = [.. holes.Select(hole => Rect.Inflate(hole, 4, 4))];
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawing)
        {
            Geometry shape = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight));
            foreach (var hole in _holes)
            {
                shape = new CombinedGeometry(GeometryCombineMode.Exclude, shape, new RectangleGeometry(hole, 8, 8));
            }

            drawing.DrawGeometry(Dark, null, shape);
            foreach (var hole in _holes)
            {
                drawing.DrawRoundedRectangle(null, Edge, hole, 8, 8);
            }
        }

        protected override HitTestResult? HitTestCore(PointHitTestParameters at) =>
            at.HitPoint.X > ActualWidth - CaptionButtons && at.HitPoint.Y < 48 ? null : new PointHitTestResult(this, at.HitPoint);

        private static T Frozen<T>(T value) where T : Freezable
        {
            value.Freeze();
            return value;
        }
    }
}
