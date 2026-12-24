# Notch

A small Dynamic Island for Windows 11, with early versions for macOS and Linux, that keeps an eye on your coding agents. It shows your Claude and Codex limits, tells you when a session is done or waiting for you, and handles music, files, clipboard and a focus timer along the way.

![Notch, expanded: music on the left, widgets on the right](docs/home.png)

> **Status:** early and under active development. There are no releases yet, so you need to build it yourself. Windows is the tested platform. **The macOS and Linux versions pass the automatic self-test on both systems, but nobody has used them on a real desktop yet.**

## Features

- **Bar:** date, time and battery (green, orange in battery saver, red below 10 %, a bolt when plugged in)
- **Home:** control whatever is playing (Spotify, browser and so on) and arrange widgets in a 3x2 grid
  - Click «+» on a free slot to add a widget or any installed app
  - Long-press or right-click a widget to start editing, then drag to move, drag the corner or an edge to resize (up to 3x2), or remove it with the cross. Larger widgets show more: the date turns into a month calendar, for example
- **Claude and ChatGPT:** click the widget to chat through your installed Claude or Codex CLI. Both conversations run independently
  - The ring shows how much of the 5-hour limit is used. From two tiles up you see both the 5-hour and the weekly limit. Orange from 75 %, red from 90 %
  - Green dot: a session is working. Orange dot: it is waiting for you, or there is a new reply. Notch also tells you when a longer task is done
- **Volume:** click to mute, scroll to change the volume
- **System displays:** volume, brightness, battery, Caps Lock and audio device changes appear briefly in the notch
- **Shelf:** drag files in, drag them out somewhere else later, or pack them into a ZIP
- **Clipboard:** the last 50 texts, images and files you copied (Ctrl+Alt+V, ⌃⌥V on a Mac)
- **Focus:** a timer that stays visible when collapsed
- **Settings:** language (German, English or same as the system), what to show, and start at login

![Settings with the language picker](docs/settings.png)

## Usage

Move the mouse to the top centre of the screen to open Notch. Settings are behind the gear icon, and also in the menu of the tray icon, where you can quit.

## Build

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0). The interface is built with [Avalonia](https://avaloniaui.net/) and shared by all three systems.

**Windows 11** (to run a finished build, the .NET 8 Runtime is enough):

    dotnet publish -c Release -f net8.0-windows10.0.19041.0 -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o dist

Quit Notch first if it is already running from `dist`, otherwise the file is locked.

**macOS 12 or later**, creates `dist/Notch.app`:

    sh mac/bundle.sh

**Linux** (X11, or Wayland through XWayland):

    dotnet publish -c Release -f net8.0 -r linux-x64 --self-contained -o dist

The agent widgets are optional. They need [Claude Code](https://code.claude.com/docs) or the [Codex CLI](https://github.com/openai/codex), installed and signed in.

## Test

    dist\Notch.exe --selftest FOLDER

This checks the logic and writes `result.txt` plus an image of every state to the folder, without opening a window. The limits checks need the CLIs to be signed in and are skipped for a CLI that is not installed.

- Add `--teil NAME,NAME` to run only some parts: `ablage`, `musik`, `raster`, `groessen`, `limits`, `hud`, `chat`, `sprache`, `kamera`, `clis`, `unix`. Parts use separate folders, so you can run different ones at the same time.
- Add `--eigene-symbole` to draw the icons used on macOS and Linux.

- Add `--claude` or `--chatgpt` to also hold a real conversation with that CLI. This uses up some of your limit.
- Add `--ton` to only draw the sound wave from the real audio level. Music has to be playing.

## Add a language

German is the source language and sits directly in the code. Every other language is one table that maps the German text to its translation. Copy [src/Lang.English.cs](src/Lang.English.cs), translate the values and register the table in `Known` in [src/Lang.cs](src/Lang.cs). The self-test reports texts that have no English translation.

## Platform differences

| | Windows | macOS | Linux |
|---|---|---|---|
| Media | every app | Spotify and Music | every player with MPRIS |
| Sound wave | real audio level | simulated | simulated |
| Brightness display | yes | no | yes, laptops |
| System volume display | replaced | shows as well | replaced, unless the desktop owns the keys |
| Icons in the shelf | yes | yes | pictures only |
| Camera notch | – | content moves below it | – |

- **macOS** asks for permission the first time Notch controls Spotify or Music, and for Accessibility when it pastes from the clipboard list.
- **Linux** needs `pactl` for volume. On Wayland, apps cannot see the mouse outside their own windows, so opening by hovering may be less reliable there.
- Album covers from Spotify on macOS, and from players on Linux that only give a web address, are downloaded from that address.

## Good to know

- The shelf only stores links. Originals are never moved or deleted.
- The clipboard history stays in memory and is gone when you quit. Anything a password manager marks as private is skipped.
- Claude runs with your login and your CLI settings. The popup never asks for permission: whatever is not already allowed is declined. «Open in terminal» continues the same conversation in the full CLI.
- ChatGPT runs through `codex app-server` with the account from `codex login`. In your user folder it can only read. In a folder you pick, the Codex CLI settings apply. Permission requests are declined here too.
- Limits and status come from the CLIs and do not use up anything. For Claude that is `get_usage` in the control protocol and `~/.claude/sessions`, for ChatGPT `account/rateLimits/read` and the logs in `~/.codex/sessions`. **Some of these are internal and may change with any CLI update**, in which case limits or status can go missing until Notch is adapted.
- Codex does not record whether it is waiting for approval, so such a session counts as working.
- Notch takes over the volume keys so Windows does not show its own display as well. In full screen they belong to Windows again. The Windows brightness display cannot be suppressed.
- Settings and the log are in `.notch` in your user folder. Start with `--ordner FOLDER` to run a second, independent Notch with its own settings.

## License

Copyright 2026 Yves Steinbach. Licensed under the [Apache License 2.0](LICENSE).

Notch is an independent project and is not affiliated with Anthropic, OpenAI, Apple or Microsoft. Claude, ChatGPT and other names and logos belong to their owners. The macOS and Linux versions include the [Inter](https://rsms.me/inter/) typeface (SIL Open Font License). Inspired by [Droppy](https://getdroppy.app/) for macOS.
