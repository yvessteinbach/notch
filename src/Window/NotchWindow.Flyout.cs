using Avalonia;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace Notch;

internal sealed partial class NotchWindow
{
    Page _basePage;
    bool CardOpen => _open && _page is Page.Chat or Page.Settings;
    double InputHeight => CardOpen ? FlyoutCard.Margin.Top + FlyoutCard.Height : _h.Value;
    readonly ScaleTransform _cardScale = new();
    double _reveal;

    void OnCloseCard(object? sender, RoutedEventArgs e) => Select(VisibleTab(_basePage));

    void UpdateCard()
    {
        var show = CardOpen;
        if (show)
        {
            var top = Cutout.Height + Full.Height + 10;
            var screen = Screens.Primary;
            var available = screen == null ? Height : screen.Bounds.Height / screen.Scaling;
            FlyoutCard.Margin = new(0, top, 0, 0);
            FlyoutCard.Height = Math.Clamp(available - top - 16, 200, HeightOf(_page!.Value));
            FlyoutCard.IsVisible = true;
            FlyoutCard.RenderTransform = _cardScale;
            FlyoutTitle.Text = _page == Page.Settings ? T("Settings") : Chat.Name;
            UsageText.IsVisible = _page == Page.Chat;
            RetryUsage.IsVisible = _page == Page.Chat && Chat.LimitsFailed;
            if (_page == Page.Chat)
                RefreshUsage();
        }
        UpdateInputArea(_animating);
        if (Equals(FlyoutCard.Tag, show))
            return;
        FlyoutCard.Tag = show;
        FlyoutCard.IsHitTestVisible = show;
        // Grow from a short capsule at the top edge. Keep the content laid out at its final size.
        Anim.Run(
            this,
            FlyoutCard,
            "reveal",
            _reveal,
            show ? 1 : 0,
            show ? 420 : 160,
            v =>
            {
                _reveal = v;
                var t = Math.Clamp(v, 0, 1);
                _cardScale.ScaleX = 0.52 + 0.48 * v;
                _cardScale.ScaleY = 0.14 + 0.86 * v;
                FlyoutCard.CornerRadius = new(28 + 60 * (1 - t));
                FlyoutCard.Opacity = Math.Min(1, t * 2);
                CardContent.Opacity = Math.Clamp((t - 0.70) / 0.30, 0, 1);
            },
            ease: show ? Settle : Anim.EaseOut,
            done: () =>
            {
                FlyoutCard.IsVisible = show;
                UpdateInputArea(_animating);
            }
        );

        static double Settle(double t) => t == 1 ? 1 : 1 - Math.Exp(-7 * t) * (Math.Cos(6 * t) + 7.0 / 6 * Math.Sin(6 * t));
    }

    async void OnRetryUsage(object? sender, RoutedEventArgs e)
    {
        RetryUsage.IsEnabled = false;
        await Chat.RefreshLimits(TimeSpan.Zero);
        RetryUsage.IsEnabled = true;
    }

    void RefreshUsage()
    {
        FlyoutTitle.Text = Chat.Name;
        RetryUsage.IsVisible = Chat.LimitsFailed;
        UsageText.Text =
            Chat.Limits is { } limits ? $"{T("5 hr")}  {Used(limits.Session)}     ·     {T("Week")}  {Used(limits.Week)}"
            : Chat.LimitsFailed ? T("The limits cannot be read right now.")
            : T("Reading the limits …");

        static string Used(Limit? limit) => limit is { } l ? Percent(l.Now * 100) : "–";
    }
}
