# ROG 2.4G Peripheral Battery Monitor

![RogBatteryTray status window](outputs/RogBatteryTray-preview.png)

Windows tray application for reading the battery of an ASUS ROG mouse through the
ROG OMNI RECEIVER (`VID_0B05&PID_1ACE`). The current test device is the
ROG KERIS WIRELESS AIMPOINT (`P709`, receiver PID `0x1A68`).

The application sends only read-only HID queries:

- `A0 00 00` to read the receiver's paired-device table
- `12 00 02` to check whether the mouse is awake
- `12 07 00` to read battery percentage, charging state, and voltage

It does not write DPI, lighting, macros, profiles, firmware, or pairing settings.

## Status

- [x] Identify the active receiver and paired mouse
- [x] Implement and hardware-test the OMNI receiver battery protocol
- [x] Build the tray application and low-battery notifications
- [x] Add single-instance behavior, startup option, settings, and diagnostics
- [x] Verify the query path against the real P709
- [ ] Long-duration sleep/wake and reconnect testing

Measured result during development: `67%`, `3880 mV`, discharging.

## Deliverable

Run `outputs/RogBatteryTray/RogBatteryTray.exe`, or run
`src/RogBatteryTray/package.ps1` to produce the packaged
`outputs/RogBatteryTray.zip`.

The executable is a native .NET Framework WinForms application. It needs no
administrator rights, installer, Node.js runtime, Armoury Crate account, or internet
connection.

## Repository Layout

- `src/RogBatteryTray` — tray application source and build scripts
- `tools/` — diagnostic probes (HID capability, ROG battery protocol, COM/HAL experiments)
- `libs/HidSharp` — HidSharp 2.1.0 NuGet package used by `tools/HidSharpProbe`
- `outputs/` — ready-to-run build and screenshot

## Build And Package

```powershell
powershell -ExecutionPolicy Bypass -File .\src\RogBatteryTray\build.ps1
powershell -ExecutionPolicy Bypass -File .\src\RogBatteryTray\package.ps1
```

## Diagnostics

- HID capability probe: `tools/HidProbe`
- Native battery protocol probe: `tools/RogBatteryProbe`
- Application service test: `tools/AppBatteryTest`

Settings and logs are written under `%LOCALAPPDATA%\RogBatteryTray`.

## Protocol References

The independent implementation was checked against these public projects:

- [wyixiang/PeripheralBattery](https://github.com/wyixiang/PeripheralBattery)
- [SteveWang92/peripheral-battery-tray](https://github.com/SteveWang92/peripheral-battery-tray)
- [jake-378/MouseBat](https://github.com/jake-378/MouseBat)
