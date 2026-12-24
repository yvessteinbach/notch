using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Markup.Xaml;
using Path = Avalonia.Controls.Shapes.Path;

namespace Notch;

/// <summary>Verweise auf die benannten Elemente im XAML. Ein neues x:Name braucht hier einen Eintrag.</summary>
internal sealed partial class NotchWindow
{
    internal Grid Stage = null!, Clipped = null!, Live = null!, LiveBar = null!, Full = null!, HudTrack = null!, Page0 = null!, Player = null!, Progress = null!, Page1 = null!, ShelfEmpty = null!, ShelfActions = null!, Page2 = null!, ClipActions = null!, Page3 = null!, Page4 = null!, Page5 = null!;
    internal NotchFrame Shape = null!;
    internal Border LiveCover = null!, LiveBarFill = null!, HudFill = null!, Cover = null!, ProgressFill = null!, FocusFill = null!;
    internal Icon LiveIcon = null!, HudIcon = null!, CoverEmpty = null!;
    internal TextBlock LiveText = null!, LiveTime = null!, HudText = null!, HudValue = null!, Clock = null!, SongTitle = null!, SongArtist = null!, TimeNow = null!, TimeEnd = null!, ShelfInfo = null!, ClipEmptyTitle = null!, ClipEmptyText = null!, ClipHint = null!, FocusTime = null!, SearchHint = null!, PickerWidgetsHead = null!, PickerAppsHead = null!, PickerInfo = null!, ChatStatus = null!, ChatHint = null!;
    internal Waveform LiveWave = null!;
    internal RadioButton Tab0 = null!, Tab1 = null!, Tab2 = null!, Tab3 = null!;
    internal StackPanel HudOpen = null!, Status = null!, Controls = null!, ClipEmpty = null!, Presets = null!, ChatEmpty = null!, ChatList = null!, Page6 = null!, SettingsList = null!;
    internal BatteryIcon Battery = null!;
    internal Button Gear = null!, EditDone = null!, PlayButton = null!, ZipButton = null!, FocusReset = null!, FocusToggle = null!, ChatSend = null!, ChatFolder = null!, ChatNew = null!;
    internal Canvas WidgetGrid = null!;
    internal Rectangle DropFrame = null!;
    internal ScrollViewer ShelfScroll = null!, ClipScroll = null!, PickerScroll = null!, ChatScroll = null!;
    internal ItemsControl ShelfList = null!, ClipList = null!;
    internal TextBox Search = null!, ChatInput = null!;
    internal WrapPanel PickerWidgets = null!, PickerList = null!;
    internal Path ChatLogo = null!;

    void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
        Get(out Stage, nameof(Stage));
        Get(out Clipped, nameof(Clipped));
        Get(out Live, nameof(Live));
        Get(out LiveBar, nameof(LiveBar));
        Get(out Full, nameof(Full));
        Get(out HudTrack, nameof(HudTrack));
        Get(out Page0, nameof(Page0));
        Get(out Player, nameof(Player));
        Get(out Progress, nameof(Progress));
        Get(out Page1, nameof(Page1));
        Get(out ShelfEmpty, nameof(ShelfEmpty));
        Get(out ShelfActions, nameof(ShelfActions));
        Get(out Page2, nameof(Page2));
        Get(out ClipActions, nameof(ClipActions));
        Get(out Page3, nameof(Page3));
        Get(out Page4, nameof(Page4));
        Get(out Page5, nameof(Page5));
        Get(out Shape, nameof(Shape));
        Get(out LiveCover, nameof(LiveCover));
        Get(out LiveBarFill, nameof(LiveBarFill));
        Get(out HudFill, nameof(HudFill));
        Get(out Cover, nameof(Cover));
        Get(out ProgressFill, nameof(ProgressFill));
        Get(out FocusFill, nameof(FocusFill));
        Get(out LiveIcon, nameof(LiveIcon));
        Get(out HudIcon, nameof(HudIcon));
        Get(out CoverEmpty, nameof(CoverEmpty));
        Get(out LiveText, nameof(LiveText));
        Get(out LiveTime, nameof(LiveTime));
        Get(out HudText, nameof(HudText));
        Get(out HudValue, nameof(HudValue));
        Get(out Clock, nameof(Clock));
        Get(out SongTitle, nameof(SongTitle));
        Get(out SongArtist, nameof(SongArtist));
        Get(out TimeNow, nameof(TimeNow));
        Get(out TimeEnd, nameof(TimeEnd));
        Get(out ShelfInfo, nameof(ShelfInfo));
        Get(out ClipEmptyTitle, nameof(ClipEmptyTitle));
        Get(out ClipEmptyText, nameof(ClipEmptyText));
        Get(out ClipHint, nameof(ClipHint));
        Get(out FocusTime, nameof(FocusTime));
        Get(out SearchHint, nameof(SearchHint));
        Get(out PickerWidgetsHead, nameof(PickerWidgetsHead));
        Get(out PickerAppsHead, nameof(PickerAppsHead));
        Get(out PickerInfo, nameof(PickerInfo));
        Get(out ChatStatus, nameof(ChatStatus));
        Get(out ChatHint, nameof(ChatHint));
        Get(out LiveWave, nameof(LiveWave));
        Get(out Tab0, nameof(Tab0));
        Get(out Tab1, nameof(Tab1));
        Get(out Tab2, nameof(Tab2));
        Get(out Tab3, nameof(Tab3));
        Get(out HudOpen, nameof(HudOpen));
        Get(out Status, nameof(Status));
        Get(out Controls, nameof(Controls));
        Get(out ClipEmpty, nameof(ClipEmpty));
        Get(out Presets, nameof(Presets));
        Get(out ChatEmpty, nameof(ChatEmpty));
        Get(out ChatList, nameof(ChatList));
        Get(out Page6, nameof(Page6));
        Get(out SettingsList, nameof(SettingsList));
        Get(out Battery, nameof(Battery));
        Get(out Gear, nameof(Gear));
        Get(out EditDone, nameof(EditDone));
        Get(out PlayButton, nameof(PlayButton));
        Get(out ZipButton, nameof(ZipButton));
        Get(out FocusReset, nameof(FocusReset));
        Get(out FocusToggle, nameof(FocusToggle));
        Get(out ChatSend, nameof(ChatSend));
        Get(out ChatFolder, nameof(ChatFolder));
        Get(out ChatNew, nameof(ChatNew));
        Get(out WidgetGrid, nameof(WidgetGrid));
        Get(out DropFrame, nameof(DropFrame));
        Get(out ShelfScroll, nameof(ShelfScroll));
        Get(out ClipScroll, nameof(ClipScroll));
        Get(out PickerScroll, nameof(PickerScroll));
        Get(out ChatScroll, nameof(ChatScroll));
        Get(out ShelfList, nameof(ShelfList));
        Get(out ClipList, nameof(ClipList));
        Get(out Search, nameof(Search));
        Get(out ChatInput, nameof(ChatInput));
        Get(out PickerWidgets, nameof(PickerWidgets));
        Get(out PickerList, nameof(PickerList));
        Get(out ChatLogo, nameof(ChatLogo));

        void Get<T>(out T field, string name) where T : Control => field = this.FindControl<T>(name) ?? throw new InvalidOperationException($"{name} fehlt im XAML");
    }
}
