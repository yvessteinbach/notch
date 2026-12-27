# Security

Please report vulnerabilities privately through [GitHub security advisories](https://github.com/yvessteinbach/notch/security/advisories/new), not in a public issue. Only the latest version receives fixes.

What Notch has access to, as a starting point:

- **Clipboard:** the history stays in memory and is never written to disk. Content that password managers mark as private is skipped.
- **Claude and Codex:** Notch starts the CLIs you installed, with your login. It never approves a permission request, and it reads their session files to show the status.
- **Files:** the shelf stores paths only. Settings and the log are in `.notch` in your user folder.
- **Network:** Notch itself only downloads album covers from addresses the music player provides, and releases of this repository from GitHub. There is no telemetry.
- **Updates:** installed only after a click, and only if the download matches the SHA-256 checksum GitHub gives for it. Releases have no signature of their own, so whoever can publish a release here can update Notch.
