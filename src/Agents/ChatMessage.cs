namespace Notch;

public enum ChatRole
{
    User,
    Agent,
    Note,
}

public sealed class ChatMessage(ChatRole role, string text = "") : Observable
{
    string _text = text;
    public ChatRole Role { get; } = role;
    public string Text
    {
        get => _text;
        set
        {
            _text = value;
            Raise(nameof(Text));
        }
    }
}
