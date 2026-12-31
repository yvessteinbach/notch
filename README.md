<div align="center">

<img src="docs/icon.png" alt="" width="96">

# Notch

**A Dynamic Island for your desktop that keeps an eye on your coding agents.**

[![Build](https://github.com/yvessteinbach/notch/actions/workflows/build.yml/badge.svg)](https://github.com/yvessteinbach/notch/actions/workflows/build.yml)
[![License](https://img.shields.io/badge/license-Apache%202.0-blue)](LICENSE)
![Platforms](https://img.shields.io/badge/platforms-Windows%20%7C%20macOS%20%7C%20Linux-lightgrey)

<img src="docs/demo.webp" alt="Notch opens from the top of the screen and shows music, widgets, the file shelf, the clipboard and a chat with Claude" width="760">

</div>

Notch lives at the top centre of your screen. It shows your Claude and Codex limits, tells you when a session is done or waiting for you, and handles music, files, clipboard and a focus timer along the way.

> [!NOTE]
> Notch is at an early stage. Windows 11 is the tested platform. The macOS and Linux versions pass the automatic self-test, but **have not been used on a real desktop yet**. [Feedback is very welcome.](CONTRIBUTING.md)

## Features

### Your agents at a glance

<img src="docs/widgets-agents.png" alt="Widgets with the 5-hour and weekly limits of Claude and ChatGPT" width="640">

- See how much of the **5-hour and weekly limits** you have used
- A **green dot** means a session is working, an **orange dot** that it is waiting for you or has a new reply
- Rest the pointer on a widget to see when the limits reset and which sessions are running
- Get a message when a longer task is done or a session needs you, even if you were in full screen

### Chat without leaving your app

<img src="docs/chat.png" alt="A chat with Claude inside the notch" width="640">

- Click a widget to chat through your installed **Claude or Codex CLI**, with your own login
- Both conversations run independently, each in a folder you choose
- **Open in terminal** continues the same conversation in the full CLI

### Shelf and clipboard

<img src="docs/shelf.png" alt="Files on the shelf" width="640">

- **Shelf:** drag files in, drag them out somewhere else later, or pack them into a ZIP
- **Clipboard:** the last 50 texts, images and files you copied, with <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>V</kbd> (<kbd>⌃</kbd><kbd>⌥</kbd><kbd>V</kbd> on a Mac)

### Widgets your way

<img src="docs/widgets-edit.png" alt="Moving and resizing widgets" width="640">

- Agents, date, focus timer, battery, volume, system load and **any installed app** in a 3x2 grid
- Long-press or right-click to move, resize and remove. Larger widgets show more: the date turns into a month calendar, for example

### And the rest

- **Music:** control whatever is playing, with cover and sound wave in the collapsed notch
- **System displays:** volume, brightness, battery, Caps Lock and audio device changes appear briefly in the notch
- **Focus:** a timer that stays visible when collapsed
- English and German

## Installation

Download the file for your system from the [latest release](https://github.com/yvessteinbach/notch/releases/latest), unpack it and start Notch.

| System | File |
|---|---|
| Windows 11 | `Notch-windows-x64.zip` |
| Mac with an M chip | `Notch-macos-arm64.zip` |
| Mac with Intel | `Notch-macos-x64.zip` |
| Linux (X11, or Wayland through XWayland) | `Notch-linux-x64.tar.gz` |

Notch is not signed with a paid certificate, so your system may warn you at the first start:

- **Windows:** click **More info**, then **Run anyway**.
- **macOS:** move Notch to Applications and open it. Then go to **System Settings → Privacy & Security** and click **Open Anyway**.

The agent widgets also need [Claude Code](https://code.claude.com/docs) or the [Codex CLI](https://github.com/openai/codex), installed and signed in.

### Build it yourself

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```sh
git clone https://github.com/yvessteinbach/notch.git
cd notch
```

**Windows 11**

```powershell
dotnet publish -c Release -f net10.0-windows10.0.19041.0 -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o dist
dist\Notch.exe
```

**macOS 12 or later**

```sh
sh scripts/bundle-mac.sh
open dist/Notch.app
```

**Linux** (X11, or Wayland through XWayland)

```sh
dotnet publish -c Release -f net10.0 -r linux-x64 --self-contained -o dist
./dist/Notch
```

Notch looks for new [releases](https://github.com/yvessteinbach/notch/releases) once when it starts and offers them in the settings, where you can also check at any time. One click downloads, checks and installs the new version. On macOS you may have to allow Accessibility again afterwards, because the app is not signed with a developer account.

To update from source instead, quit Notch, run `git pull` and build again.

## Usage

Move the mouse to the **top centre of the screen** to open Notch. Settings are behind the gear icon and in the menu of the tray icon, where you can also quit.

## Platform differences

| | Windows | macOS | Linux |
|---|---|---|---|
| Media | every app | Spotify and Music | every player with MPRIS |
| Sound wave | real audio level | simulated | simulated |
| Brightness display | yes | no | laptops |
| System volume display | replaced | replaced, needs Accessibility | replaced, unless the desktop owns the keys |
| Icons on the shelf | yes | yes | pictures only |
| Camera notch | – | content moves below it | – |

- **macOS** asks for permission the first time Notch controls Spotify or Music, and for Accessibility so that it can take over the volume keys and paste from the clipboard list. Until you allow it, the volume display of macOS appears as well.
- **Linux** needs `pactl` for volume. GNOME, KDE and every Wayland desktop keep the volume keys, so there you see their display and Notch stays quiet. On Wayland, apps cannot see the mouse outside their own windows, so opening by hovering may be less reliable.

## Privacy

- **No telemetry, no account.** Notch itself only goes online to download album covers from the address your music player provides, and to ask GitHub for a new version when it starts. You can turn the latter off in the settings.
- The **clipboard history** stays in memory and is gone when you quit. Anything a password manager marks as private is skipped.
- The **shelf** only stores links. Originals are never moved or deleted.
- The **chat** never approves a permission request: whatever your CLI settings do not already allow is declined. In your user folder, Codex can only read.

<details>
<summary><b>Where limits and status come from</b></summary>
<br>

Reading them does not use up your limit.

| | Limits | Status |
|---|---|---|
| Claude | `get_usage` in the control protocol of the CLI | `~/.claude/sessions` |
| Codex | `account/rateLimits/read` in `codex app-server` | logs in `~/.codex/sessions` |

Some of these are internal and **may change with any CLI update**. Limits or status can then go missing until Notch is adapted. Codex does not record whether it is waiting for approval, so such a session counts as working.

</details>

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md) for the project layout, the self-test and how to add a language. Please report vulnerabilities as described in [SECURITY.md](SECURITY.md).

## Acknowledgements

Built with [Avalonia](https://avaloniaui.net/), inspired by [Droppy](https://getdroppy.app/) and [Boring Notch](https://github.com/TheBoredTeam/boring.notch). All components and their licenses are listed in [THIRD_PARTY_LICENSES.md](THIRD_PARTY_LICENSES.md).

## License

Copyright 2026 Yves Steinbach. Licensed under the [Apache License 2.0](LICENSE).

Notch is an independent project and is not affiliated with Anthropic, OpenAI, Apple or Microsoft. Claude, ChatGPT and other names and logos belong to their owners.
