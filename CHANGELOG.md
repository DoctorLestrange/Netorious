# Changelog

All notable changes to **Netorious** will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.2.3] - 2026-12-08

### Added
- **Direct Settings access from taskbar tray menu**: Added a **Settings...** entry directly inside the tray icon right-click menu so you can configure adapters, metrics, autostart, and UI options without first opening the main widget.
- **Hidden-owner dialog positioning**: When **Settings...** is opened from the tray while the main window is minimized, `OpenSettings` centers the dialog cleanly on screen with taskbar visibility, brings it to the foreground, and focuses the existing dialog cleanly if invoked again.
- **Event-driven network change wakeup**: Subscribed to `NetworkChange.NetworkAddressChanged` / `NetworkAvailabilityChanged` for immediate UI refresh on link/IP changes while reducing steady-state background polling to `5 s`.

### Fixed
- **Prevented background cache flushes & redundant WMI route writes**:
  - Restricted `ResolveAutoMetricTies` to IPv4 `0.0.0.0/0` `NetMgmt` routes (avoiding endless mismatch retries when IPv6 `RouterDiscovery` `::/0` routes exist) and stopped background `ProbeLoop` / silent startup sync from calling `FlushIpPathTable(0)` (`FlushIpPathTable` now runs only on explicit user switches or **Flush DNS**), preventing periodic OS-wide path/PMTU cache disruption.
  - Made `UpdateWmiInterfaceStore` idempotent (skipping `Put()` when `AutomaticMetric` and `InterfaceMetric` already match) and stopped `StartWorkers` from forcing unnecessary startup re-sync when a secondary adapter is disabled.
  - Scoped `AnyOtherDefaultIpv6Route` strictly to active physical adapters so VPN tunnels (e.g., Bitdefender VPN) or virtual interfaces do not trigger global IPv6 prefix-policy changes.
  - Guarded `ProbeAdapter` against probing gateway-less interfaces, reduced socket timeouts with `LingerOption(true, 0)`, wrapped `ProbeLoop` in exception-safe recovery, and joined worker/probe threads cleanly during `Dispose()`.

## [0.2.2] - 2026-12-08

### Fixed
- **"Other" button stale adapter display**:
  - Updated the main-screen **Other ▾** dropdown button (`ComputeLayoutRects` & `OnPaint`) to keep a clean, concise `"Other"` label alongside the dropdown chevron instead of retaining `"Other: <Adapter>"` text after an external adapter (such as USB RNDIS) is disconnected or unplugged.
  - Updated `ProbeLoop` to re-resolve `_other` and `OtherAlias` from the current physical adapter list so disconnected/unplugged extra adapters are cleared immediately from internal state and hover tooltips while the popup menu continues to populate live available adapters.

## [0.2.1] - 2026-12-08

### Fixed
- **Disconnected-adapter switch & multi-adapter metric tie fix**:
  - Added `NetworkEngine.CheckAdapterFastConnected` / `HasAnyDefaultRoute` validation before applying priority: selecting a disconnected, disabled, or no-gateway adapter (such as an unconnected Wi-Fi interface) no longer demotes active connected adapters down to `9999` or overwrites `ActiveSide` in `config.ini`; instead, Netorious keeps the current working connection intact and shows a status/tray notice (`"<Adapter> is not connected — staying on <Active>"`).
  - Staggered secondary interface metrics (`effectiveLo`, `effectiveLo + 10`, ...) across 3+ physical adapters so secondary connected interfaces (e.g., Ethernet vs. USB RNDIS) never share identical `9999` metrics and cause Windows `GetBestInterfaceEx` to flip unpredictably between them.
  - Added `NetworkEngine.ResolveAutoMetricTies` in **Auto** mode: when Windows' automatic speed buckets assign the exact same `InterfaceMetric` (e.g., `25`) to both a faster non-tether adapter (Gigabit Ethernet) and a USB tethering/RNDIS adapter (`426 Mbps`), Netorious keeps `AutomaticMetric = Enabled` on all interfaces and assigns a small secondary `RouteMetric` (`5`, `10`, ...) on the slower/tethered tied routes so Windows routing and Netorious' active display consistently prefer wired Gigabit Ethernet instead of flipping onto RNDIS.
  - Added monotonic `_switchEpoch` synchronization between `ProbeLoop`, `SwitchPriority`, and `ApplyModeInternal` (plus immediate `_other` probing and `_externalActiveAlias` refresh) so slow background probes can never overwrite newly switched UI state with stale active-adapter data, and ensured `Auto` status formatting remains consistent even when the active adapter is in the `Other` slot.

## [0.2.0] - 2026-12-08

### Added
- **Main-screen "Other" adapter switcher**: Added a compact **Other ▾** combo-box switcher next to **Auto** on the main widget so systems with 3+ physical connections (e.g., Ethernet, Wi-Fi, and USB Tethering) can switch directly to any additional adapter without editing Left/Right slots in **Settings** (`Show 'Other' adapter switcher on main screen` option added to **Settings** so users can hide it and keep the classic 2-card strip).
- **Tray single-click & all-adapters menu**: Clicking the system tray icon now opens/restores the main window directly on single left-click, and the tray right-click menu dynamically lists all detected physical adapters with live active checkmarks for one-click switching.
- **Always-accurate active connection display**: Continuously queries Windows' live routing choice (`GetBestInterfaceEx` IPv4/IPv6 + active link state) so the highlighted card/button and status line always reflect which adapter is actually carrying system traffic (rather than assuming the last clicked button won).

### Fixed
- **USB Tethering (RNDIS) / Ethernet switching fix**:
  - Updated `ApplyMetric` and `RestoreAutoMetric` to write both `ActiveStore` and `PersistentStore` in `MSFT_NetIPInterface`, preventing stale `9999` metrics in `PersistentStore` / Registry from sticking or leaking back into default routes.
  - Added `NormalizeDefaultRouteMetrics` on `0.0.0.0/0` and `::/0` (`MSFT_NetRoute`) so leftover non-zero `RouteMetric` values (e.g. `9999`, giving `TOTAL = 10024`) on the prioritized adapter are cleared to `0` (`TOTAL = 25`), and secondary metrics automatically stay above `Primary.InterfaceMetric + Primary.RouteMetric`.
  - Automatically unbinds `ms_tcpip6` temporarily on secondary adapters (e.g., Android RNDIS) when the prioritized adapter has no IPv6 `::/0` default route—and restores `ms_tcpip6` + `PrefixPolicy` defaults when switching back to the RNDIS adapter, **Auto**, or exiting—so dual-stack Happy Eyeballs browsers (`Chrome`, `Edge`, `Firefox`, `curl`) route completely over Ethernet instead of leaking over mobile IPv6.
  - Added live kernel route verification (`iphlpapi.dll` `GetBestInterfaceEx`) so Netorious reports an explicit route-override warning instead of falsely displaying `Priority` if Windows still selects another interface.
  - Automatically restores `Auto` metrics on replaced adapters when changing Left/Right slots in **Settings**.
- Fixed `Build.ps1` argument quoting so compiling via PowerShell 7 (`pwsh`) as well as Windows PowerShell 5.1 succeeds without `CS2021`.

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
