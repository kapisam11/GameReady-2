# Architecture

GameReady is a .NET 8 WPF desktop application. The preview keeps UI event handlers small and delegates Windows operations to service classes in Services.cs.

- Models.cs: data transfer models shown in the UI.
- SystemInfoService: WMI inventory and Windows/network metadata.
- PowerPlans: powercfg detection, duplicate prevention, activation and restore.
- GameModeSettings: current-user Game Mode preference backup/restore.
- AppInstaller: WinGet install and upgrade process orchestration.
- Startup: reversible current-user Run-key management.
- UserProcesses: visible user process enumeration and graceful close requests.
- GameAutomation: game process watcher.
- NetworkCheck: adapter, DNS and ICMP checks.
- SafeCleanup: bounded temporary-file cleanup.
- AppLog: best-effort local log writer.

## Design constraints

- Do not silently elevate the process.
- Avoid destructive or irreversible actions.
- Use ProcessStartInfo.ArgumentList rather than shell command concatenation.
- Treat WMI, registry, sensors, WinGet and Windows Settings as fallible and version-dependent.
- Preserve original state before changing it.
- Do not claim a setting was changed if Windows rejected the operation.
- Keep hardware-dependent features behind capability checks.
