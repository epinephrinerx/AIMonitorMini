# AIMonitor Mini Privacy Policy
Last updated: 2026-12-06

AIMonitor Mini is a Windows tray app that shows your AI coding-assistant quota (Claude, Codex, Antigravity) in the tray and on an optional ESP32 display. This document describes what the app does. It is not legal advice.

## What the app reads

- **Claude:** the login file `%USERPROFILE%\.claude\.credentials.json`, opened read-only. The app uses the access token and its expiry, plus the plan fields `subscriptionType` and `rateLimitTier`. The plan fields stay in memory only.
- **Codex:** the login file `%USERPROFILE%\.codex\auth.json`, opened read-only. The app uses the access token, its expiry and the ChatGPT account ID from it. It also decodes the `id_token` to get an account label (email, user name or account ID). That label stays in memory; it is not sent, stored, logged or shown on the display.
- **Antigravity (AGY):** the app does not read any AGY file. It runs `agy.exe` (found on your `PATH`) with the arguments `-p /usage --output-format json` and reads the output.
- The app looks for the `claude`, `codex` and `agy` programs in `PATH` and in a few standard install folders, to tell you whether they are installed.
- When you click "Sign in", the app opens a console window that runs `claude auth login`, `codex login` or `agy`. That tool performs the login and writes its own login files.
- AIMonitor Mini itself never writes to, edits or deletes the `.claude` or `.codex` folders, and it never refreshes your tokens.
- The list of COM-port devices (through Windows WMI), to find your display board.
- Whether an `AIUsageMonitor` process is running (its process ID and start time), for the busy-port prompt, which can close it if you choose.
- "Copy log" in the Flash window puts the flash log on the clipboard, only when you click it.

## Where data is sent

- **Claude:** one HTTPS GET per refresh (every 3 minutes by default) to `https://api.anthropic.com/api/oauth/usage`, carrying your Claude access token as a Bearer token and the User-Agent `AIUsageMonitor/2.0` (a name inherited from AIMonitor 2.0).
- **Codex:** the app starts the local program `codex app-server --listen stdio://` (a hidden child process). It hands the Codex access token and account ID to that process over its standard input, tells it the client name `aimonitor-csharp` and the app version, then asks it for your rate limits. The process runs with a fresh temporary `CODEX_HOME` folder (`aimonitor-codex-*` in your temp folder) that the app deletes after each request (best effort; a leftover `aimonitor-codex-*` folder in your temp folder is safe to delete). Environment variables starting with `OPENAI_`, `CODEX_`, `ANTHROPIC_`, `CLAUDE_`, `GEMINI_` or `GOOGLE_` are removed from it. AIMonitor Mini itself opens no network connection to OpenAI; the Codex program does its own network traffic, under its own terms.
- **Antigravity:** the `agy.exe` program does its own network traffic. AIMonitor Mini gives it the arguments above and your normal environment variables (they are not sanitized, unlike Codex).
- **Firmware:** when you open the Flash window or press "Check online", the app asks `https://api.github.com/repos/epinephrinerx/AIMonitor-ESP32/releases/latest` for the newest firmware, and may download a file from `https://github.com/epinephrinerx/AIMonitor-ESP32/releases/download/`. These requests carry the User-Agent `AIMonitorMini/<app version>` and no login data. GitHub sees your IP address as any web server does.
- **Flashing tool:** flashing runs the bundled `esptool.exe` (in the install folder, `tools\esptool`) against the COM port you chose.
- **CenterMonitor Bridge (optional):** only when you choose this mode, the app opens one TCP connection to `127.0.0.1` on the port you set (default 7782) and sends the same display lines it would send over USB. The address is fixed to this PC; the app never connects to another computer this way.
- The "CH340 driver" and "CP210x driver" links in the Flash window open in your browser only when you click them.
- AIMonitor Mini itself sends your Claude token only to `api.anthropic.com`, and your Codex token and account ID only to the local Codex program (which sends them to OpenAI). It sends them nowhere else, and never sends your email.

## What is sent to the ESP32 display

Over the USB serial port (115200 baud), or, if you choose **CenterMonitor Bridge (TCP)**, over a TCP connection to `127.0.0.1` (this PC only, default port 7782); the bridge program on this PC forwards the same lines to the board. The app also sends the text `ping` and reads the reply to find the display: each time the app starts and when you choose Refresh port list it tries each COM port on the PC that is not in use, and with Auto it keeps trying them. In bridge mode no COM port is tried. Each update is one JSON line: protocol version, current time and time-zone offset, optional view/style; per service: id, name, stale flag, short status or error text; per window: label, percentage, severity, reset time, lock reason. No token, account ID or email.

## What is stored on this PC

- Settings: `%APPDATA%\AIMonitorMini\settings.json` (refresh interval, display port, start-with-Windows, last flashed firmware, whether the login prompt was shown, display view/style).
- Log: `%LOCALAPPDATA%\AIMonitorMini\logs\mini.log`. It holds time, level, a short fixed message and, for errors, only the exception type name. The 1 MiB limit is per file, with one older copy `mini.log.1` kept, so up to about 2 MiB together; the oldest copy is deleted when the cap is reached.
- Downloaded firmware: `%LOCALAPPDATA%\AIMonitorMini\firmware`.
- If you turn on "Start with Windows", a value named `AIMonitorMini` under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`.
- Quota readings are kept in memory only while the app runs.

## What is not collected

No telemetry, analytics, crash reporting, advertising or usage statistics. No account, no sign-up. The app does not copy your tokens into its settings, its log or the display. The only network hosts the app itself contacts are `api.anthropic.com` and GitHub (`api.github.com`, `github.com`, and the GitHub download host that `github.com` redirects to, currently under `githubusercontent.com`).

## Deleting your data

Quit the app, uninstall it from Windows Settings (this also removes the start-with-Windows value), then delete the folders `%APPDATA%\AIMonitorMini` and `%LOCALAPPDATA%\AIMonitorMini`, and any leftover `aimonitor-codex-*` folder in your temp folder. The uninstaller does not delete these folders. Your Claude, Codex and AGY logins are not touched; remove them with those tools.

## Contact

Questions or concerns: https://github.com/epinephrinerx/AIMonitorMini/issues

---

# นโยบายความเป็นส่วนตัวของ AIMonitor Mini
ปรับปรุงล่าสุด: 2026-12-06

AIMonitor Mini เป็นแอปถาดระบบบน Windows ที่แสดงโควตาของผู้ช่วยเขียนโค้ด AI (Claude, Codex, Antigravity) บนถาดระบบและบนจอ ESP32 (ถ้ามี) เอกสารนี้อธิบายสิ่งที่แอปทำจริง ไม่ใช่คำปรึกษาทางกฎหมาย

## What the app reads (สิ่งที่แอปอ่าน)

- **Claude:** ไฟล์ล็อกอิน `%USERPROFILE%\.claude\.credentials.json` เปิดแบบอ่านอย่างเดียว ใช้ access token และเวลาหมดอายุ กับฟิลด์แผน `subscriptionType` และ `rateLimitTier` ฟิลด์แผนเหล่านี้อยู่ในหน่วยความจำเท่านั้น
- **Codex:** ไฟล์ล็อกอิน `%USERPROFILE%\.codex\auth.json` เปิดแบบอ่านอย่างเดียว ใช้ access token เวลาหมดอายุ และ ChatGPT account ID ในไฟล์นั้น นอกจากนี้แอปถอดรหัส `id_token` เพื่อได้ป้ายชื่อบัญชี (อีเมล ชื่อผู้ใช้ หรือ account ID) ป้ายนี้อยู่ในหน่วยความจำเท่านั้น ไม่ถูกส่ง เก็บ บันทึกลง log หรือแสดงบนจอ
- **Antigravity (AGY):** แอปไม่อ่านไฟล์ใดของ AGY แต่เรียก `agy.exe` (ที่หาเจอใน `PATH`) ด้วยอาร์กิวเมนต์ `-p /usage --output-format json` แล้วอ่านผลลัพธ์
- แอปค้นหาโปรแกรม `claude`, `codex` และ `agy` ใน `PATH` และโฟลเดอร์ติดตั้งมาตรฐานบางแห่ง เพื่อบอกว่าติดตั้งอยู่หรือไม่
- เมื่อคุณคลิก "Sign in" แอปเปิดหน้าต่างคอนโซลที่รัน `claude auth login`, `codex login` หรือ `agy` เครื่องมือนั้นเป็นผู้ล็อกอินและเขียนไฟล์ล็อกอินของมันเอง
- ตัว AIMonitor Mini เองไม่เขียน แก้ไข หรือลบอะไรในโฟลเดอร์ `.claude` และ `.codex` และไม่ต่ออายุ token ให้
- รายการอุปกรณ์พอร์ต COM (ผ่าน Windows WMI) เพื่อหาบอร์ดจอของคุณ
- ตรวจว่ามีโปรเซส `AIUsageMonitor` ทำงานอยู่หรือไม่ (หมายเลขโปรเซสและเวลาเริ่ม) สำหรับข้อความเตือนพอร์ตถูกใช้งาน ซึ่งปิดโปรเซสนั้นได้ถ้าคุณเลือก
- ปุ่ม "Copy log" ในหน้าต่าง Flash คัดลอก log การแฟลชไปยังคลิปบอร์ด เฉพาะเมื่อคุณคลิก

## Where data is sent (ข้อมูลถูกส่งไปที่ไหน)

- **Claude:** ส่ง HTTPS GET หนึ่งครั้งต่อการรีเฟรช (ค่าตั้งต้นทุก 3 นาที) ไปที่ `https://api.anthropic.com/api/oauth/usage` พร้อม Claude access token เป็น Bearer token และ User-Agent `AIUsageMonitor/2.0` (ชื่อที่สืบทอดมาจาก AIMonitor 2.0)
- **Codex:** แอปเปิดโปรแกรมในเครื่อง `codex app-server --listen stdio://` (โปรเซสลูกที่ไม่มีหน้าต่าง) ส่ง Codex access token และ account ID ให้โปรเซสนั้นทาง standard input แจ้งชื่อไคลเอนต์ `aimonitor-csharp` และเวอร์ชันแอป แล้วขอข้อมูล rate limit โปรเซสนี้ใช้โฟลเดอร์ `CODEX_HOME` ชั่วคราวใหม่ (`aimonitor-codex-*` ในโฟลเดอร์ temp) ซึ่งแอปพยายามลบหลังเสร็จแต่ละคำขอ (ลบแบบพยายามเต็มที่ หากมีโฟลเดอร์ `aimonitor-codex-*` ค้างอยู่ในโฟลเดอร์ temp ลบทิ้งได้อย่างปลอดภัย) ตัวแปรสภาพแวดล้อมที่ขึ้นต้นด้วย `OPENAI_`, `CODEX_`, `ANTHROPIC_`, `CLAUDE_`, `GEMINI_` หรือ `GOOGLE_` จะถูกตัดออก AIMonitor Mini เองไม่เปิดการเชื่อมต่อเครือข่ายไปยัง OpenAI โปรแกรม Codex เป็นผู้ติดต่อเครือข่ายเองตามเงื่อนไขของมัน
- **Antigravity:** โปรแกรม `agy.exe` ติดต่อเครือข่ายเอง AIMonitor Mini ส่งให้เฉพาะอาร์กิวเมนต์ข้างต้นและตัวแปรสภาพแวดล้อมปกติของคุณ (ไม่ได้ตัดออกเหมือนกรณี Codex)
- **Firmware:** เมื่อเปิดหน้าต่าง Flash หรือกดปุ่ม "Check online" แอปถาม `https://api.github.com/repos/epinephrinerx/AIMonitor-ESP32/releases/latest` เพื่อหา firmware ล่าสุด และอาจดาวน์โหลดไฟล์จาก `https://github.com/epinephrinerx/AIMonitor-ESP32/releases/download/` คำขอเหล่านี้ใช้ User-Agent `AIMonitorMini/<เวอร์ชันแอป>` และไม่มีข้อมูลล็อกอิน GitHub จะเห็นที่อยู่ IP ของคุณเหมือนเว็บเซิร์ฟเวอร์ทั่วไป
- **เครื่องมือแฟลช:** การแฟลชเรียก `esptool.exe` ที่มากับแอป (ในโฟลเดอร์ติดตั้ง `tools\esptool`) กับพอร์ต COM ที่คุณเลือก
- **CenterMonitor Bridge (ถ้าเลือก):** เฉพาะเมื่อคุณเลือกโหมดนี้ แอปเปิดการเชื่อมต่อ TCP หนึ่งช่องไปที่ `127.0.0.1` ตามพอร์ตที่ตั้ง (เริ่มต้น 7782) และส่งบรรทัดข้อมูลจอชุดเดียวกับที่ส่งทาง USB ที่อยู่นี้ตายตัวเป็นเครื่องนี้ แอปไม่ต่อไปเครื่องอื่นด้วยวิธีนี้
- ลิงก์ "CH340 driver" และ "CP210x driver" ในหน้าต่าง Flash เปิดในเบราว์เซอร์เมื่อคุณคลิกเท่านั้น
- ตัว AIMonitor Mini เองส่ง Claude token ไปที่ `api.anthropic.com` เท่านั้น และส่ง Codex token กับ account ID ให้โปรแกรม Codex ในเครื่องเท่านั้น (ซึ่งโปรแกรมนั้นส่งต่อให้ OpenAI) ไม่ส่งไปที่อื่นเลย และไม่ส่งอีเมลของคุณ

## What is sent to the ESP32 display (สิ่งที่ส่งไปจอ ESP32)

ส่งผ่านพอร์ตอนุกรม USB (115200 baud) หรือถ้าคุณเลือก **CenterMonitor Bridge (TCP)** จะส่งผ่าน TCP ไปที่ `127.0.0.1` (ภายในเครื่องนี้เท่านั้น พอร์ตเริ่มต้น 7782) แล้วโปรแกรม bridge ในเครื่องส่งบรรทัดเดียวกันต่อไปที่บอร์ด แอปยังส่งข้อความ `ping` และอ่านคำตอบเพื่อหาจอ ทุกครั้งที่เปิดแอปและเมื่อคุณกด Refresh port list จะลองทุกพอร์ต COM บนเครื่องที่ไม่มีโปรแกรมอื่นใช้อยู่ และเมื่อตั้งเป็น Auto จะลองต่อไปเรื่อย ๆ ในโหมด bridge จะไม่ลองพอร์ต COM ใด ๆ การอัปเดตแต่ละครั้งเป็น JSON หนึ่งบรรทัด ประกอบด้วย เวอร์ชันโปรโตคอล เวลาปัจจุบันและ time-zone offset ตัวเลือก view/style (ถ้ามี) ของแต่ละ service: id ชื่อ ธง stale ข้อความสถานะหรือข้อผิดพลาดสั้น ๆ ของแต่ละหน้าต่างโควตา: ป้ายชื่อ เปอร์เซ็นต์ ระดับความรุนแรง เวลา reset เหตุผลที่ล็อก ไม่มี token, account ID หรืออีเมล

## What is stored on this PC (สิ่งที่เก็บในเครื่องนี้)

- ค่าตั้ง: `%APPDATA%\AIMonitorMini\settings.json` (ช่วงเวลารีเฟรช พอร์ตจอ เริ่มพร้อม Windows firmware ที่แฟลชล่าสุด สถานะว่าแสดงหน้าต่างชวนล็อกอินแล้วหรือยัง view/style ของจอ)
- Log: `%LOCALAPPDATA%\AIMonitorMini\logs\mini.log` เก็บเวลา ระดับ ข้อความสั้นแบบคงที่ และเมื่อเกิดข้อผิดพลาดจะมีเฉพาะชื่อชนิดของ exception ขีดจำกัด 1 MiB ต่อไฟล์ และเก็บสำเนาเก่าไว้หนึ่งไฟล์ `mini.log.1` รวมกันได้ประมาณ 2 MiB สำเนาที่เก่าที่สุดถูกลบเมื่อไฟล์เต็ม
- Firmware ที่ดาวน์โหลด: `%LOCALAPPDATA%\AIMonitorMini\firmware`
- ถ้าเปิด "Start with Windows" จะมีค่าชื่อ `AIMonitorMini` ใน `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`
- ค่าโควตาที่อ่านได้เก็บในหน่วยความจำเท่านั้นขณะแอปทำงาน

## What is not collected (สิ่งที่ไม่เก็บ)

ไม่มี telemetry, analytics, การรายงานข้อขัดข้อง, โฆษณา หรือสถิติการใช้งาน ไม่ต้องสมัครหรือมีบัญชี แอปไม่คัดลอก token ลงในค่าตั้ง log หรือจอ โฮสต์เครือข่ายที่แอปเองติดต่อมีเพียง `api.anthropic.com` และ GitHub (`api.github.com`, `github.com` และโฮสต์ดาวน์โหลดของ GitHub ที่ `github.com` ส่งต่อไป (ปัจจุบันอยู่ใต้ `githubusercontent.com`))

## Deleting your data (การลบข้อมูล)

ปิดแอป ถอนการติดตั้งจากการตั้งค่า Windows (ซึ่งลบค่า start-with-Windows ด้วย) แล้วลบโฟลเดอร์ `%APPDATA%\AIMonitorMini` และ `%LOCALAPPDATA%\AIMonitorMini` รวมถึงโฟลเดอร์ `aimonitor-codex-*` ที่ค้างอยู่ในโฟลเดอร์ temp ตัวถอนการติดตั้งไม่ลบโฟลเดอร์เหล่านี้ ล็อกอิน Claude, Codex และ AGY ของคุณไม่ถูกแตะต้อง หากต้องการลบให้ใช้เครื่องมือของแต่ละตัว

## Contact (ติดต่อ)

คำถามหรือข้อกังวล: https://github.com/epinephrinerx/AIMonitorMini/issues
