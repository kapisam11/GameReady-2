# GameReady

**Windows 11 gaming-PC setup and performance utility** · C# · WPF · .NET 8 · x64

GameReady is an open-source desktop application for preparing and managing a Windows gaming PC. It focuses on transparent, reversible operations and does not promise unmeasured FPS gains.

> **Development status: early preview (0.3.1).** The source and Windows build workflow are committed. CI builds the self-contained Windows x64 app; real hardware testing is still required before this should be considered release-ready.

## New in 0.4.0

SET UP MY PC now runs restore point, power plan, app install, app upgrade and Windows updates, and continues after restarts. Targets .NET 10 (build with the .NET 10 SDK).

## Implemented

- Dark WPF interface with Dashboard, PC Setup, Updates, Drivers, Performance, Startup Manager, Background Apps, Gaming Automation and Settings.
- WMI inventory: CPU/GPU names, GPU driver version, motherboard, BIOS, Windows build, RAM, fixed-drive capacity and active network adapter.
- Best-effort CPU/GPU utilization and RAM refresh every five seconds, CPU clock where WMI exposes it, and ACPI thermal-zone reading where Windows exposes it. ACPI readings are not represented as CPU-specific temperatures.
- Ultimate Performance detection/creation. Existing plans are checked first; the generated GUID is captured and the original active plan is backed up. If the template is unsupported, the app tries the built-in High Performance plan instead.
- Current-user Game Mode registry preference backup and restore.
- WinGet installation of Steam, Epic Games Launcher, Discord, WinRAR (RARLab.WinRAR), OBS Studio, PowerToys, HWiNFO64, CrystalDiskInfo, Visual C++ x64/x86 runtimes, .NET Desktop Runtime 8, VLC and Everything.
- Existing WinGet packages are checked before install to avoid duplicate installation attempts.
- WinGet application updates through upgrade --all.
- Windows Update Agent COM integration to scan, download and install applicable software updates; optional driver updates are opt-in. The app reports restart requirements and never restarts automatically.
- Signed Plug-and-Play driver inventory for display, system, audio, network and Bluetooth device classes. This reports installed versions; it does not claim to determine whether each is the latest.
- Windows Storage provider health summary where available, plus read-only NTFS TRIM configuration query and a link to Windows Optimize Drives.
- Expanded optional setup catalog: Battle.net, EA app, Ubisoft Connect, GOG GALAXY, Playnite, Firefox, Chrome, ShareX, Notepad++, PowerShell 7, Git and HandBrake.
- GPU vendor download buttons open official NVIDIA, AMD and Intel support pages. These are manual because hardware compatibility and driver selection need user review. Hardware tuning utilities are outside GameReady's optimization scope.
- Current-user Run-key startup inventory; disabling renames and retains the registry value for restoration. Current-user Startup-folder shortcuts can also be disabled by moving them into a reversible backup; all-users entries are read-only. Non-Microsoft scheduled tasks are inventoried read-only, with Windows Task Scheduler used for advanced changes.
- Visible user-app enumeration with graceful close requests only. Protected Windows/security/driver/anti-cheat processes are excluded.
- Optional game-process watcher that activates the performance profile on launch and restores the original profile when the watched game exits. Keep GameReady open while using automation.
- Network adapter, DNS and ICMP ping diagnostics.
- Weekly safe maintenance scheduling through Windows Task Scheduler (Sunday 03:00, interactive current-user task) with a remove-schedule action; it runs the same narrow TEMP cleanup and displays a completion summary. Non-Microsoft scheduled tasks can be reviewed in a read-only list.
- Windows System Restore point creation through a separately UAC-elevated PowerShell process; the user explicitly confirms before the elevation prompt.
- Display mode and HAGS preference diagnostics, per-game executable shortlist, and a shortcut to Windows per-app GPU preference settings. GameReady leaves VRR/HAGS/per-game preference decisions to Windows and the GPU driver.
- Live CPU/GPU usage history chart for the most recent five minutes, where Windows counters are available.
- Microsoft Store updates page shortcut.
- Confirmed cleanup of files older than seven days directly inside the current user's TEMP folder (no recursive folder deletion).
- Windows Settings links for Windows Update, optional driver updates, update history, startup apps and graphics preferences.
- Local logs under %LOCALAPPDATA%\GameReady\Logs.

## Build on Windows 11

Requirements:
- Windows 11 x64
- .NET 8 SDK
- WinGet / App Installer (for application install and update features)

From PowerShell in the repository root:

    dotnet restore .\src\GameReady\GameReady.csproj
    dotnet build .\src\GameReady\GameReady.csproj -c Release
    dotnet publish .\src\GameReady\GameReady.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o .\artifacts\GameReady

Run .\artifacts\GameReady\GameReady.exe.

## GitHub Actions

Every push and pull request builds the WPF app on windows-latest and publishes a self-contained win-x64 artifact. Open the Actions tab, select the latest successful workflow run, and download the GameReady-win-x64 artifact.

## Safety model

- Runs as the signed-in user (asInvoker); it does not automatically request administrator rights.
- Does not disable Defender, Firewall, Windows Update or essential services.
- Does not modify BIOS/UEFI, firmware, voltage, fan curves or overclock settings.
- Does not kill processes forcibly; only visible user apps can receive a normal close request.
- Does not delete personal files, saved games, downloads or folders.
- Does not silently restart Windows or install BIOS/firmware updates.
- Power-plan, Game Mode and GameReady-managed startup changes have restore paths.
- Review installer prompts and save work before requesting apps to close.

## Current limitations

| Area | Status |
|---|---|
| CPU/GPU names, board, BIOS, Windows, RAM, drive space | Implemented through WMI / Windows APIs |
| CPU/GPU utilization | Best-effort WMI counters; availability varies |
| Hardware temperatures and clock speeds | Incomplete; hardware sensor support is vendor-specific |
| GPU/chipset/audio/LAN/Wi-Fi driver matching | Opens Windows Update/vendor pages; no universal driver resolver |
| Windows Update scan/download/install orchestration | Windows Update Agent COM; explicit user action; optional driver inclusion; no automatic restart |
| WinGet application updates | Implemented for WinGet-managed packages |
| Microsoft Store updates | Opens the Store's Downloads and updates page; installation remains user-controlled |
| Refresh rate, VRR, HAGS and per-game GPU preference | Read-only WMI display mode / HAGS preference summary, saved game executable list and Windows Settings shortcut; actual per-app selection remains in Windows |
| Physical-disk health / TRIM / Optimize Drives | Windows Storage provider where available; fsutil TRIM query; native Optimize Drives UI. SMART detail varies by device/provider |
| Maintenance scheduling | Weekly safe TEMP cleanup task implemented; completion dialog shown in the signed-in interactive session. It does not run if the PC is asleep or the user is signed out at the scheduled time. |
| Restore point creation | UAC-elevated Windows System Restore point request; actual availability depends on System Protection and Windows policy |
| Performance graphs | Five-minute CPU/GPU utilization chart where WMI counters are exposed; vendor thermal alarms remain unsupported |
| Installer activity history | Local timestamped WinGet action/result/output history; old/new package version parsing is not guaranteed |\n| Firmware / BIOS updates | Deliberately not automated |

The app reports limitations rather than fabricating sensor data or claiming a driver is current without a reliable source.

## Repository layout

    src/GameReady/
      App.xaml
      MainWindow.xaml
      Models.cs
      Services.cs
    .github/workflows/windows-build.yml
    docs/

## Contributing

Issues and pull requests are welcome. Include Windows version/build, hardware model, exact steps and relevant redacted logs. Never attach passwords, product keys or private account data.
