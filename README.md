# Service Manager

A small Windows system-tray app to start, restart and stop **groups of Windows services with one click**.

Development databases and tools (SQL Server, MySQL, PostgreSQL, MongoDB, Redis, Docker…) usually install as services that start with Windows and keep using memory and CPU all day. Service Manager lets you set them to start manually and turn them on from the tray only when you need them.

Built with .NET 10 and Windows Forms. Windows 10/11, x64.

---

## Contents

- [Features](#features)
- [Installation](#installation)
- [Using the tray menu](#using-the-tray-menu)
- [Configuration](#configuration)
- [Starting with Windows](#starting-with-windows)
- [Where settings are stored](#where-settings-are-stored)
- [Administrator rights](#administrator-rights)
- [Uninstalling](#uninstalling)
- [Troubleshooting](#troubleshooting)
- [Building from source](#building-from-source)
- [Releasing a new version](#releasing-a-new-version)
- [Project structure](#project-structure)

---

## Features

- **One tray icon for all your services.** Each menu entry (a *group*) contains one or more Windows services that are handled together.
- **Start, Restart, Stop** for each group, plus **Stop all** to free resources in one click.
- **Start order.** Services in a group start from top to bottom and stop from bottom to top, so dependencies are respected.
- **Live status.** The tray icon, each menu entry and each service show their current state, refreshed every 3 seconds.
- **Service picker.** Choose services from the list of those installed on the computer, with a search box.
- **Set startup type to Manual** in one click, so the services no longer start with Windows.
- **Start with Windows.** The app starts silently in the tray at sign-in; each group can optionally start its services at that moment.
- **Ready for SQL Server.** On first run, if the default SQL Server instance is installed, a *SQL Server* entry (SQL Server + SQL Server VSS Writer) is created for you.

### Status colours

| Colour | Meaning |
|--------|---------|
| 🟢 Green | All services of the group are running |
| ⚪ Grey | All services are stopped |
| 🟠 Orange | Some services are running, others are not |
| 🔵 Blue | Starting or stopping in progress |
| 🔴 Red | A service of the group is not installed on this computer |

The tray icon shows the combined state of all groups; hover over it to see a summary.

---

## Installation

1. Download `ServiceManager-Setup-<version>.exe` from the [Releases](../../releases) page.
2. Run it and follow the wizard. Options:
   - **Start Service Manager when I sign in to Windows** (recommended)
   - **Create a desktop shortcut**
3. At the end, Service Manager starts and its icon appears in the system tray. On Windows 11 it may be inside the hidden-icons area (`^`); drag it onto the taskbar to keep it visible.

The installer includes the .NET runtime: nothing else needs to be installed.

---

## Using the tray menu

Click the tray icon (left or right click) to open the menu:

```
● SQL Server  —  Running        ▸   Start
                                    Restart
                                    Stop
                                    ─────────────
                                    ● SQL Server (MSSQLSERVER)  —  Running
                                    ● SQL Server VSS Writer     —  Running
─────────────
Stop all
Configure…
─────────────
Exit
```

- **Start / Restart / Stop** act on all the services of the group, in order. Items that make no sense in the current state are greyed out.
- The lines under the separator show the status of each service; hover over them to see the service name and startup type.
- If an operation fails (for example a service is disabled, or does not respond within 2 minutes), a Windows notification explains why.

---

## Configuration

Open **Configure…** from the tray menu. Launching Service Manager again from the Start menu while it is running opens the same window.

**Left side: menu entries**

- **Add** creates a new entry, **Remove** deletes it (the Windows services themselves are not changed).
- **Up / Down** set the order of the entries in the tray menu.

**Right side: the selected entry**

- **Name:** the text shown in the tray menu.
- **Start these services automatically when Service Manager starts with Windows:** see [Starting with Windows](#starting-with-windows).
- **Services:** the list of services, with display name, service name, startup type and status.
  - **Add services…** opens the list of installed services. Type in the search box (e.g. `sql`, `mysql`, `postgres`), tick the services you want and click **Add**. They are added in the order you tick them.
  - **Remove** (or the Delete key) removes the selected services from the entry.
  - **Up / Down** change the start order.
  - **Set startup type to Manual** changes the selected services (or all services of the entry, if none is selected) so they no longer start automatically with Windows.

**Bottom**

- **Start Service Manager with Windows** turns automatic start at sign-in on or off.
- **Save** applies the changes immediately; **Cancel** (or Esc) discards them.

> **Tip:** to really save resources, set your development services to *Manual* with the button above, then start them from the tray when you need them.

---

## Starting with Windows

When **Start Service Manager with Windows** is on, the app starts at sign-in in the tray only, without opening any window.

At that moment, every entry with **Start these services automatically when Service Manager starts with Windows** ticked is started, one after the other. Entries without this option stay as they are until you start them from the menu.

This option applies only to starts at sign-in: opening the app by hand never starts services.

---

## Where settings are stored

| What | Where |
|------|-------|
| Menu entries and services | `%APPDATA%\ServiceManager\config.json` (e.g. `C:\Users\<you>\AppData\Roaming\ServiceManager\config.json`) |
| Start with Windows | Scheduled task **ServiceManager** in Task Scheduler |

The configuration file is plain JSON and can be edited or copied to another PC:

```json
{
  "Groups": [
    {
      "Name": "SQL Server",
      "Services": [ "MSSQLSERVER", "SQLWriter" ],
      "StartAtLogon": false
    }
  ]
}
```

`Services` contains **service names** (as shown in the *Service name* column, or in `services.msc` → Properties), not display names.

If the file cannot be read, Service Manager keeps a copy named `config.json.invalid`, warns you and starts with an empty configuration.

To open it:

```powershell
notepad "$env:APPDATA\ServiceManager\config.json"
```

---

## Administrator rights

Windows only allows administrators to start and stop services, so Service Manager always runs elevated.

- **At sign-in** it is launched by the scheduled task *ServiceManager* with highest privileges: **no UAC prompt** is shown.
- **When opened by hand** (Start menu, desktop shortcut) Windows shows the usual UAC prompt.

A normal *Run* registry key cannot be used for this: Windows skips programs that require elevation there.

---

## Uninstalling

Uninstall from **Settings → Apps → Installed apps → Service Manager**. The uninstaller closes the app and removes the scheduled task.

Your configuration in `%APPDATA%\ServiceManager` is kept, so reinstalling restores your entries. Delete that folder to remove it too. The startup type of your services is not changed back.

---

## Troubleshooting

**The tray icon is not visible.**
On Windows 11 it is probably in the hidden-icons area (`^` next to the clock). Drag it onto the taskbar, or enable it in *Settings → Personalization → Taskbar → Other system tray icons*.

**"… is disabled. Set its startup type to Manual…"**
Windows cannot start a disabled service. Use **Set startup type to Manual** in the configuration window.

**"… did not reach the Running state within 120 seconds."**
The service is slow or stuck. Check *Event Viewer → Windows Logs → Application/System* for errors from that service.

**An entry is red / "Not installed".**
A service of the entry no longer exists (e.g. it was uninstalled or renamed). Remove it from the entry.

**Stopping a service also stops other services.**
Windows stops services that depend on the one being stopped. This is expected.

**Service Manager does not start at sign-in.**
Open *Task Scheduler* and check that the task **ServiceManager** exists and points to the installed `ServiceManager.exe`. Turning **Start Service Manager with Windows** off and on again recreates it.

---

## Building from source

Requirements: [.NET 10 SDK](https://dotnet.microsoft.com/download), Windows.

```powershell
dotnet build
```

Running from Visual Studio or `dotnet run` asks for elevation, because the app manifest requires administrator rights.

### Local installer

Requires [Inno Setup 6](https://jrsoftware.org/isinfo.php):

```powershell
winget install JRSoftware.InnoSetup
```

```powershell
.\build.ps1 -Version 1.0.0
```

The app is published as a single self-contained `ServiceManager.exe` in `publish\`, and the installer is written to `dist\ServiceManager-Setup-1.0.0.exe`.

### App icon

`src/ServiceManager/Assets/app.ico` is generated by a script; run it again after changing the drawing:

```powershell
powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1
```

---

## Releasing a new version

Releases are built by GitHub Actions ([`.github/workflows/release.yml`](.github/workflows/release.yml)) when a version tag is pushed:

```powershell
git tag v1.2.3
```

```powershell
git push origin v1.2.3
```

The workflow:

1. takes the version from the tag (`v1.2.3` → `1.2.3`);
2. publishes the app with that version;
3. builds `ServiceManager-Setup-1.2.3.exe` with Inno Setup;
4. creates a GitHub release with the installer attached and auto-generated release notes.

Tags with a suffix, such as `v1.3.0-beta.1`, create a **pre-release**. Running the workflow by hand (*Actions → Release → Run workflow*) builds a test installer, available as a workflow artifact, without creating a release.

---

## Project structure

```
ServiceManager/
├─ .github/workflows/release.yml   GitHub Actions: build + installer + release from tag
├─ installer/ServiceManager.iss    Inno Setup script
├─ src/ServiceManager/
│  ├─ Program.cs                   Entry point, single instance, installer commands
│  ├─ TrayApplicationContext.cs    Tray icon, menu, status refresh, actions
│  ├─ ConfigForm.cs                Configuration window
│  ├─ ServicePickerForm.cs         "Add services" dialog
│  ├─ ServiceOperations.cs         Start/stop/query services, startup type
│  ├─ AppConfig.cs                 Configuration model and JSON storage
│  ├─ AutoStart.cs                 Scheduled task for start at sign-in
│  ├─ IconFactory.cs               Tray icon and status dots
│  └─ app.manifest                 Requires administrator rights
├─ tools/make-icon.ps1             Generates the app icon
├─ build.ps1                       Local build of the installer
└─ global.json                     Pins the .NET 10 SDK
```

### Command-line options

| Option | Used by | Effect |
|--------|---------|--------|
| `--autostart` | Scheduled task | Starts in the tray and starts the entries marked for sign-in |
| `--register-autostart` | Installer | Creates the startup task and exits |
| `--unregister-autostart` | — | Removes the startup task and exits |
