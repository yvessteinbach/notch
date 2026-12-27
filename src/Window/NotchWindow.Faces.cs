using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Notch;

/// <summary>Contents of the widgets. The larger the tile, the more it shows.</summary>
internal sealed partial class NotchWindow
{
    /// <summary>Contents for w x h tiles. Whatever changes over time registers itself in <paramref name="faces"/>.</summary>
    Control Face(string id, Dictionary<string, Action> faces, int w, int h)
    {
        var face = id switch
        {
            "claude" or "chatgpt" => AgentFace(id, faces, w, h),
            "volume" => VolumeFace(faces, w, h),
            "date" => DateFace(faces, w, h),
            "focus" => FocusFace(faces, w, h),
            "battery" => BatteryFace(faces, w, h),
            "system" => SystemFace(faces, w, h),
            _ => AppFace(id, w, h),
        };
        face.IsHitTestVisible = false;
        return face;
    }

    /// <summary>Logo, status and limits. The small ring shows the 5-hour window, from two tiles up both bars are visible.</summary>
    Control AgentFace(string id, Dictionary<string, Action> faces, int w, int h)
    {
        var small = w == 1 && h == 1;
        var chat = Chats.First(c => c.Id == id);
        var ring = NewRing(1, 1);
        var dot = new Border
        {
            Width = 12,
            Height = 12,
            CornerRadius = new(6),
            BorderThickness = new(2),
            BorderBrush = Res("Raised"),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new(0, 0, -3, -3),
        };
        var logo = small ? Layer(ring, Logo(id, 24)) : Layer(Logo(id, h == 1 ? 30 : 32));
        logo.Children.Add(dot);
        if (small)
            dot.Margin = new(0, 0, 1, 1);
        var title = Caption(chat.Name);
        var state = Sub();
        // With two tiles there is only room for the bars next to the logo.
        var wide = w > 1 && h > 1;
        var (sessionRow, session) = LimitBar(T("5 hr"), wide);
        var (weekRow, week) = LimitBar(T("Week"), wide);
        weekRow.Margin = new(0, wide ? 10 : 6, 0, 0);
        faces[id] = () =>
        {
            var (text, color) = StatusOf(chat, w == 1);
            state.Text = text;
            dot.IsVisible = color != null;
            dot.Background = color;
            // When the week is almost used up, it matters more than the next few hours.
            var tight =
                chat.Limits is { Week: { Now: >= 0.9 } wk } && wk.Now > (chat.Limits.Session?.Now ?? 0)
                    ? chat.Limits.Week
                    : chat.Limits?.Session ?? chat.Limits?.Week;
            ring.Value = tight?.Now ?? 0;
            ring.Fill = LimitColor(ring.Value, id == "claude" ? Clay : Res("Ink"));
            session(chat.Limits?.Session);
            week(chat.Limits?.Week);
            if (faces == _faces && _tiles.TryGetValue(id, out var tile))
                ToolTip.SetTip(tile, AgentTip(chat, text));
        };
        if (small)
            return logo;
        var bars = Column(sessionRow, weekRow);
        if (h == 1)
        {
            if (w == 2)
                return Beside(logo, bars);
            bars.Width = 78;
            bars.HorizontalAlignment = HorizontalAlignment.Right;
            bars.Margin = new(0, 0, 14, 0);
            var text = Beside(logo, title, state);
            text.Margin = new(12, 0, 98, 0);
            return new Grid { Children = { text, bars } };
        }
        if (w == 1)
        {
            bars.Margin = new(10, 12, 10, 0);
            return Column(logo, Centered(state, 8), bars);
        }
        var head = Beside(logo, title, state);
        head.Margin = new(0);
        head.VerticalAlignment = VerticalAlignment.Top;
        bars.VerticalAlignment = VerticalAlignment.Bottom;
        return new Grid { Margin = new(14), Children = { head, bars } };
    }

    /// <summary>What matters right now, most urgent first. Without a colour there is no dot.</summary>
    (string Text, IBrush? Dot) StatusOf(AgentChat chat, bool brief)
    {
        int waiting = chat.Runs.Count(r => r.State == RunState.Waiting),
            busy = chat.Runs.Count(r => r.State == RunState.Busy);
        if (waiting > 0)
            return (waiting == 1 ? T("Waiting") : T("{0} waiting", waiting), Res("Amber"));
        if (chat.Unread)
            return (brief ? T("Reply") : T("New reply"), Res("Amber"));
        if (chat.Busy)
            return (brief ? T("Working") : chat.Status, Green);
        if (busy > 0)
            return (
                busy == 1
                    ? brief
                        ? T("Working")
                        : T("Working …")
                    : brief
                        ? T("{0} active", busy)
                        : T("{0} working", busy),
                Green
            );
        return (T("Ready"), null);
    }

    static string AgentTip(AgentChat chat, string status)
    {
        var lines = new List<string> { $"{chat.Name}  ·  {status}" };
        lines.AddRange(
            chat.Runs.Where(r => r.State != RunState.Idle)
                .Take(6)
                .Select(r => $"{(r.State == RunState.Waiting ? T("Waiting") : T("Working"))}: {Short(r.Name, 48)}")
        );
        if (chat.Limits is not { } l)
            lines.Add(T("Limits not known yet"));
        else
            foreach (var (name, limit) in new[] { (T("5 hours"), l.Session), (T("Week"), l.Week) })
                if (limit is { } x)
                    lines.Add(T("{0}: {1} used", name, Percent(x.Now * 100)) + (ResetText(x, true) is { } until ? $", {until}" : ""));
        return string.Join("\n", lines);
    }

    /// <summary>For another day, the weekday is enough on the tile.</summary>
    static string? ResetText(Limit l, bool exact = false) =>
        l.Resets is not { } at || at < DateTimeOffset.Now ? null
        : at.LocalDateTime.Date == DateTime.Today ? T("until {0}", at.LocalDateTime.ToString("HH:mm"))
        : T("until {0}", at.LocalDateTime.ToString(exact ? "dddd HH:mm" : "ddd", Lang.Culture));

    IBrush LimitColor(double used, IBrush normal) =>
        used >= 0.9 ? Red
        : used >= 0.75 ? Res("Amber")
        : normal;

    (Control Row, Action<Limit?> Set) LimitBar(string label, bool wide)
    {
        var (row, set, name, value, fill) = BarParts(label, wide ? 2 : 1, 1);
        return (
            row,
            limit =>
            {
                set(limit?.Now ?? 0);
                fill.Background = LimitColor(limit?.Now ?? 0, Res("Ink"));
                if (limit == null)
                    value.Text = "–";
                name.Text = wide && limit is { } l && ResetText(l) is { } until ? $"{label} {until}" : label;
            }
        );
    }

    Control DateFace(Dictionary<string, Action> faces, int w, int h)
    {
        var small = w == 1 && h == 1;
        var day = Text(small ? 11 : 12, FontWeight.SemiBold, "Amber");
        var number = Text(
            small ? 26
                : h == 1 ? 36
                : 44,
            FontWeight.SemiBold,
            "Ink"
        );
        number[!TextBlock.FontFamilyProperty] = this.GetResourceObservable("Display").ToBinding();
        number.Margin = new(0, small ? -4 : -6, 0, 0);
        var month = Sub();

        if (w == 1)
        {
            faces["date"] = () =>
            {
                var n = DateTime.Now;
                day.Text = n.ToString("dddd", Lang.Culture)[..(Lang.Code == "de" ? 2 : 3)].ToUpper(Lang.Culture);
                number.Text = n.Day.ToString();
                month.Text = n.ToString("MMMM", Lang.Culture);
            };
            return small ? Column(day, number) : Column(day, number, Centered(month, 0));
        }
        if (h == 1)
        {
            number.Margin = new(0, -3, 0, 0);
            day.HorizontalAlignment = HorizontalAlignment.Left;
            faces["date"] = () =>
            {
                var n = DateTime.Now;
                day.Text = n.ToString(w == 2 ? "ddd" : "dddd", Lang.Culture).TrimEnd('.');
                number.Text = n.Day.ToString();
                month.Text =
                    w == 2
                        ? n.ToString("MMMM", Lang.Culture)
                        : $"{n.ToString("MMMM yyyy", Lang.Culture)}  ·  {T("Week {0}", System.Globalization.ISOWeek.GetWeekOfYear(n))}";
            };
            return Beside(number, day, month);
        }

        // A month calendar from 2x2, plus the large date with three columns.
        var calendar = new Grid
        {
            Width = 119,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        DateTime shown = default;
        faces["date"] = () =>
        {
            var n = DateTime.Now;
            if (n.Date == shown)
                return;
            shown = n.Date;
            day.Text = n.ToString("dddd", Lang.Culture);
            number.Text = n.Day.ToString();
            month.Text = n.ToString("MMMM", Lang.Culture);
            FillCalendar(calendar, shown);
        };
        if (w == 2)
            return calendar;
        day.FontSize = 10.5;
        var left = Column(day, number, Centered(month, 0));
        left.Width = 74;
        left.HorizontalAlignment = HorizontalAlignment.Left;
        left.Margin = new(4, 0, 0, 0);
        calendar.HorizontalAlignment = HorizontalAlignment.Right;
        calendar.Margin = new(0, 0, 8, 0);
        return new Grid { Children = { left, calendar } };
    }

    void FillCalendar(Grid grid, DateTime today)
    {
        const double cell = 17;
        grid.Children.Clear();
        grid.RowDefinitions.Clear();
        grid.ColumnDefinitions.Clear();
        var first = new DateTime(today.Year, today.Month, 1);
        var lead = ((int)first.DayOfWeek + 6) % 7;
        var days = DateTime.DaysInMonth(today.Year, today.Month);
        for (var c = 0; c < 7; c++)
            grid.ColumnDefinitions.Add(new() { Width = new(cell) });
        for (var r = 0; r <= (lead + days + 6) / 7; r++)
            grid.RowDefinitions.Add(new() { Height = new(cell) });
        for (var c = 0; c < 7; c++)
            Put(T("MTWTFSS")[c].ToString(), 0, c, "Faint");
        for (var d = 1; d <= days; d++)
        {
            int at = lead + d - 1,
                row = at / 7 + 1,
                col = at % 7;
            if (d == today.Day)
            {
                var dot = new Border
                {
                    Width = cell,
                    Height = cell,
                    CornerRadius = new(cell / 2),
                    Background = Res("Amber"),
                };
                Grid.SetRow(dot, row);
                Grid.SetColumn(dot, col);
                grid.Children.Add(dot);
            }
            Put(d.ToString(), row, col, col > 4 ? "Muted" : "Ink", d == today.Day);
        }

        void Put(string s, int row, int col, string brush, bool on = false)
        {
            var t = Text(9.5, on ? FontWeight.Bold : FontWeight.Normal, brush);
            t.Text = s;
            if (on)
                t.Foreground = Solid(0x1A, 0x12, 0x00);
            Grid.SetRow(t, row);
            Grid.SetColumn(t, col);
            grid.Children.Add(t);
        }
    }

    Control FocusFace(Dictionary<string, Action> faces, int w, int h)
    {
        var ring = NewRing(w, h);
        // Next to the ring there is room for the large time, otherwise it goes inside.
        var beside = w > 1 && h == 1;
        var time = beside ? Caption("", 19) : Text(w > 1 ? 25 : 11.5, FontWeight.SemiBold, "Ink");
        time.FontFeatures = Tabular;
        var icon = Glyph("", 13, "Ink");
        var title = Caption(T("Focus"), w > 1 ? 15 : 13);
        var state = Sub();
        faces["focus"] = () =>
        {
            time.Text = Timer.Text;
            time.Foreground = Res(
                Timer.Running ? "Amber"
                : Timer.Active ? "Muted"
                : "Ink"
            );
            ring.Value = Timer.Active ? Timer.Left / Timer.Total : 0;
            ring.Fill = Res(Timer.Running ? "Amber" : "Muted");
            icon.Code = Timer.Running ? "\uE769" : "\uE768";
            state.Text =
                Timer.Running ? T("until {0}", (DateTime.Now + Timer.Left).ToString("HH:mm"))
                : Timer.Active ? T("Paused")
                : T("Ready");
        };
        if (beside)
            return Beside(Layer(ring, icon), time, state);
        var dial = Layer(ring, time);
        if (w == 1)
            return h == 1 ? dial : Column(dial, Centered(title, 8), Centered(state, 0));
        return w == 2 ? dial : Beside(dial, title, state);
    }

    Control VolumeFace(Dictionary<string, Action> faces, int w, int h)
    {
        var ring = NewRing(w, h);
        var big = w > 1 && h > 1;
        var icon = Glyph("", big ? 26 : 16, "Ink");
        var percent = Caption("", w > 1 ? 19 : 13);
        percent.FontFeatures = Tabular;
        var device = Sub();
        faces["volume"] = () =>
        {
            ring.Value = Volume.Percent / 100.0;
            ring.Fill = Res(Volume.Muted ? "Faint" : "Ink");
            icon.Code = VolumeGlyph(Volume.Percent, Volume.Muted);
            icon.Foreground = Res(Volume.Muted ? "Muted" : "Ink");
            percent.Text = Volume.Muted ? T("Muted") : Percent(Volume.Percent);
            device.Text = Volume.Available ? Volume.Device : T("No device");
        };
        var dial = Layer(ring, icon);
        if (w == 1)
            return h == 1 ? dial : Column(dial, Centered(percent, 8), Centered(device, 0));
        return w == 2 && big ? dial : Beside(dial, percent, device);
    }

    Control BatteryFace(Dictionary<string, Action> faces, int w, int h)
    {
        var ring = NewRing(w, h);
        var big = w > 1 && h > 1;
        var percent = Text(big ? 30 : 14, FontWeight.SemiBold, "Ink");
        var bolt = Glyph("", big ? 14 : 9, "Muted");
        var title = Caption(T("Battery"), big ? 15 : 13);
        var state = Sub();
        faces["battery"] = () =>
        {
            var p = Os.Power;
            // A device without a battery is always plugged in.
            if (!p.Battery)
                p = new(false, 1, true, false, TimeSpan.Zero);
            var none = !p.Battery;
            var plugged = p.Plugged;
            ring.Value = none ? 1 : p.Level;
            ring.Fill =
                plugged ? Green
                : p.Level <= 0.2 ? Red
                : Res("Ink");
            percent.Text = none ? T("AC") : Math.Round(p.Level * 100).ToString();
            bolt.Code = plugged ? "\uE945" : "";
            bolt.IsVisible = plugged && !none;
            // The remaining time takes a while to settle and is zero until then.
            var left = p.Left;
            state.Text =
                plugged ? T("Plugged in")
                : left > TimeSpan.Zero ? T("{0} h left", $"{(int)left.TotalHours}:{left.Minutes:00}")
                : w == 1 ? T("Battery")
                : T("On battery");
        };
        var dial = Layer(ring, Column(percent, bolt));
        if (w == 1)
            return h == 1 ? dial : Column(dial, Centered(title, 8), Centered(state, 0));
        return w == 2 && h == 2 ? dial : Beside(dial, title, state);
    }

    Control SystemFace(Dictionary<string, Action> faces, int w, int h)
    {
        var (cpuRow, cpu) = Bar("CPU", w, h);
        var (ramRow, ram) = Bar("RAM", w, h);
        faces["system"] = () =>
        {
            cpu(_load.Cpu);
            ram(_load.Memory);
        };
        ramRow.Margin = new(0, h > 1 ? 14 : 6, 0, 0);
        var side = w > 1 || h > 1 ? 14 : 10;
        return new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new(side, 0, side, 0),
            Children = { cpuRow, ramRow },
        };
    }

    Control AppFace(string id, int w, int h)
    {
        var size = w > 1 && h > 1 ? 64 : 40;
        var icon = new Image { Width = size, Height = size };
        RenderOptions.SetBitmapInterpolationMode(icon, Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality);
        // A neutral icon stands in while, or if, the app has no picture.
        var none = Glyph("\uE74C", size * 0.6, "Muted");
        var picture = Layer(none, icon);
        if (Notch.Widgets.AppOf(id) is { } app)
            _ = Load(app);
        if (w == 1 && h == 1)
            return picture;
        var name = Caption(Notch.Widgets.NameOf(id));
        name.TextWrapping = TextWrapping.Wrap;
        name.MaxHeight = 36;
        if (h == 1)
            return Beside(picture, name);
        if (w == 1)
        {
            name.FontSize = 10.5;
            name.TextWrapping = TextWrapping.NoWrap;
        }
        var all = Column(picture, Centered(name, 10));
        name.Margin = new(w == 1 ? 2 : 10, 10, w == 1 ? 2 : 10, 0);
        return all;
        async Task Load(AppEntry a)
        {
            icon.Source = await a.IconAsync();
            none.IsVisible = icon.Source == null;
        }
    }

    // ---------- Building blocks ----------

    Ring NewRing(int w, int h)
    {
        var size = w > 1 && h > 1 ? 108 : 48;
        return new()
        {
            Width = size,
            Height = size,
            Thickness = size > 48 ? 7 : 4,
            Track = Res("Hover"),
        };
    }

    TextBlock Caption(string text, double size = 13)
    {
        var t = Text(size, FontWeight.SemiBold, "Ink");
        t.Text = text;
        t.HorizontalAlignment = HorizontalAlignment.Left;
        t.TextTrimming = TextTrimming.CharacterEllipsis;
        return t;
    }

    TextBlock Sub()
    {
        var t = Text(11, FontWeight.Normal, "Muted");
        t.HorizontalAlignment = HorizontalAlignment.Left;
        t.TextTrimming = TextTrimming.CharacterEllipsis;
        return t;
    }

    static TextBlock Centered(TextBlock t, double top)
    {
        t.HorizontalAlignment = HorizontalAlignment.Center;
        t.TextAlignment = TextAlignment.Center;
        t.Margin = new(4, top, 4, 0);
        return t;
    }

    static Grid Layer(params Control[] parts)
    {
        var g = new Grid { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        foreach (var p in parts)
            g.Children.Add(p);
        return g;
    }

    static StackPanel Column(params Control[] parts)
    {
        var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (var p in parts)
            s.Children.Add(p);
        return s;
    }

    /// <summary>Picture on the left, text next to it. The text is trimmed at the edge.</summary>
    static Grid Beside(Control picture, params Control[] lines)
    {
        var text = Column(lines);
        text.Margin = new(10, 0, 0, 0);
        Grid.SetColumn(text, 1);
        return new Grid
        {
            Margin = new(12, 0, 10, 0),
            ColumnDefinitions =
            {
                new() { Width = GridLength.Auto },
                new(),
            },
            Children = { picture, text },
        };
    }

    (Control Row, Action<double> Set) Bar(string label, int w, int h)
    {
        var b = BarParts(label, w, h);
        return (b.Row, b.Set);
    }

    (Control Row, Action<double> Set, TextBlock Name, TextBlock Value, Border Fill) BarParts(string label, int w, int h)
    {
        var tall = h > 1;
        double text = tall ? 12
            : w > 1 ? 11
            : 10,
            height = tall ? 5
            : w > 1 ? 4
            : 3;
        var name = Text(text, FontWeight.Normal, "Muted");
        name.Text = label;
        name.HorizontalAlignment = HorizontalAlignment.Left;
        var value = Text(tall ? 22 : text, FontWeight.SemiBold, "Ink");
        value.HorizontalAlignment = HorizontalAlignment.Right;
        if (tall && w == 1)
        {
            name.VerticalAlignment = VerticalAlignment.Top;
            value.HorizontalAlignment = HorizontalAlignment.Left;
            value.Margin = new(0, 13, 0, 0);
        }
        else if (tall)
        {
            name.VerticalAlignment = VerticalAlignment.Bottom;
            name.Margin = new(0, 0, 0, 4);
        }
        var radius = new CornerRadius(height / 2);
        var fill = new Border { CornerRadius = radius };
        // Two columns in proportion to the value, so the bar is right at any width.
        ColumnDefinition used = new(),
            free = new();
        var share = new Grid { ColumnDefinitions = { used, free }, Children = { fill } };
        var bar = new Grid
        {
            Height = height,
            Margin = new(0, tall ? 4 : 2, 0, 0),
            Children =
            {
                new Border
                {
                    CornerRadius = radius,
                    Background = Res("Faint"),
                    Opacity = 0.5,
                },
                share,
            },
        };
        return (
            new StackPanel
            {
                Children =
                {
                    new Grid { Children = { name, value } },
                    bar,
                },
            },
            v =>
            {
                value.Text = w > 1 ? Percent(v * 100) : Math.Round(v * 100).ToString();
                used.Width = new(v, GridUnitType.Star);
                free.Width = new(1 - v, GridUnitType.Star);
                fill.Background = v > 0.9 ? Red : Res("Ink");
            },
            name,
            value,
            fill
        );
    }
}
