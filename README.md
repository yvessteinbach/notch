# Notch

A small Dynamic Island for Windows 11 that keeps an eye on your coding agents. It shows your Claude and Codex limits, tells you when a session is done or waiting for you, and handles music, files, clipboard and a focus timer along the way.

![Notch, expanded: music on the left, widgets on the right](docs/home.png)

> **Status:** early and under active development. There are no releases yet, so you need to build it yourself.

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
- **Clipboard:** the last 50 texts, images and files you copied (Ctrl+Alt+V)
- **Focus:** a timer that stays visible when collapsed
- **Settings:** language (German, English or same as Windows), what to show, and start with Windows

![Settings with the language picker](docs/settings.png)

## Usage

Move the mouse to the top centre of the screen to open Notch. Settings are behind the gear icon, and also in the menu of the tray icon, where you can quit.

## Build

Requirements: Windows 11 and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0). To run a finished build, the .NET 8 Desktop Runtime is enough.

    dotnet publish -c Release -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o dist

Quit Notch first if it is already running from `dist`, otherwise the file is locked.

The agent widgets are optional. They need [Claude Code](https://code.claude.com/docs) or the [Codex CLI](https://github.com/openai/codex), installed and signed in.

## Test

    dist\Notch.exe --selftest FOLDER

This checks the logic and writes `result.txt` plus an image of every state to the folder, without opening a window. The limits checks need both CLIs to be signed in. Do not run several at once, or checks will fail on timing.

- Add `--claude` or `--chatgpt` to also hold a real conversation with that CLI. This uses up some of your limit.
- Add `--ton` to only draw the sound wave from the real audio level. Music has to be playing.

## Add a language

German is the source language and sits directly in the code. Every other language is one table that maps the German text to its translation. Copy [src/Lang.English.cs](src/Lang.English.cs), translate the values and register the table in `Known` in [src/Lang.cs](src/Lang.cs). The self-test reports texts that have no English translation.

## Good to know

- The shelf only stores links. Originals are never moved or deleted.
- The clipboard history stays in memory and is gone when you quit. Anything a password manager marks as private is skipped.
- Claude runs with your login and your CLI settings. The popup never asks for permission: whatever is not already allowed is declined. «Open in terminal» continues the same conversation in the full CLI.
- ChatGPT runs through `codex app-server` with the account from `codex login`. In your user folder it can only read. In a folder you pick, the Codex CLI settings apply. Permission requests are declined here too.
- Limits and status come from the CLIs and do not use up anything. For Claude that is `get_usage` in the control protocol and `~/.claude/sessions`, for ChatGPT `account/rateLimits/read` and the logs in `~/.codex/sessions`. **Some of these are internal and may change with any CLI update**, in which case limits or status can go missing until Notch is adapted.
- Codex does not record whether it is waiting for approval, so such a session counts as working.
- Notch takes over the volume keys so Windows does not show its own display as well. In full screen they belong to Windows again. The Windows brightness display cannot be suppressed.
- Settings and the log are in `%USERPROFILE%\.notch`.

## License

Copyright 2026 Yves Steinbach. Licensed under the [Apache License 2.0](LICENSE).

Notch is an independent project and is not affiliated with Anthropic, OpenAI, Apple or Microsoft. Claude, ChatGPT and other names and logos belong to their owners. Inspired by [Droppy](https://getdroppy.app/) for macOS.
