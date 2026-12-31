using System.Collections.Specialized;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace Notch;

/// <summary>The popup for Claude and ChatGPT, and the keyboard focus it needs.</summary>
internal sealed partial class NotchWindow
{
    internal AgentChat[] Chats = [];

    /// <summary>The conversation the chat page currently shows. The others keep running in the background.</summary>
    internal AgentChat Chat = null!;
    bool _typing,
        _dialog,
        _picking,
        _giveBack = true;

    void InitChat()
    {
        Chats = [new ClaudeChat(_settings), new ChatGptChat(_settings)];
        Chat = Chats[0];
        foreach (var c in Chats)
        {
            c.Messages.CollectionChanged += (_, e) =>
            {
                if (c == Chat)
                    OnChatMessages(e);
            };
            c.Changed += () =>
            {
                if (c == Chat)
                    RefreshChat();
            };
            c.StatusChanged += () => RefreshAgent(c);
            c.Attention += run =>
            {
                // The widget already shows it.
                if (!_settings.ShowAgents || _open && _page == Page.Home && _tiles.ContainsKey(c.Id))
                    return;
                var waiting = run.State == RunState.Waiting;
                Notify(
                    $"{c.Id} {run.Id}",
                    waiting ? "\uE7BA" : "\uE73E",
                    $"{(waiting ? T("{0} is waiting for you", c.Name) : T("{0} is done", c.Name))}  ·  {Short(run.Name, 34)}",
                    6,
                    // By the time it is shown, the question may be answered or the next task running.
                    () =>
                        c.Runs.FirstOrDefault(r => r.Id == run.Id) is var now
                        && (waiting ? now?.State == RunState.Waiting : now?.State != RunState.Busy)
                );
            };
            c.Finished += ok =>
            {
                _ = c.RefreshLimits(TimeSpan.FromSeconds(20));
                if (_open && _page == Page.Chat && c == Chat)
                    return;
                c.Unread = true;
                Notify(c.Id, "\uE8BD", ok ? T("{0} has replied", c.Name) : T("{0} could not reply", c.Name), 6, () => c.Unread);
            };
        }
        DrawLogo(ChatLogo, 34, Chat.Id);
    }

    static string Short(string s, int max) => s.Length <= max ? s : s[..(max - 1)].TrimEnd() + "…";

    void RefreshAgent(AgentChat c)
    {
        if (_faces.TryGetValue(c.Id, out var update))
            update();
        if (_tiles.TryGetValue(c.Id, out var tile))
            RefreshTip(tile);
    }

    /// <summary>Sessions every two seconds, also without a widget because of the messages. Limits every ten minutes, only for widgets.</summary>
    internal void SampleAgents()
    {
        foreach (var c in Chats)
        {
            var visible = _tiles.ContainsKey(c.Id);
            if (visible || _settings.ShowAgents)
                _ = c.RefreshRuns();
            if (visible)
                _ = c.RefreshLimits(TimeSpan.FromMinutes(_open ? 1 : 10));
        }
    }

    void ShowChat(AgentChat next)
    {
        if (next == Chat)
            return;
        Chat.Draft = ChatInput.Text ?? "";
        Chat = next;
        DrawLogo(ChatLogo, 34, Chat.Id);
        ChatList.Children.Clear();
        foreach (var m in Chat.Messages)
            ChatList.Children.Add(Bubble(m));
        ChatInput.Text = Chat.Draft;
        ChatInput.CaretIndex = Chat.Draft.Length;
        RefreshChat();
        Dispatcher.UIThread.Post(ChatScroll.ScrollToEnd, DispatcherPriority.Loaded);
    }

    internal void OpenChat(string id)
    {
        ShowChat(Chats.First(c => c.Id == id));
        Select(Page.Chat);
    }

    // ---------- Focus ----------

    /// <summary>Hovering returns to the home page, unless a conversation is still running or has news.</summary>
    Page HoverPage()
    {
        if ((Chats.FirstOrDefault(c => c.Unread) ?? (Chat.Busy ? Chat : Chats.FirstOrDefault(c => c.Busy))) is not { } next)
            return _page is { } p && p < Page.Picker ? p : Page.Home;
        ShowChat(next);
        return Page.Chat;
    }

    bool NeedsKeys => _page is Page.Picker or Page.Chat;

    /// <summary>Only search and chat need the keyboard. Afterwards the focus returns to the previous app.</summary>
    void UpdateTyping()
    {
        var on = _open && NeedsKeys;
        if (on && _page == Page.Chat)
            Chat.Unread = false;
        var picking = _open && _page == Page.Picker;
        if (picking && !_picking)
        {
            // Reload on opening, so freshly installed apps show up.
            if (_apps is { IsCompleted: true })
                _apps = null;
            Search.Text = "";
            _ = FillPicker();
        }
        _picking = picking;
        if (!_shown)
            return;
        if (on || _typing)
            Os.SetTyping(this, on, _giveBack);
        (_typing, _giveBack) = (on, true);
        if (on)
            Dispatcher.UIThread.Post(() => (_page == Page.Chat ? ChatInput : Search).Focus(), DispatcherPriority.Input);
    }

    // ---------- Messages ----------

    void OnChatMessages(NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Reset)
            ChatList.Children.Clear();
        foreach (ChatMessage m in e.NewItems ?? Array.Empty<ChatMessage>())
            ChatList.Children.Add(Bubble(m));
        RefreshChat();
        Dispatcher.UIThread.Post(ChatScroll.ScrollToEnd, DispatcherPriority.Loaded);
    }

    Control Bubble(ChatMessage m)
    {
        if (m.Role == ChatRole.Note)
            return new TextBlock
            {
                Text = m.Text,
                Foreground = Res("Muted"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new(0, 0, 0, 12),
            };
        if (m.Role == ChatRole.User)
            return new Border
            {
                Background = Res("Hover"),
                CornerRadius = new(16),
                Padding = new(14, 8, 14, 9),
                Margin = new(80, 0, 0, 14),
                HorizontalAlignment = HorizontalAlignment.Right,
                Child = new TextBlock
                {
                    Text = m.Text,
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 19,
                },
            };

        var box = new StackPanel { Margin = new(0, 0, 0, 14) };
        var queued = false;
        m.PropertyChanged += (_, _) =>
        {
            // After switching conversations there are new bubbles and this one is no longer visible.
            if (queued || !ChatList.Children.Contains(box))
                return;
            // Draw several chunks at once so long replies stay smooth.
            queued = true;
            Dispatcher.UIThread.Post(
                () =>
                {
                    queued = false;
                    Draw();
                },
                DispatcherPriority.Background
            );
        };
        Draw();
        return box;

        void Draw()
        {
            var atEnd = ChatScroll.Offset.Y >= ChatScroll.Extent.Height - ChatScroll.Viewport.Height - 24;
            Markdown.Render(box, m.Text);
            if (atEnd)
                Dispatcher.UIThread.Post(ChatScroll.ScrollToEnd, DispatcherPriority.Loaded);
        }
    }

    void RefreshChat()
    {
        var any = Chat.Messages.Count > 0;
        ChatEmpty.IsVisible = !any;
        ChatScroll.IsVisible = any;
        ChatHint.Text = T("Message {0}", Chat.Name);
        ChatStatus.Text = Chat.Status;
        ChatStatus.IsVisible = Chat.Busy;
        ChatNew.IsVisible = any;
        var folder = Chat.Folder;
        ChatFolder.Content = T(
            "Folder: {0}",
            Path.GetFileName(Path.TrimEndingDirectorySeparator(folder)) is { Length: > 0 } n ? n : folder
        );
        Tip.SetContent(ChatFolder, T("{0} works in {1}. Click to change.", Chat.Name, folder));
        ChatSend.Content = Chat.Busy ? "\uE71A" : "\uE74A";
        Avalonia.Automation.AutomationProperties.SetName(ChatSend, Chat.Busy ? T("Stop") : T("Send"));
        var ready = Chat.Busy || !string.IsNullOrWhiteSpace(ChatInput.Text);
        ChatSend.IsEnabled = ready;
        ChatSend.Background =
            !ready ? Res("Hover")
            : Chat.Id == "claude" ? Clay
            : Res("Ink");
        ChatSend.Foreground = ready && Chat.Id != "claude" ? Brushes.Black : Res("Ink");
    }

    void OnChatText(object? s, TextChangedEventArgs e)
    {
        ChatHint.IsVisible = string.IsNullOrEmpty(ChatInput.Text);
        RefreshChat();
    }

    void OnChatKey(object? s, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Collapse();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            e.Handled = true;
            if (!Chat.Busy)
                SendChat();
        }
    }

    void OnChatSend(object? s, RoutedEventArgs e)
    {
        if (Chat.Busy)
            _ = Chat.StopAsync();
        else
            SendChat();
    }

    void SendChat()
    {
        var text = ChatInput.Text;
        if (string.IsNullOrWhiteSpace(text))
            return;
        ChatInput.Clear();
        _ = Chat.SendAsync(text);
    }

    void OnChatNew(object? s, RoutedEventArgs e)
    {
        Chat.Reset();
        ChatInput.Focus();
    }

    void OnChatTerminal(object? s, RoutedEventArgs e)
    {
        if (Chat.OpenInTerminal())
        {
            _giveBack = false;
            Collapse();
        }
    }

    async void OnChatFolder(object? s, RoutedEventArgs e)
    {
        var chat = Chat;
        _dialog = true;
        try
        {
            var picked = await StorageProvider.OpenFolderPickerAsync(
                new()
                {
                    Title = T("Which folder should {0} work in?", chat.Name),
                    SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(chat.Folder),
                }
            );
            if (picked.FirstOrDefault()?.TryGetLocalPath() is { } folder && folder != chat.Folder)
                chat.MoveTo(folder);
        }
        catch (Exception x)
        {
            Log.Write("Choosing a folder", x);
        }
        finally
        {
            _dialog = false;
            _pressInside = true;
            ChatInput.Focus();
        }
    }
}
