# AIMonitor Mini 0.2.0

AIMonitor Mini is a lightweight Windows tray app that shows AI coding-assistant usage quotas on an AIMonitor-ESP32 display.

## Install

Run `AIMonitorMini Setup 0.2.0.exe`. The installer is per-user and needs no administrator rights.

## Features

- Tray quotas for Claude, Codex and Antigravity, sent to the AIMonitor-ESP32 display (protocol v1).
- Login page for signing in to the services.
- Flash ESP32 board: bundled firmware v0.2.0, plus an online check for newer firmware.
- Busy-port prompt when the old AIMonitor holds the serial port.
- Find free ports.
- ESP32 display view and style settings.
- About menu showing the app version and bundled firmware.

## Known limits

- The Bar style needs ESP32 firmware newer than the bundled v0.2.0.
- The By service view needs firmware that is not yet released.
- Windows x64 only.
