# ROG Battery Tray

Native Windows tray application for ASUS ROG wireless peripherals connected through
the ROG OMNI RECEIVER (`VID_0B05&PID_1ACE`).

The application sends only these read-only HID queries:

- `A0 00 00` to enumerate paired devices
- `12 00 02` to check whether the mouse is awake
- `12 07 00` to read battery percentage and charging state

It does not write DPI, lighting, macros, profiles, firmware, or pairing settings.

## Build

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

The build uses the .NET Framework 4.8 compiler included with Windows, so no SDK or
NuGet packages are required.

## Run

Run `RogBatteryTray.exe`. The application starts in the notification area. Double-click
the tray icon to open the status window. Settings and diagnostics are stored under
`%LOCALAPPDATA%\RogBatteryTray`.
