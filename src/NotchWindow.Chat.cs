using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using RichTextBox = System.Windows.Controls.RichTextBox;

namespace Notch;

/// <summary>Das Popup für Claude und ChatGPT und der Tastaturfokus, den es braucht.</summary>
public partial class NotchWindow
{
    internal AgentChat[] Chats = [];
    /// <summary>Das Gespräch, das die Chat-Seite gerade zeigt. Die anderen laufen im Hintergrund weiter.</summary>
    internal AgentChat Chat = null!;
    bool _typing, _dialog, _picking;
    IntPtr _before;

    void InitChat()
    {
        Chats = [new ClaudeChat(_settings), new ChatGptChat(_settings)];
        Chat = Chats[0];
        foreach (var c in Chats)
        {
            c.Messages.CollectionChanged += (_, e) => { if (c == Chat) OnChatMessages(e); };
            c.Changed += () => { if (c == Chat) RefreshChat(); };
            c.StatusChanged += () => RefreshAgent(c);
            c.Attention += run =>
            {
                if (_settings.ShowAgents && !_open) Toast(run.State == RunState.Waiting ? "\uE7BA" : "\uE73E", $"{(run.State == RunState.Waiting ? T("{0} wartet auf dich", c.Name) : T("{0} ist fertig", c.Name))}  ·  {Short(run.Name, 34)}", 6);
            };
            c.Finished += ok =>
            {
                _ = c.RefreshLimits(TimeSpan.FromSeconds(20));
                if (_open && _tab == PageChat && c == Chat) return;
                c.Unread = true;
                if (!_open) Toast("\uE8BD", ok ? T("{0} hat geantwortet", c.Name) : T("{0} konnte nicht antworten", c.Name), 6);
            };
        }
        DrawLogo(ChatLogo, 34, Chat.Id);
    }

    static string Short(string s, int max) => s.Length <= max ? s : s[..(max - 1)].TrimEnd() + "…";

    void RefreshAgent(AgentChat c) { if (_faces.TryGetValue(c.Id, out var update)) update(); }

    /// <summary>Nur für Widgets, die im Raster liegen: Sessions alle zwei Sekunden, Limits alle zehn Minuten.</summary>
    void SampleAgents()
    {
        foreach (var c in Chats.Where(c => _tiles.ContainsKey(c.Id)))
        {
            _ = c.RefreshRuns();
            _ = c.RefreshLimits(TimeSpan.FromMinutes(_open ? 1 : 10));
        }
    }

    void ShowChat(AgentChat next)
    {
        if (next == Chat) return;
        Chat.Draft = ChatInput.Text;
        Chat = next;
        DrawLogo(ChatLogo, 34, Chat.Id);
        ChatList.Children.Clear();
        foreach (var m in Chat.Messages) ChatList.Children.Add(Bubble(m));
        ChatInput.Text = Chat.Draft;
        ChatInput.CaretIndex = ChatInput.Text.Length;
        RefreshChat();
        Dispatcher.InvokeAsync(ChatScroll.ScrollToEnd, DispatcherPriority.Loaded);
    }

    internal void OpenChat(string id) { ShowChat(Chats.First(c => c.Id == id)); Select(PageChat); }

    // ---------- Fokus ----------

    /// <summary>Beim Darüberfahren zurück zum Start, ausser ein Gespräch läuft noch oder hat Neues.</summary>
    int HoverTab()
    {
        if ((Chats.FirstOrDefault(c => c.Unread) ?? (Chat.Busy ? Chat : Chats.FirstOrDefault(c => c.Busy))) is not { } next) return _tab >= PagePicker ? 0 : _tab;
        ShowChat(next);
        return PageChat;
    }

    bool NeedsKeys => _tab is PagePicker or PageChat;

    /// <summary>Nur Suche und Chat brauchen die Tastatur. Danach geht der Fokus an die App davor zurück.</summary>
    void UpdateTyping()
    {
        var on = _open && NeedsKeys;
        if (on && _tab == PageChat) Chat.Unread = false;
        var picking = _open && _tab == PagePicker;
        if (picking && !_picking)
        {
            // Beim Öffnen neu einlesen, damit frisch installierte Apps dabei sind.
            if (_apps is { IsCompleted: true }) _apps = null;
            Search.Text = "";
            _ = FillPicker();
        }
        _picking = picking;
        if (_hwnd == IntPtr.Zero) return;
        if (on != _typing)
        {
            _typing = on;
            if (on) _before = Native.GetForegroundWindow();
            else if (Native.GetForegroundWindow() == _hwnd && _before != _hwnd) Native.SetForegroundWindow(_before);
            Native.AllowFocus(_hwnd, on);
        }
        if (!on) return;
        Activate();
        Dispatcher.InvokeAsync(() => Keyboard.Focus(_tab == PageChat ? ChatInput : Search), DispatcherPriority.Input);
    }

    // ---------- Nachrichten ----------

    void OnChatMessages(NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Reset) ChatList.Children.Clear();
        foreach (ChatMessage m in e.NewItems ?? Array.Empty<ChatMessage>()) ChatList.Children.Add(Bubble(m));
        RefreshChat();
        Dispatcher.InvokeAsync(ChatScroll.ScrollToEnd, DispatcherPriority.Loaded);
    }

    FrameworkElement Bubble(ChatMessage m)
    {
        if (m.Role == ChatRole.Note) return new TextBlock { Text = m.Text, Foreground = Res("Muted"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 12) };
        if (m.Role == ChatRole.User)
            return new Border
            {
                Background = Res("Hover"), CornerRadius = new(16), Padding = new(14, 8, 14, 9), Margin = new(80, 0, 0, 14), HorizontalAlignment = HorizontalAlignment.Right,
                Child = new TextBlock { Text = m.Text, TextWrapping = TextWrapping.Wrap, LineHeight = 19 }
            };

        var doc = new FlowDocument { PagePadding = new(0), FontFamily = FontFamily, FontSize = 13, LineHeight = 20, TextAlignment = TextAlignment.Left };
        var box = new RichTextBox(doc)
        {
            IsReadOnly = true, IsDocumentEnabled = true, IsUndoEnabled = false, Background = Brushes.Transparent, BorderThickness = new(0), Foreground = Res("Ink"),
            SelectionBrush = Res("Amber"), Padding = new(0), Margin = new(-5, 0, 0, 14), VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, FocusVisualStyle = null
        };
        var queued = false;
        m.PropertyChanged += (_, _) =>
        {
            // Nach einem Wechsel zum anderen Gespräch gibt es neue Blasen, diese hier ist dann nicht mehr zu sehen.
            if (queued || !ChatList.Children.Contains(box)) return;
            // Mehrere Textstücke zusammen zeichnen, damit es bei langen Antworten flüssig bleibt.
            queued = true;
            Dispatcher.InvokeAsync(() => { queued = false; Draw(); }, DispatcherPriority.Background);
        };
        Draw();
        return box;

        void Draw()
        {
            var atEnd = ChatScroll.VerticalOffset >= ChatScroll.ScrollableHeight - 24;
            Markdown.Render(doc, m.Text);
            if (atEnd) Dispatcher.InvokeAsync(ChatScroll.ScrollToEnd, DispatcherPriority.Loaded);
        }
    }

    void RefreshChat()
    {
        var any = Chat.Messages.Count > 0;
        ChatEmpty.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
        ChatScroll.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        ChatHint.Text = T("Nachricht an {0}", Chat.Name);
        ChatStatus.Text = Chat.Status;
        ChatStatus.Visibility = Chat.Busy ? Visibility.Visible : Visibility.Collapsed;
        ChatNew.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        var folder = Chat.Folder;
        ChatFolder.Content = T("Ordner: {0}", System.IO.Path.GetFileName(folder.TrimEnd('\\')) is { Length: > 0 } n ? n : folder);
        ChatFolder.ToolTip = T("{0} arbeitet in {1}. Klicken zum Wechseln.", Chat.Name, folder);
        ChatSend.Content = Chat.Busy ? "\uE71A" : "\uE74A";
        ChatSend.ToolTip = Chat.Busy ? T("Stoppen") : T("Senden");
        var ready = Chat.Busy || ChatInput.Text.Trim() != "";
        ChatSend.IsEnabled = ready;
        ChatSend.Background = !ready ? Res("Hover") : Chat.Id == "claude" ? Clay : Res("Ink");
        ChatSend.Foreground = ready && Chat.Id != "claude" ? System.Windows.Media.Brushes.Black : Res("Ink");
    }

    void OnChatText(object s, TextChangedEventArgs e)
    {
        ChatHint.Visibility = ChatInput.Text == "" ? Visibility.Visible : Visibility.Collapsed;
        RefreshChat();
    }

    void OnChatKey(object s, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { Close_(); e.Handled = true; }
        else if (e.Key == Key.Enter && Keyboard.Modifiers != ModifierKeys.Shift) { e.Handled = true; if (!Chat.Busy) SendChat(); }
    }

    void OnChatSend(object s, RoutedEventArgs e) { if (Chat.Busy) _ = Chat.StopAsync(); else SendChat(); }

    void SendChat()
    {
        var text = ChatInput.Text;
        if (text.Trim() == "") return;
        ChatInput.Clear();
        _ = Chat.SendAsync(text);
    }

    void OnChatWheel(object s, MouseWheelEventArgs e) { ChatScroll.ScrollToVerticalOffset(ChatScroll.VerticalOffset - e.Delta / 2.0); e.Handled = true; }
    void OnChatNew(object s, RoutedEventArgs e) { Chat.Reset(); Keyboard.Focus(ChatInput); }
    void OnChatTerminal(object s, RoutedEventArgs e) { if (Chat.OpenInTerminal()) { _before = IntPtr.Zero; Close_(); } }

    void OnChatFolder(object s, RoutedEventArgs e)
    {
        var pick = new Microsoft.Win32.OpenFolderDialog { Title = T("In welchem Ordner soll {0} arbeiten?", Chat.Name), InitialDirectory = Chat.Folder };
        _dialog = true;
        try
        {
            if (pick.ShowDialog(this) != true || pick.FolderName == Chat.Folder) return;
            Chat.MoveTo(pick.FolderName);
        }
        finally { _dialog = false; _pressInside = true; Keyboard.Focus(ChatInput); }
    }
}
