<p align="center">
  <img src="Netorious%20Logo%20Icon.svg" alt="Netorious Logo" width="96" />
</p>

# Netorious

**Instant one-click network adapter priority switcher for Windows 10 and Windows 11.**

If your PC has two network connections—such as Ethernet and Wi-Fi, two ISPs, or two routers—Windows buries adapter priority deep inside Control Panel and IPv4/IPv6 properties. **Netorious** puts a fast, compact, hardware-accelerated card on your desktop and in your system tray so switching your primary connection takes a single click.

---

## Highlights

- **Built for speed** — compiled directly to a compact standalone native `.NET` WinForms executable (`~500 KB` with embedded multi-resolution icons) and zero scripting runtime overhead. Opens in well under half a second and never blocks the UI thread.
- **Click-to-switch adapter cards** — click either card to make that adapter primary (`InterfaceMetric`), or click **Auto** to hand metric control back to Windows (`AutomaticMetric`).
- **Immediate route switching** — updates both IPv4 and IPv6 interface metrics and flushes the Windows DNS resolver cache and IP path/destination cache (`DnsFlushResolverCache` + `FlushIpPathTable`) so new connections switch right away.
- **Live connectivity & traffic** — each card continuously checks real internet reachability in the background via a socket bound directly to that adapter's IP (`1.1.1.1:443`, fallback `8.8.8.8:443`), displaying:
  - Status dot: **Green** (online), **Amber** (high latency ≥ 150 ms), **Red** (no internet), **Blue** (checking), **Grey** (no link)
  - Local IPv4 address and round-trip latency (`ms`)
  - Cumulative session/boot traffic (`↓` received / `↑` sent) and current interface metric
- **System tray integration** — minimize to the notification area, click the tray icon to open the window, or right-click to switch directly to any physical adapter, switch to Auto, flush DNS, or open **Settings...**.
- **Follows Windows theme & DPI** — adapts automatically to Windows dark or light mode (including live theme changes), uses native Windows 11 rounded corners, and scales cleanly across PerMonitorV2 DPI displays.
- **Single-instance** — launching `Netorious.exe` while it is already running surfaces the existing window.

---

## Interface Overview

```text
┌─────────────────────────────────────────────────────────────────┐
│ NETORIOUS                                                 ⚙   — │
│                                                                 │
│  ┌─────────────────────────┐     ┌─────────────────────────┐    │
│  │ Realtek 2.5G          ⚙ │     │ TP-Link Wi-Fi         ⚙ │    │
│  │ ● 192.168.1.50     18ms │     │ ● 10.0.0.42        45ms │    │
│  │ ↓1.54 GB ↑152MB  Primary│     │ ↓210 MB ↑18 MB     9999 │    │
│  └─────────────────────────┘     └─────────────────────────┘    │
│                                                                 │
│        [ Auto ]    [ Other | ▾ ]    [ ⇄ Swap ]   [ Flush DNS ]   │
│                 Priority: Realtek 2.5G (25 / 9999)              │
└─────────────────────────────────────────────────────────────────┘
```

### Controls

- **Adapter Cards**: Click a card to prioritize it (the currently active Windows adapter is always highlighted live). Hover to see the full Windows interface name and hardware description. Click the card's **⚙** icon to open its classic Windows **Adapter Properties** window (`ncpa.cpl`).
- **Auto**: Restores Windows automatic metrics (`AutomaticMetric = Enabled`) across physical adapters.
- **Other ▾**: Quick dropdown switcher next to **Auto** to connect directly to a 3rd+ physical adapter (e.g., USB Tethering) without changing your main Left/Right cards (can be shown or hidden in **Settings**).
- **⇄ Swap**: Swaps the Left and Right card positions.
- **Flush DNS**: Clears the Windows DNS resolver cache instantly.
- **— Minimize** (header): Hides the window to the system tray (single-click the tray icon or right-click **Show Netorious** to restore).
- **⚙ Settings** (header or tray right-click **Settings...**):
  - Choose which two physical adapters occupy the **Left** and **Right** slots (helpful on systems with 3+ physical NICs).
  - Toggle **Show 'Other' adapter switcher on main screen** to keep the compact 3-button layout or show the 4th **Other ▾** selector.
  - Customize **Priority** and **Secondary** metrics (defaults: `25` and `9999`).
  - Toggle **Start elevated with Windows** (creates a Task Scheduler logon task with highest privileges that starts minimized in the system tray at login without a UAC prompt).
  - Click **Exit** (bottom-left of Settings) to quit Netorious completely (also available via **Tray → Exit**).

---

## Requirements

- Windows 10 or Windows 11
- At least two physical network adapters
- Administrator privileges (requested automatically via UAC manifest; required by Windows to change interface metrics and register elevated scheduled tasks)

---

## Quick Start

1. Download **`Netorious-v0.2.3-win-setup.exe`** (Windows installer), **`Netorious.exe`** (standalone portable executable), or **`Netorious-v0.2.3-win.zip`** from the [GitHub Releases](../../releases/latest) page (optional: verify against `SHA256SUMS.txt`).
2. Double-click **`Netorious.exe`** and accept the UAC elevation prompt.
3. Drag the card anywhere on screen (defaults to the bottom-right corner above the taskbar), click **—** to hide it to the system tray, or use **⚙ Settings → Exit** (or **Tray → Exit**) to close the app.

Settings are persisted to `%APPDATA%\Netorious\config.ini`. If upgrading from an older `Netorious` JSON config, existing adapter selections and metrics are migrated automatically.

---

## How It Works & Practical Notes

- **How priority switching works**: Netorious updates `InterfaceMetric` and `AutomaticMetric` on `MSFT_NetIPInterface` (`root\StandardCimv2`, falling back to `iphlpapi.dll` `SetIpInterfaceEntry` if needed), then clears `DnsFlushResolverCache` and `FlushIpPathTable`.
- **Existing connections stay open**: Changing interface metrics affects all **new** connections immediately without interrupting already-established TCP sockets (active downloads, calls, or streams). Reconnect an app if you want its existing socket to move to the newly prioritized adapter.
- **VPN metric rule (`10–30`)**: VPN virtual tunnels typically use a low metric (around `5`). Keep your Priority metric in the `10–30` range (default `25`) rather than `1`, otherwise physical adapters can override your VPN tunnel.
- **Shared gateway / router**: If both adapters connect to the same router/ISP, external IP lookup sites will show the same public IP regardless of which adapter is active—check the source IP in [Diag-Net.ps1](Diag-Net.ps1) to confirm which NIC is carrying traffic.
- **Manual switcher by design**: Netorious switches priority only when you choose, and never auto-fails over behind your back.
- **SmartScreen notice**: `Netorious.exe` is unsigned, so Windows SmartScreen may show an unknown publisher warning on first launch (*More info → Run anyway*). You can audit [Netorious.cs](Netorious.cs) and compile locally in under two seconds using `Build.bat`.

---

## Building from Source

Netorious is a single-file C# WinForms application built using the `.NET Framework 4.x` compiler (`csc.exe`) included with every Windows 10/11 installation—**no Visual Studio, .NET SDK, or package downloads required**.

1. Close Netorious if running (**⚙ Settings → Exit** or **Tray → Exit**).
2. Double-click **`Build.bat`** (or run `powershell -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1`) to generate `Netorious.exe` locally (excluded from git via `.gitignore`, and built automatically for Releases).

### Repository Files

```text
Netorious/
├── .github/
│   ├── ISSUE_TEMPLATE/
│   │   ├── bug_report.yml
│   │   └── feature_request.yml
│   ├── workflows/
│   │   ├── ci.yml
│   │   └── release.yml
│   └── PULL_REQUEST_TEMPLATE.md
├── .gitattributes
├── .gitignore
├── Build.bat
├── Build.ps1
├── CHANGELOG.md
├── CONTRIBUTING.md
├── Diag-Net.ps1
├── LICENSE
├── Netorious Logo Icon with Background.svg
├── Netorious Logo Icon.svg
├── Netorious Windows Icon.ico
├── Netorious.cs
├── Netorious.iss
├── Netorious.manifest
└── README.md
```

| File | Purpose |
|------|---------|
| [Netorious.cs](Netorious.cs) | Complete C# application source (UI, probe loop, metric switcher, tray, settings) |
| [Netorious.manifest](Netorious.manifest) | Embedded UAC admin, PerMonitorV2 DPI, and Windows 10/11 manifest |
| [Netorious Windows Icon.ico](Netorious%20Windows%20Icon.ico) | Multi-resolution application and system tray icon (`16×16` to `256×256`) |
| [Netorious Logo Icon.svg](Netorious%20Logo%20Icon.svg) / [with Background](Netorious%20Logo%20Icon%20with%20Background.svg) | Lossless vector logo assets |
| [Build.ps1](Build.ps1) / [Build.bat](Build.bat) | Compiles standalone `Netorious.exe` with `Netorious Windows Icon.ico` using built-in `csc.exe` |
| [Netorious.iss](Netorious.iss) | Inno Setup 6 Windows installer script (used by automated releases) |
| [Diag-Net.ps1](Diag-Net.ps1) | Optional read-only PowerShell routing and connection diagnostics script |
| [CHANGELOG.md](CHANGELOG.md) | Release history (`v0.2.3`) |
| [CONTRIBUTING.md](CONTRIBUTING.md) | Build environment, coding constraints, and pull request guidelines |
| [.github/workflows](.github/workflows) | GitHub Actions CI (`ci.yml`) and automated Release (`release.yml`) workflows |

---

## Network Diagnostics

If traffic still appears to route through an unexpected interface, run the read-only diagnostic script (no admin rights required):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Diag-Net.ps1
```

It reports physical adapters, IPv4/IPv6 metrics, active and persistent `0.0.0.0/0` routes, Windows `Find-NetRoute` selection for `8.8.8.8` / `1.1.1.1`, and live TCP connections, saving a copy to `Diag-Net.txt`.

---

## License

This project is licensed under the **MIT License** — see [LICENSE](LICENSE) for details.
