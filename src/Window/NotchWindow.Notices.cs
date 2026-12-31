namespace Notch;

/// <summary>Messages nobody should miss. They wait for each other, and until they can be seen at all.</summary>
internal sealed partial class NotchWindow
{
    /// <summary>After a long time away, older messages no longer help.</summary>
    const int MostNotices = 5;

    /// <param name="Key">A newer message with the same key replaces the older one.</param>
    /// <param name="Holds">Whether the message is still true when its turn comes.</param>
    sealed record Notice(string Key, string Icon, string Text, double Seconds, Func<bool>? Holds);

    readonly List<Notice> _notices = [];

    /// <summary>The message in the notch is one of these, so a new song does not replace it.</summary>
    bool _noticing;

    internal void Notify(string key, string icon, string text, double seconds, Func<bool>? holds = null)
    {
        _notices.RemoveAll(n => n.Key == key);
        _notices.Add(new(key, icon, text, seconds, holds));
        if (_notices.Count > MostNotices)
            _notices.RemoveAt(0);
        NextNotice();
    }

    void NextNotice()
    {
        while (_notices.Count > 0 && !_noticing && !_open && !_hidden && !Os.Covered)
        {
            var next = _notices[0];
            _notices.RemoveAt(0);
            if (next.Holds?.Invoke() == false)
                continue;
            _noticing = true;
            ShowToast(next.Icon, next.Text, next.Seconds);
        }
    }
}
