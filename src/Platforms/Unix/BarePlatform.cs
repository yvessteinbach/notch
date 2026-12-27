using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;

namespace Notch;

/// <summary>Unknown system: interface only. This also allows testing the macOS and Linux build on Windows.</summary>
internal sealed class BarePlatform : UnixPlatform
{
    public override Volume Volume { get; } = new NoVolume();
    public override MediaService Media { get; } = new NoMedia();

    public override void Place(Window window) { }

    public override (Point At, bool Down) Pointer(Window window) => (new(-1, -1), false);

    public override Task<List<AppEntry>> AppsAsync() => Task.FromResult(new List<AppEntry>());

    public override Bitmap? AppIcon(string id, int px) => null;

    public override void Launch(AppEntry app) { }

    public override void Open(string path) { }

    public override void OpenTerminal(string folder, string cli, IReadOnlyList<string> arguments) { }

    public override bool Autostart { get; set; }

    sealed class NoVolume : Volume
    {
        public override bool Available => false;

        public override Change Sample() => Change.None;

        public override void Step(int direction) { }

        public override void ToggleMute() { }
    }

    sealed class NoMedia : MediaService
    {
        public override Task StartAsync() => Task.CompletedTask;

        public override void PlayPause() { }

        public override void Next() { }

        public override void Previous() { }

        protected override void SeekCore(TimeSpan to) { }
    }
}
