# AIMonitor Mini Privacy Policy
Last updated: 2026-12-04

AIMonitor Mini is a Windows tray app that shows your AI coding-assistant quota (Claude, Codex, Antigravity) in the tray and on an optional ESP32 display. This document describes what the app does. It is not legal advice.

## What the app reads

- **Claude:** the login file `%USERPROFILE%\.claude\.credentials.json`, opened read-only. The app uses the access token and its expiry only.
- **Codex:** the login file `%USERPROFILE%\.codex\auth.json`, opened read-only. The app uses the access token, its expiry and the ChatGPT account ID from it.
- **Antigravity (AGY):** the app does not read any AGY file. It runs `agy.exe` (found on your `PATH`) with the arguments `-p /usage --output-format json` and reads the output.
- The app looks for the `claude`, `codex` and `agy` programs in `PATH` and in a few standard install folders, to tell you whether they are installed.
- The app never writes to, edits or deletes the `.claude` or `.codex` folders, and it never refreshes your tokens.

## Where data is sent

- **Claude:** one HTTPS GET to `https://api.anthropic.com/api/oauth/usage`, carrying your Claude access token as a Bearer token and the User-Agent `AIUsageMonitor/2.0`. The token goes only to this host.
- **Codex:** the app starts the local program `codex app-server --listen stdio://` (a hidden child process). It hands the Codex access token and account ID to that process over its standard input, then asks it for your rate limits. The process runs with a fresh temporary `CODEX_HOME` folder (`aimonitor-codex-*` in your temp folder) that is deleted afterwards, and environment variables starting with `OPENAI_`, `CODEX_`, `ANTHROPIC_`, `CLAUDE_`, `GEMINI_` or `GOOGLE_` are removed from it. AIMonitor Mini itself opens no network connection to OpenAI; the Codex program does its own network traffic, under its own terms.
- **Antigravity:** the `agy.exe` program does its own network traffic. AIMonitor Mini sends it nothing except the arguments above.
- **Firmware:** when you open the Flash window, the app asks `https://api.github.com/repos/epinephrinerx/AIMonitor-ESP32/releases/latest` for the newest firmware, and may download a file from `https://github.com/epinephrinerx/AIMonitor-ESP32/releases/download/`. These requests carry the User-Agent `AIMonitorMini/<app version>` and no login data. GitHub sees your IP address as any web server does.
- **Flashing tool:** flashing runs the bundled `esptool.exe` (in the install folder, `tools\esptool`) against the COM port you chose.
- The "CH340 driver" and "CP210x driver" links in the Flash window open in your browser only when you click them.
- Your tokens, account IDs and emails are never sent to any other host.

## What is sent to the ESP32 display

Only over the USB serial port (115200 baud), one JSON line per update: the protocol version, current time and time-zone offset, optional view/style choice, and for each service its id and name, status or short error text, and each quota window (label, percentage, severity, reset time, stale/lock state). It contains no token, account ID or email.

## What is stored on this PC

- Settings: `%APPDATA%\AIMonitorMini\settings.json` (refresh interval, display port, start-with-Windows, last flashed firmware, whether the login prompt was shown, display view/style).
- Log: `%LOCALAPPDATA%\AIMonitorMini\logs\mini.log`. It holds time, level, a short fixed message and, for errors, only the exception type name. It is capped at 1 MiB, with one older copy `mini.log.1` kept; the oldest is deleted when the cap is reached.
- Downloaded firmware: `%LOCALAPPDATA%\AIMonitorMini\firmware`.
- If you turn on "Start with Windows", a value named `AIMonitorMini` under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`.
- Quota readings are kept in memory only while the app runs.

## What is not collected

No telemetry, analytics, crash reporting, advertising or usage statistics. No account, no sign-up. The app does not copy your tokens into its settings, its log or the display. The only network hosts the app itself contacts are `api.anthropic.com` and GitHub (`api.github.com`, `github.com`).

## Deleting your data

Quit the app, uninstall it from Windows Settings (this also removes the start-with-Windows value), then delete the folders `%APPDATA%\AIMonitorMini` and `%LOCALAPPDATA%\AIMonitorMini`. The uninstaller does not delete these folders. Your Claude, Codex and AGY logins are not touched; remove them with those tools.

## Contact

Questions or concerns: https://github.com/epinephrinerx/AIMonitorMini/issues

---

# นโยบายความเป็นส่วนตัวของ AIMonitor Mini
ปรับปรุงล่าสุด: 2026-12-04

AIMonitor Mini เป็นแอปถาดระบบบน Windows ที่แสดงโควตาของผู้ช่วยเขียนโค้ด AI (Claude, Codex, Antigravity) บนถาดระบบและบนจอ ESP32 (ถ้ามี) เอกสารนี้อธิบายสิ่งที่แอปทำจริง ไม่ใช่คำปรึกษาทางกฎหมาย

## What the app reads (สิ่งที่แอปอ่าน)

- **Claude:** ไฟล์ล็อกอิน `%USERPROFILE%\.claude\.credentials.json` เปิดแบบอ่านอย่างเดียว ใช้เฉพาะ access token และเวลาหมดอายุ
- **Codex:** ไฟล์ล็อกอิน `%USERPROFILE%\.codex\auth.json` เปิดแบบอ่านอย่างเดียว ใช้ access token เวลาหมดอายุ และ ChatGPT account ID ในไฟล์นั้น
- **Antigravity (AGY):** แอปไม่อ่านไฟล์ใดของ AGY แต่เรียก `agy.exe` (ที่หาเจอใน `PATH`) ด้วยอาร์กิวเมนต์ `-p /usage --output-format json` แล้วอ่านผลลัพธ์
- แอปค้นหาโปรแกรม `claude`, `codex` และ `agy` ใน `PATH` และโฟลเดอร์ติดตั้งมาตรฐานบางแห่ง เพื่อบอกว่าติดตั้งอยู่หรือไม่
- แอปไม่เขียน แก้ไข หรือลบอะไรในโฟลเดอร์ `.claude` และ `.codex` และไม่ต่ออายุ token ให้

## Where data is sent (ข้อมูลถูกส่งไปที่ไหน)

- **Claude:** ส่ง HTTPS GET หนึ่งครั้งไปที่ `https://api.anthropic.com/api/oauth/usage` พร้อม Claude access token เป็น Bearer token และ User-Agent `AIUsageMonitor/2.0` token ถูกส่งไปที่โฮสต์นี้เท่านั้น
- **Codex:** แอปเปิดโปรแกรมในเครื่อง `codex app-server --listen stdio://` (โปรเซสลูกที่ไม่มีหน้าต่าง) ส่ง Codex access token และ account ID ให้โปรเซสนั้นทาง standard input แล้วขอข้อมูล rate limit โปรเซสนี้ใช้โฟลเดอร์ `CODEX_HOME` ชั่วคราวใหม่ (`aimonitor-codex-*` ในโฟลเดอร์ temp) ซึ่งถูกลบทิ้งทุกครั้งหลังใช้ และตัวแปรสภาพแวดล้อมที่ขึ้นต้นด้วย `OPENAI_`, `CODEX_`, `ANTHROPIC_`, `CLAUDE_`, `GEMINI_` หรือ `GOOGLE_` จะถูกตัดออก AIMonitor Mini เองไม่เปิดการเชื่อมต่อเครือข่ายไปยัง OpenAI โปรแกรม Codex เป็นผู้ติดต่อเครือข่ายเองตามเงื่อนไขของมัน
- **Antigravity:** โปรแกรม `agy.exe` ติดต่อเครือข่ายเอง AIMonitor Mini ไม่ส่งอะไรให้นอกจากอาร์กิวเมนต์ข้างต้น
- **Firmware:** เมื่อเปิดหน้าต่าง Flash แอปถาม `https://api.github.com/repos/epinephrinerx/AIMonitor-ESP32/releases/latest` เพื่อหา firmware ล่าสุด และอาจดาวน์โหลดไฟล์จาก `https://github.com/epinephrinerx/AIMonitor-ESP32/releases/download/` คำขอเหล่านี้ใช้ User-Agent `AIMonitorMini/<เวอร์ชันแอป>` และไม่มีข้อมูลล็อกอิน GitHub จะเห็นที่อยู่ IP ของคุณเหมือนเว็บเซิร์ฟเวอร์ทั่วไป
- **เครื่องมือแฟลช:** การแฟลชเรียก `esptool.exe` ที่มากับแอป (ในโฟลเดอร์ติดตั้ง `tools\esptool`) กับพอร์ต COM ที่คุณเลือก
- ลิงก์ "CH340 driver" และ "CP210x driver" ในหน้าต่าง Flash เปิดในเบราว์เซอร์เมื่อคุณคลิกเท่านั้น
- token, account ID และอีเมลของคุณไม่ถูกส่งไปโฮสต์อื่นใดเลย

## What is sent to the ESP32 display (สิ่งที่ส่งไปจอ ESP32)

ส่งผ่านพอร์ตอนุกรม USB เท่านั้น (115200 baud) เป็น JSON หนึ่งบรรทัดต่อการอัปเดต ประกอบด้วย เวอร์ชันโปรโตคอล เวลาปัจจุบันและ time-zone offset ตัวเลือก view/style (ถ้ามี) และของแต่ละ service ได้แก่ id และชื่อ สถานะหรือข้อความผิดพลาดสั้น ๆ และหน้าต่างโควตาแต่ละอัน (ป้ายชื่อ เปอร์เซ็นต์ ระดับความรุนแรง เวลา reset สถานะ stale/lock) ไม่มี token, account ID หรืออีเมล

## What is stored on this PC (สิ่งที่เก็บในเครื่องนี้)

- ค่าตั้ง: `%APPDATA%\AIMonitorMini\settings.json` (ช่วงเวลารีเฟรช พอร์ตจอ เริ่มพร้อม Windows firmware ที่แฟลชล่าสุด สถานะว่าแสดงหน้าต่างชวนล็อกอินแล้วหรือยัง view/style ของจอ)
- Log: `%LOCALAPPDATA%\AIMonitorMini\logs\mini.log` เก็บเวลา ระดับ ข้อความสั้นแบบคงที่ และเมื่อเกิดข้อผิดพลาดจะมีเฉพาะชื่อชนิดของ exception จำกัดขนาด 1 MiB เก็บสำเนาเก่าไว้หนึ่งไฟล์ `mini.log.1` สำเนาที่เก่าที่สุดถูกลบเมื่อไฟล์เต็ม
- Firmware ที่ดาวน์โหลด: `%LOCALAPPDATA%\AIMonitorMini\firmware`
- ถ้าเปิด "Start with Windows" จะมีค่าชื่อ `AIMonitorMini` ใน `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`
- ค่าโควตาที่อ่านได้เก็บในหน่วยความจำเท่านั้นขณะแอปทำงาน

## What is not collected (สิ่งที่ไม่เก็บ)

ไม่มี telemetry, analytics, การรายงานข้อขัดข้อง, โฆษณา หรือสถิติการใช้งาน ไม่ต้องสมัครหรือมีบัญชี แอปไม่คัดลอก token ลงในค่าตั้ง log หรือจอ โฮสต์เครือข่ายที่แอปเองติดต่อมีเพียง `api.anthropic.com` และ GitHub (`api.github.com`, `github.com`)

## Deleting your data (การลบข้อมูล)

ปิดแอป ถอนการติดตั้งจากการตั้งค่า Windows (ซึ่งลบค่า start-with-Windows ด้วย) แล้วลบโฟลเดอร์ `%APPDATA%\AIMonitorMini` และ `%LOCALAPPDATA%\AIMonitorMini` ตัวถอนการติดตั้งไม่ลบโฟลเดอร์สองแห่งนี้ ล็อกอิน Claude, Codex และ AGY ของคุณไม่ถูกแตะต้อง หากต้องการลบให้ใช้เครื่องมือของแต่ละตัว

## Contact (ติดต่อ)

คำถามหรือข้อกังวล: https://github.com/epinephrinerx/AIMonitorMini/issues
