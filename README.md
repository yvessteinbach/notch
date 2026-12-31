<div align="center">

<img src="assets/notch.svg" alt="Notch" width="84">

# Notch

**Keep an eye on Claude and Codex from the top of your screen.**

[![Download Notch](https://img.shields.io/github/v/release/yvessteinbach/notch?label=Download&color=A6CDEA&labelColor=121B25&style=for-the-badge)](https://github.com/yvessteinbach/notch/releases/latest)
[![Build](https://github.com/yvessteinbach/notch/actions/workflows/build.yml/badge.svg)](https://github.com/yvessteinbach/notch/actions/workflows/build.yml)
[![License](https://img.shields.io/badge/License-Apache%202.0-A6CDEA?labelColor=121B25)](LICENSE)

[Install](#install) · [Agent usage](#agent-usage) · [Customize](#customize) · [Privacy](#privacy) · [Build from source](#build-from-source)

<img src="docs/home.png" alt="Notch with music controls, Claude and Codex usage rings, a calendar, a focus timer and system load" width="760">

</div>

Move your pointer to the **top centre of the screen** to open Notch. Check how much of your agent allowance is left, reply to a chat, or drop files on the shelf. Move away to collapse the panel. Chat and settings open in a separate popup below it, so your widgets stay visible.

## Install

Choose a file from the [latest release](https://github.com/yvessteinbach/notch/releases/latest). The installers below are available from **v0.2.0**. For earlier versions, extract the ZIP for your platform.

| Platform | Download | First launch |
|---|---|---|
| macOS · Apple silicon | `Notch-macos-arm64.dmg` | Drag Notch to Applications, eject the disk image, then open Notch. |
| macOS · Intel | `Notch-macos-x64.dmg` | Follow the same steps as on Apple silicon. |
| Windows 11 · x64 | `Notch-windows-x64-Setup.exe` | Quit any running copy, run Setup and launch Notch from Start. |
| Linux · x64 | `Notch-linux-x64.tar.gz` | Extract the archive and run `Notch`. See [platform differences](#platform-differences) for Wayland. |

Windows Setup installs for your account. You can uninstall it through **Settings → Apps → Installed apps** and keep your settings. On Mac and Windows, ZIPs are also available for portable use and in-app updates.

The Mac build is locally signed and the Windows installer is unsigned. Your operating system may show a warning. Download only from the project’s release page and compare the file’s SHA-256 hash with `SHA256SUMS` before opening it.

**Already using Notch?** Open **Settings → General → Check now**. When a newer version is available, choose **Update and restart**. Notch verifies the package before installing it. If the update fails, choose **Retry** or **Releases** for a manual download.

## Agent usage

Install [Claude Code](https://code.claude.com/docs) or the [Codex CLI](https://github.com/openai/codex) and sign in. Each widget uses your existing CLI login. You can use the other features without either CLI.

<img src="docs/widgets-agents.png" alt="Expanded Claude and ChatGPT widgets with separate five-hour and weekly usage bars" width="640">

- The **outer ring** shows five-hour usage. The **inner ring** shows weekly usage. Expand the widget to see both as bars.
- A **green dot** means a session is working. A **light blue dot** means a session is waiting or has a new reply.
- Click a widget to see both percentages and chat in the popup. If a usage check fails, click **Retry**.

<img src="docs/chat.png" alt="Claude chat with usage percentages in a popup below the home panel" width="640">

Claude and Codex keep separate conversations, drafts and working folders. **Open in terminal** continues the current conversation in the full CLI.

## Customize

Open the gear and choose **Tabs and widgets**. Show or hide Home, Shelf, Clipboard and Focus. Keep at least one tab visible. Add widgets to the six-slot grid or choose **Edit widgets** to rearrange them.

<img src="docs/widgets-edit.png" alt="Editing the widget grid with a larger calendar and resize handles" width="640">

You can also right-click or long-press a widget to move, resize or remove it. Choose from agent usage, calendar, focus timer, battery, volume, system load and app shortcuts. Settings are available in English and German.

## Everyday tools

<img src="docs/shelf.png" alt="Files on the shelf with controls for copying and creating a ZIP" width="640">

- **Shelf** — Drag files in, drag them out later or bundle them into a ZIP.
- **Clipboard** — Browse up to 50 recent items with <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>V</kbd> on Windows or <kbd>⌃</kbd><kbd>⌥</kbd><kbd>V</kbd> on Mac.
- **Music and focus** — Control playback and keep your timer visible when the panel collapses.
- **System indicators** — See volume, brightness, battery and audio device changes where supported.

<details>
<summary><b>Watch the demo</b></summary>

<img src="docs/demo.webp" alt="A tour of Notch showing playback, widgets, the file shelf, clipboard and chat" width="760">

</details>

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

- **No telemetry or Notch account.** Notch fetches album covers and checks GitHub for releases. You can disable startup checks. Updates download only when you request them. Agent chats and usage checks run through the installed CLIs.
- The **clipboard history** stays in memory and is gone when you quit. Anything a password manager marks as private is skipped.
- The **shelf** only stores links. Originals are never moved or deleted.
- The **chat** declines requests for additional permissions. Your existing CLI permissions still apply. In your user folder, Codex can only read.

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

## Build from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```sh
git clone https://github.com/yvessteinbach/notch.git
cd notch
```

**Windows 11**

```powershell
dotnet publish -c Release -f net10.0-windows10.0.19041.0 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o dist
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

For DMG and Windows Setup builds, see [Build installers locally](CONTRIBUTING.md#build-installers-locally).

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md) for the project layout, the self-test and how to add a language. Please report vulnerabilities as described in [SECURITY.md](SECURITY.md).

## Acknowledgements

Built with [Avalonia](https://avaloniaui.net/), inspired by [Droppy](https://getdroppy.app/) and [Boring Notch](https://github.com/TheBoredTeam/boring.notch). All components and their licenses are listed in [THIRD_PARTY_LICENSES.md](THIRD_PARTY_LICENSES.md).

## License

Copyright 2026 Yves Steinbach. Licensed under the [Apache License 2.0](LICENSE).

Notch is an independent project and is not affiliated with Anthropic, OpenAI, Apple or Microsoft. Claude, ChatGPT and other names and logos belong to their owners.
