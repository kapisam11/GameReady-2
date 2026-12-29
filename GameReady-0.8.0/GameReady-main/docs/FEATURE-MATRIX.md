# Feature matrix

This page distinguishes working features from planned work. A navigation item is not evidence that an unimplemented capability is active.

## Implemented in 0.3.1

- WMI hardware inventory: CPU/GPU names, GPU driver, board, BIOS, Windows build, RAM and fixed-drive capacity.
- Best-effort CPU/GPU utilization and RAM telemetry refreshed every five seconds, CPU clock where WMI exposes it, and ACPI thermal-zone reading where Windows exposes it.
- Active power-plan lookup.
- Ultimate Performance lookup/creation with duplicate prevention, generated GUID capture and original-plan backup; High Performance fallback when the template is unsupported.
- Current-user Game Mode registry preference backup and restore.
- WinGet package install and bulk upgrade.
- Windows Update Agent scan/download/install for software updates, with optional driver inclusion, per-update result codes and reboot-required reporting. No automatic restart.
- Signed PnP driver inventory for display, system, media, network and Bluetooth classes.
- Physical disk health via Windows Storage provider where exposed; read-only TRIM configuration query and Optimize Drives launcher.
- Expanded optional app catalog including additional game launchers, game library manager, browsers, capture and developer utilities.
- Current-user Run-key startup inventory and reversible disable/restore; current-user Startup folder shortcuts can be moved to a reversible backup, common Startup entries are read-only, and non-Microsoft scheduled tasks are inventoried read-only. Current-user Startup-folder items are reversible; all-users entries are read-only.
- Visible user-process inventory and graceful close request.
- Game process watcher with serialized activation/restore transitions, partial-failure handling and restore-on-exit.
- Network adapter and DNS inventory plus ICMP reachability check.
- Narrow temporary-file cleanup with explicit confirmation.
- Native Windows Settings links, file-based logs and a local WinGet transaction history (action, package, exit code and output).
- Weekly interactive safe TEMP maintenance task with explicit scheduling/removal and completion dialog; non-Microsoft scheduled tasks have a read-only inventory.
- UAC-confirmed System Restore point creation request.
- WMI display mode/HAGS preference summary, per-game executable shortlist and Windows graphics settings shortcut.
- Five-minute CPU/GPU utilization history chart where counters are available.
- Microsoft Store updates page shortcut.

## Planned / not implemented

- Reliable sensor telemetry, charts and thermal warnings across all CPU/GPU vendors.
- Windows Update restart continuation after a user-initiated reboot; users must reopen GameReady and rescan.
- Automatic latest-driver matching by hardware ID and manufacturer download verification; current inventory is read-only.
- Microsoft Store update orchestration.
- Scheduled-task inventory is read-only; advanced task enable/disable management remains in Windows Task Scheduler. All-users startup folder entries remain read-only.
- Direct per-game GPU preference writes, VRR capability probing and HAGS changes; Windows Settings remains the authority.
- Detailed vendor SMART attributes and automated health alerting; Windows Storage health may not expose full drive telemetry.
- Background toast notifications for maintenance (completion is currently shown in an interactive message dialog).
- Programmatic verification that a restore point is visible in System Protection.
- Structured old/new package-version comparisons; WinGet console output varies by package source and is not a stable version-history API.

A feature moves to implemented only after code, error handling and Windows test coverage are in place. Windows Update and hardware-provider behavior still need physical Windows 11 validation across different PCs.
