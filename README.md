# AORUS Control

**English · [Русский](README.ru.md)** · [Releases](https://github.com/VKambulov/aorus-control/releases) · [Changelog](CHANGELOG.md)

A Windows tray utility for the **AORUS 15X ASF**. Set fan curves, charging limits and white lighting without keeping Gigabyte Control Center (GCC) open.

> **v1.1.0 · Windows x64 · .NET Framework 4.8 · administrator privileges**
> Reference laptop: AORUS 15X ASF, BIOS **FB13**. Other BIOS versions are unverified. This is not a general AORUS utility. Do not bypass the model check or flash a BIOS just to use this app.

![Main window in English with simulated values](screenshots/main-en.png)

## Before you start

**Normal mode writes to hardware.** Controls can take effect immediately. Valid saved settings can be reapplied at launch, on AC/battery changes and after sleep. Fan curves, GPU power and external CPU profiles can affect temperatures, system stability and battery life. Start with Normal, monitor temperatures and RPM, and stop the workload if cooling looks wrong. If necessary, exit this app and restore manufacturer defaults in GCC. Exiting alone is not a reset.

Keep GCC installed for its drivers, WMI provider and vendor components. Close `GCC.exe` and OpenRGB and prevent them from starting alongside this app. No vendor binaries or ThrottleStop are bundled. This is an independent project, not endorsed by Gigabyte, NVIDIA or TechPowerUp.

## Install and verify

1. Check **System Model** and **BIOS Version** in `msinfo32`. Download `AorusControl.exe` and `SHA256SUMS.txt` from the **same** release. Do not run an untrusted binary. This build is unsigned; Windows may warn you.
2. Open PowerShell in the download folder and verify both files:

```powershell
$expected = (Get-Content .\SHA256SUMS.txt -Raw).Trim()
$actual = (Get-FileHash .\AorusControl.exe -Algorithm SHA256).Hash.ToLowerInvariant()
if ($expected -cne "$actual  AorusControl.exe") { throw 'SHA-256 mismatch' }
'OK'
```

Stop on any error. A matching hash checks integrity, not publisher identity.

3. Copy the verified EXE to a dedicated administrator-protected directory such as `C:\Program Files\AorusControl\`. No installer is required. For a preview, run `.\AorusControl.exe --dry-run` from there. This simulates controls without hardware writes. Exit via the tray before starting normally.
4. Start the EXE normally and review the UAC prompt. Check hardware status before changing settings. Enable **⚙ → Start with Windows** only after testing manually. It uses a logon task named `AorusControl`; closing the window is not the same as **tray → Exit**.
5. **⚙ → Язык / Language**: Auto follows Windows (Russian for ru, English otherwise). A manual choice takes effect next launch. Profile names and system error text can retain their original language.

## Everyday use

- **Fans:** Quiet, Normal, Gaming, Turbo or up to six custom curves. Drag points in the editor. The curve below is an illustration, not a recommended thermal profile.
- **Power:** choose a Windows power plan, NVIDIA Dynamic Boost and a 60%, 80% or 100% charge limit. These are not GCC CPU overclocking profiles.
- **Lighting:** white keyboard and rear light, independent brightness, optional keyboard timeout after one minute without typing.
- **Monitoring:** CPU, GPU, fans and RAM. Display polling pauses when hidden or minimized. **Fn diagnostics** reports signals; it does not remap keys. Laptop firmware may still react.

![Fan curve editor with sample data](screenshots/fan-curve-en.png)

### AC, battery and ThrottleStop

![Power settings with example profiles](screenshots/power-en.png)

Open **⚙ → Power and ThrottleStop**. With separate profiles enabled, the columns override temporary main-window changes on the next automatic apply. Charge limit and keyboard timeout stay shared. **Save** defers application until the next event; **Save and apply** requests it now. Reapplication after sleep is optional.

ThrottleStop is optional. **Keep current** does not switch its profile or disable its own automation. Only the pinned TechPowerUp **9.7.3.0 x64** binary is accepted. Choose its trusted local EXE under ⚙ and start it yourself or enable the launch option. Check all four profiles and its own AC/Battery rules first. The app selects an existing button and checks the selection, not actual CPU limits. It does not edit the INI.

## Update, rollback and removal

- **Update:** download and verify first. Exit via the tray. Back up the previous EXE and `%LOCALAPPDATA%\AorusControl` privately. Replace the EXE at the same path; start manually and verify settings and startup. Disable startup before moving the executable; re-enable it at the new path.
- **Rollback:** exit, restore the matching previous EXE and settings backup, then start manually. Keep the newer backup separate.
- **Uninstall:** restore desired hardware settings first. Turn off **Start with Windows**, exit via the tray and verify the logon task is gone. Remove only this app's EXE and shortcuts. Optionally remove its local data after keeping any needed backups. Do not delete GCC drivers or ThrottleStop.

## Known limitations

- A successful fan command is not proof of actual RPM. On FB13, `SetNvThermalTarget` can fail independently. Check the fan tooltip and log; Quiet also shows a warning. Do not ignore actual fan failures.
- Charge readback can distinguish limited from full, not 60% from 80%. Unavailable telemetry is not zero. Available plans and Fn signals depend on the machine.
- On missing or invalid settings with no valid backup, automatic restore stays off. Review your settings before saving again. Data: `settings.xml`, `settings.previous.xml`, `language.txt` and `aorus-control.log` in the local data directory above.
- No BIOS updater, per-key RGB, macros or GCC AI profiles. Automated tests use substitutes; they do not validate thermal safety, real sleep transitions or all driver combinations.

[Report a problem](https://github.com/VKambulov/aorus-control/issues/new/choose) with a short redacted excerpt only. Do not post full logs, paths, serial numbers, settings or INI files.

## Build and test

Use Developer PowerShell for Visual Studio 2022 with MSBuild, .NET desktop build tools and the .NET Framework 4.8 targeting pack, from the repository root:

```powershell
msbuild AorusControl.sln /m /p:Configuration=Release /p:Platform=x64 /p:RestorePackages=false
if ($LASTEXITCODE) { throw 'Build failed' }
.\tests\AorusControl.Tests\bin\x64\Release\AorusControl.Tests.exe
if ($LASTEXITCODE) { throw 'Tests failed' }
.\scripts\package.ps1 -Tag v1.1.0
```

The EXE and checksum are staged in `artifacts/release`. CI tests pushes and pull requests. Publishing a matching GitHub release triggers asset upload. Tests are hardware-free. **Do not run `--canary` for routine testing**: it performs real hardware writes.

[MIT license](LICENSE) · No warranty.
