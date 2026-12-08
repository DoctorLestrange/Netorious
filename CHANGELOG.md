# Changelog

All notable changes to **Netorious** will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.1.3] - 2026-12-08

### Fixed
- **USB Tethering (RNDIS) / Ethernet switching fix**:
  - Updated `ApplyMetric` and `RestoreAutoMetric` to write both `ActiveStore` and `PersistentStore` in `MSFT_NetIPInterface`, preventing stale `9999` metrics in `PersistentStore` / Registry from sticking or leaking back into default routes.
  - Added `NormalizeDefaultRouteMetrics` on `0.0.0.0/0` and `::/0` (`MSFT_NetRoute`) so leftover non-zero `RouteMetric` values (e.g. `9999`, giving `TOTAL = 10024`) on the prioritized adapter are cleared to `0` (`TOTAL = 25`), and secondary metrics automatically stay above `Primary.InterfaceMetric + Primary.RouteMetric`.
  - Automatically unbinds `ms_tcpip6` temporarily on the secondary adapter (e.g., Android RNDIS) when the prioritized adapter has no IPv6 `::/0` default route—and restores `ms_tcpip6` + `PrefixPolicy` defaults when switching back to the RNDIS adapter, **Auto**, or exiting—so dual-stack Happy Eyeballs browsers (`Chrome`, `Edge`, `Firefox`, `curl`) route completely over Ethernet instead of leaking over mobile IPv6.
  - Added live kernel route verification (`iphlpapi.dll` `GetBestInterface`) so Netorious reports an explicit route-override warning instead of falsely displaying `Priority` if Windows still selects the secondary interface.
  - Automatically restores `Auto` metrics on replaced adapters when changing Left/Right slots in **Settings**.

## [0.1.2] - 2026-12-06

### Fixed
- **Instant first UI render (`< 450 ms` warm launch instead of `5–10 s`)**: Eliminated the `5–10 s` first-paint delay on both manual launch and tray **Show Netorious** by replacing GDI+ `System.Drawing.Font` usage in `MainForm.OnPaint` (which triggered a ~5 s Windows `GdipCreateFontFamilyFromName` font enumeration stall on first paint) with cached Win32 `HFONT` handles and a single batched `user32.DrawText` ClearType pass.
- Added silent background `System.Drawing.Font` pre-warming off the UI thread so opening **Settings** also stays responsive without delaying the main window.

## [0.1.1] - 2026-12-05

### Fixed
- **Silent autostart in system tray**: Launching Netorious automatically with Windows (`--tray` argument registered in Task Scheduler) now starts minimized in the Windows system tray notification area instead of opening the desktop window on every login.
- Existing `Start elevated with Windows` tasks are automatically updated to pass `--tray` on the next launch.
- Fixed Inno Setup post-install **Launch Netorious** (`CreateProcess failed; code 740`) by launching with `runascurrentuser`.

## [0.1.0] - 2026-12-05

### Added
- Native C# 5 / WinForms (`AnyCPU`) standalone application compiled directly with the Windows built-in `.NET Framework 4.x` compiler (`Build.ps1` / `Build.bat`).
- Instant one-click adapter priority switching (`Left`, `Right`, `Auto`) with real-time `IPHelper` TCP probe status (`ONLINE` / `OFFLINE`), latency (`ms`), and live download/upload throughput.
- Compact header bar with **Settings** (`⚙`) and **Minimize to Tray** (`—`), plus an **Exit** button inside **Settings** and **System Tray** context menu (`Show / Hide`, `Left`, `Right`, `Auto`, `Exit`).
- Adapter quick actions: **Adapter Properties** (`ncpa.cpl` shortcut per card), **Swap** (`⇄`), and **Flush DNS**.
- Persistent settings dialog for adapter slot assignment, custom priority/secondary interface metrics (defaults `25` / `9999`), and elevated Task Scheduler autostart (**Start elevated with Windows**).
- Single-instance mutex with IPC wakeup when launching a second instance.
- Automated GitHub Actions CI (`ci.yml`) and tag/manual release (`release.yml`) workflows packaging `Netorious.exe`, `Netorious-v0.1.0-win.zip`, `Netorious-v0.1.0-win-setup.exe` (Inno Setup 6 installer), and `SHA256SUMS.txt`.
