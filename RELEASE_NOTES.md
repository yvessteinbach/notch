## Notch 0.2.0

Notch has a new light blue icon and matching controls. Chat and settings now open just below the panel, keeping the current tab in view.

- **Agent usage** — See five-hour usage on the outer ring and weekly usage on the inner ring. Click through for percentages or retry a failed check. Claude usage checks now wait for the CLI to finish initializing.
- **Customization** — Open **Settings → Tabs and widgets** to hide tabs, add widgets or edit the grid. Hover cards and hover highlights have been removed.
- **Updates** — Notch checks the release list if GitHub’s latest-release endpoint returns 404. Failed installs offer a retry and a link to the releases page.

### Install or update

- **Mac** — Choose the arm64 DMG for Apple silicon or the x64 DMG for Intel. Drag Notch to Applications and eject the disk image.
- **Windows** — Quit Notch and run `Notch-windows-x64-Setup.exe`. Setup adds a Start menu shortcut and an uninstaller for your account.
- **Linux** — Extract `Notch-linux-x64.tar.gz` and run Notch.

Existing users can update from Settings. Mac and Windows ZIPs remain available for portable use. The Mac builds are locally signed and the Windows installer is unsigned. Use `SHA256SUMS` to verify your download.
