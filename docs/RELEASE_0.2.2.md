# AIMonitor Mini 0.2.2

AIMonitor Mini is a lightweight Windows tray app that shows AI coding-assistant usage quotas on an AIMonitor-ESP32 display.

## Install

Run `AIMonitorMini Setup 0.2.2.exe`. The installer is per-user and needs no administrator rights.

## New

- The serial ports are scanned for the display every time the app starts. If the display answers on a different port from the one you picked, the app switches to that port and tells you.
- Display port > Refresh port list scans the ports again and marks the port where the display answered with "(display)".
- Display port > CenterMonitor Bridge (TCP) sends the display feed to a CenterMonitor Bridge on this PC (127.0.0.1, port 7782 by default; change it with Bridge port...). Pick a COM port or Auto to go back to a direct serial connection.
- The privacy policy describes the bridge connection and the port scan.

## Known limits

- The Bar style needs ESP32 firmware newer than the bundled v0.2.0.
- The By service view needs firmware that is not yet released.
- Windows x64 only.
