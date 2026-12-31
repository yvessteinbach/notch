using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Notch;

/// <summary>The card that explains what the pointer rests on. For widgets and files it hangs below the notch, so it never covers anything.</summary>
internal sealed partial class NotchWindow
{
    const double TipGap = 8;
    readonly DispatcherTimer _tipWait = new() { Interval = TimeSpan.FromMilliseconds(400) };
    Control? _tipTarget;
    object? _tipContent;
    Point _tipAt;
    bool _tipShown;
    long _tipHidden;

    void InitTip()
    {
        _tipWait.Tick += (_, _) => ShowTip();
        // After the control itself, because a link only knows then what the pointer is on.
        AddHandler(PointerMovedEvent, (_, e) => AimTip(e), RoutingStrategies.Bubble, true);
        AddHandler(PointerPressedEvent, (_, _) => HideTip(), RoutingStrategies.Tunnel, true);
        AddHandler(PointerWheelChangedEvent, (_, _) => HideTip(), RoutingStrategies.Tunnel, true);
        PointerExited += (_, _) => ForgetTip();
    }

    void AimTip(PointerEventArgs e)
    {
        _tipAt = e.GetPosition(this);
        var target =
            _editing || e.Properties.IsLeftButtonPressed
                ? null
                : (e.Source as Visual)?.GetSelfAndVisualAncestors().OfType<Control>().FirstOrDefault(c => Tip.GetContent(c) != null);
        var content = target == null ? null : Tip.GetContent(target);
        if (target == _tipTarget && Equals(content, _tipContent))
            return;
        // On the way from one widget to the next there is no need to wait again.
        var warm = _tipShown || Environment.TickCount64 - _tipHidden < 300;
        HideTip();
        (_tipTarget, _tipContent) = (target, content);
        if (content == null)
            return;
        if (warm)
            ShowTip();
        else
            _tipWait.Start();
    }

    /// <summary>Stays away until the pointer moves to something else.</summary>
    void HideTip()
    {
        _tipWait.Stop();
        if (!_tipShown)
            return;
        _tipShown = false;
        _tipHidden = Environment.TickCount64;
        Anim.Run(
            this,
            TipCard,
            "fade",
            TipCard.Opacity,
            0,
            90,
            v => TipCard.Opacity = v,
            ease: x => x,
            done: () =>
            {
                TipCard.IsVisible = false;
                UpdateInputArea(_animating);
            }
        );
    }

    void ForgetTip()
    {
        HideTip();
        (_tipTarget, _tipContent) = (null, null);
    }

    internal void ShowTip()
    {
        _tipWait.Stop();
        if (!_open || _tipTarget is not { IsEffectivelyVisible: true } target || !target.IsAttachedToVisualTree() || !FillTip())
            return;
        // Visible first, because anything invisible measures as empty.
        _tipShown = TipCard.IsVisible = true;
        PlaceTip(target);
        UpdateInputArea(_animating);
        Anim.Run(
            this,
            TipCard,
            "fade",
            TipCard.Opacity,
            1,
            140,
            v =>
            {
                TipCard.Opacity = v;
                TipCard.RenderTransform = new TranslateTransform(0, (v - 1) * 4);
            }
        );
    }

    /// <summary>What is shown has changed while the pointer rests on it.</summary>
    void RefreshTip(Control target)
    {
        if (!_tipShown || target != _tipTarget || !FillTip())
            return;
        PlaceTip(target);
        UpdateInputArea(_animating);
    }

    bool FillTip()
    {
        var content = _tipContent is Func<object?> ask ? ask() : _tipContent;
        TipCard.Child = content switch
        {
            Control c => c,
            string { Length: > 0 } text => new TextBlock
            {
                Text = text,
                FontSize = 12,
                MaxWidth = 340,
                TextWrapping = TextWrapping.Wrap,
            },
            _ => null,
        };
        var card = content is Control;
        TipCard.Padding = card ? new(16, 13, 16, 15) : new(12, 6, 12, 7);
        TipCard.CornerRadius = new(card ? 18 : 14);
        return TipCard.Child != null;
    }

    void PlaceTip(Control target)
    {
        TipCard.Measure(Size.Infinity);
        var (w, h) = (TipCard.DesiredSize.Width, TipCard.DesiredSize.Height);
        // A link is only a part of its text, so there the pointer counts.
        var at =
            target is RichText
                ? new Rect(_tipAt.X, _tipAt.Y - 8, 0, 20)
                : new Rect(target.TranslatePoint(default, this) ?? default, target.Bounds.Size);
        var edge = _h.Target;
        // Close to the lower edge the card would hang half in, half out.
        var below = WidgetGrid.IsVisualAncestorOf(target) || ShelfList.IsVisualAncestorOf(target) || edge - at.Bottom < 44;
        var y = below ? edge + TipGap : at.Bottom + 6;
        if (y + h > Height)
            y = at.Top - 6 - h;
        // Flush with the notch at most, and never beyond the window.
        var side = Math.Max(TipGap, (Width - Math.Max(_w.Target, w)) / 2);
        Canvas.SetLeft(TipCard, Math.Round(Math.Clamp(at.Center.X - w / 2, side, Math.Max(side, Width - w - side))));
        Canvas.SetTop(TipCard, Math.Round(Math.Max(0, y)));
    }

    /// <summary>Part of the window the card covers. Windows cuts off everything outside the input area.</summary>
    Rect? TipArea =>
        TipCard.IsVisible
            ? new Rect(Canvas.GetLeft(TipCard), Canvas.GetTop(TipCard), TipCard.DesiredSize.Width, TipCard.DesiredSize.Height).Inflate(1)
            : null;

    // ---------- Claude and ChatGPT ----------

    /// <summary>Status, both limits with the time they reset, and what is running right now.</summary>
    Control AgentCard(AgentChat chat)
    {
        const int most = 4;
        var (status, color) = StatusOf(chat, true);
        var list = new StackPanel { Width = 224, Children = { Line(chat.Name, status, color, true) } };
        if (chat.Limits is { } limits)
        {
            foreach (var (name, limit) in new[] { (T("5 hours"), limits.Session), (T("Week"), limits.Week) })
            {
                if (limit is not { } l)
                    continue;
                var (row, set) = LimitBar(ResetText(l, true) is { } until ? $"{name}  ·  {until}" : name, false, 2);
                set(l);
                row.Margin = new(0, 11, 0, 0);
                list.Children.Add(row);
            }
        }
        else
            list.Children.Add(
                new TextBlock
                {
                    Text =
                        !chat.Installed ? chat.Missing
                        : chat.LimitsFailed ? T("The limits cannot be read right now.")
                        : T("Reading the limits …"),
                    FontSize = 12,
                    Foreground = Res("Muted"),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new(0, 6, 0, 0),
                }
            );
        var runs = chat.Runs.Where(r => r.State != RunState.Idle).OrderByDescending(r => r.State).ToList();
        if (runs.Count > 0)
            list.Children.Add(
                new Border
                {
                    Height = 1,
                    Background = Res("Hover"),
                    Margin = new(0, 14, 0, 3),
                }
            );
        foreach (var r in runs.Take(most))
        {
            var waiting = r.State == RunState.Waiting;
            var line = Line(r.Name, waiting ? T("Waiting") : T("Working"), waiting ? Res("Brand") : Green, false);
            line.Margin = new(0, 8, 0, 0);
            list.Children.Add(line);
        }
        if (runs.Count > most)
            list.Children.Add(
                new TextBlock
                {
                    Text = T("{0} more", runs.Count - most),
                    FontSize = 12,
                    Foreground = Res("Muted"),
                    Margin = new(0, 8, 0, 0),
                }
            );
        return list;

        Grid Line(string name, string state, IBrush? dot, bool head)
        {
            var right = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children =
                {
                    new Border
                    {
                        Width = 7,
                        Height = 7,
                        CornerRadius = new(3.5),
                        Background = dot,
                        IsVisible = dot != null,
                        VerticalAlignment = VerticalAlignment.Center,
                    },
                    new TextBlock
                    {
                        Text = state,
                        FontSize = 12,
                        Foreground = Res("Muted"),
                        VerticalAlignment = VerticalAlignment.Center,
                    },
                },
            };
            Grid.SetColumn(right, 1);
            return new()
            {
                ColumnDefinitions = new("*,Auto"),
                ColumnSpacing = 12,
                Children =
                {
                    new TextBlock
                    {
                        Text = name,
                        FontSize = head ? 13 : 12,
                        FontWeight = head ? FontWeight.SemiBold : FontWeight.Normal,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        VerticalAlignment = VerticalAlignment.Center,
                    },
                    right,
                },
            };
        }
    }
}
