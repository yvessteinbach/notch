# Contributing

Bug reports, ideas and pull requests are welcome. For larger changes, please open an issue first so we can agree on the direction.

The most useful help right now is **trying Notch on a real macOS or Linux desktop** and reporting what does not work.

## Getting started

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and nothing else.

```sh
git clone https://github.com/yvessteinbach/notch.git
cd notch
dotnet tool restore

# Windows
dotnet run -f net10.0-windows10.0.19041.0 -- --data dev
# macOS and Linux
dotnet run -f net10.0 -- --data dev
```

`--data FOLDER` runs a second, independent Notch with its own settings, next to the one you use every day.

## Where things are

| Folder | Content |
|---|---|
| `src/App` | Start, tray icon, settings, log, shared styles |
| `src/Window` | The notch window, with one file per page or feature |
| `src/Features` | Logic without interface: shelf, clipboard, timer, widget grid |
| `src/Agents` | Conversations, limits and status of Claude and Codex |
| `src/Controls` | Custom drawn controls, icons, Markdown, animations |
| `src/Platforms` | Everything that comes from the operating system |
| `src/Localization` | Translations |
| `src/Testing` | Self-test and screenshots |

`Platform` is the only place that talks to the operating system. What a system cannot do keeps the default from there, so a feature is missing instead of breaking.

## Self-test

```sh
dotnet run -c Release -f net10.0 -- --selftest out
```

This checks the logic and renders every state to `out` as an image, without opening a window. The result is in `out/result.txt`. On Windows, use the framework `net10.0-windows10.0.19041.0`.

| Option | Effect |
|---|---|
| `--only NAME,NAME` | Runs some parts only: `shelf`, `clipboard`, `focus`, `music`, `board`, `resize`, `pointer`, `sizes`, `limits`, `chat`, `hud`, `battery`, `language`, `camera`, `updates`, `tips`, `notices`, `unix`, `clis`. Parts use separate folders, so different ones can run at the same time |
| `--only release` | Run from a packaged build to download and verify the latest public release. On Mac and Windows, the test uses temporary installation paths and never launches downloaded code. |
| `--claude`, `--chatgpt` | Also holds a real conversation with that CLI. **This uses up some of your limit** |
| `--drawn-icons` | Draws the icons used on macOS and Linux, on Windows too |
| `--sound` | Only draws the sound wave from the real audio level. Music has to be playing |

`clis` asks the installed CLIs for their limits, so they need to be signed in. A CLI that is not installed is skipped.

## Style

[CSharpier](https://csharpier.com/) formats the code, and the build fails on warnings:

```sh
dotnet csharpier format .
```

Comments explain why something is the way it is, not what the next line does.

## Add a language

English is the source language and is written directly in the code. Every other language is a table keyed by the English text.

1. Copy `src/Localization/Lang.German.cs` and translate the values.
2. Register the table in `Known` in `src/Localization/Lang.cs`.

The self-test reports texts that have no German translation, so new texts need one there.

## Pictures in the README

They are rendered with sample data, not captured. After a visible change:

```sh
dotnet run -c Release -f net10.0 -- --screenshots shots pages
dotnet run -c Release -f net10.0 -- --screenshots shots demo
python3 scripts/make-demo.py shots   # needs Pillow
```

Then copy the changed pictures from `shots` to `docs`.

## Releases

Update `RELEASE_NOTES.md` and set `<Version>` in `Notch.csproj`, then push a matching tag such as `v0.2.0`. GitHub Actions tests the release, builds all seven packages and creates a draft with the release notes and `SHA256SUMS`. Once you publish it, Notch finds it the next time it starts.

The names of the files are part of the update: `UpdatePackage` in each platform looks for them, and GitHub provides the checksum. Do not rename them, and do not change what `--updated` does, because older versions start the new one with it.

By contributing you agree that your work is licensed under the [Apache License 2.0](LICENSE).

### Build installers locally

On macOS, install `dmgbuild==1.6.5` in an activated Python virtual environment and run `sh scripts/package-mac.sh arm64` or `sh scripts/package-mac.sh x64`. The script verifies the app signature and disk image.

On Windows, install NSIS 3 and run `./scripts/package-windows.ps1` in PowerShell. Both scripts write the installer and the updater ZIP to `dist/`.

To regenerate application and installer artwork from `assets/notch.svg`, run `swift scripts/branding.swift` from the repository root on macOS. The shared UI accent is `App.BrandColor`.
