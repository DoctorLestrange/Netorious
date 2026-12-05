# Changelog

All notable changes to **Netorious** will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.1.0] - 2026-12-05

### Added
- Native C# 5 / WinForms (`AnyCPU`) standalone application compiled directly with the Windows built-in `.NET Framework 4.x` compiler (`Build.ps1` / `Build.bat`).
- Instant one-click adapter priority switching (`Left`, `Right`, `Auto`) with real-time `IPHelper` TCP probe status (`ONLINE` / `OFFLINE`), latency (`ms`), and live download/upload throughput.
- Compact header bar with **Settings** (`⚙`) and **Minimize to Tray** (`—`), plus an **Exit** button inside **Settings** and **System Tray** context menu (`Show / Hide`, `Left`, `Right`, `Auto`, `Exit`).
- Adapter quick actions: **Adapter Properties** (`ncpa.cpl` shortcut per card), **Swap** (`⇄`), and **Flush DNS**.
- Persistent settings dialog for adapter slot assignment, custom priority/secondary interface metrics (defaults `25` / `9999`), and elevated Task Scheduler autostart (**Start elevated with Windows**).
- Single-instance mutex with IPC wakeup when launching a second instance.
- Automated GitHub Actions CI (`ci.yml`) and tag/manual release (`release.yml`) workflows packaging `Netorious.exe`, `Netorious-v0.1.0-win.zip`, `Netorious-v0.1.0-win-setup.exe` (Inno Setup 6 installer), and `SHA256SUMS.txt`.
