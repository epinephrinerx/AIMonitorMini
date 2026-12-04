# Requirements — AIMonitor Mini

บันทึกสิ่งที่ตกลงกันไว้ · อัปเดตล่าสุด 2026-12-04
บริบทของโปรเจกต์อยู่ที่ `CLAUDE.md` / `AGENTS.md` และ `docs/AI_WORKFLOW.md` — ไฟล์นี้ไม่เล่าซ้ำ

| สถานะ | หมายถึง |
|---|---|
| 🕐 รอยืนยัน | ผมตีความแล้ว รอคุณรับรอง — ยังไม่เข้า pipeline |
| ✅ ตกลงแล้ว | รับรองแล้ว พร้อมลงมือ |
| 🔨 กำลังทำ | |
| 🧪 รอตรวจรับ | ผมทำเสร็จและทดสอบเกณฑ์ที่ทดสอบเองได้แล้ว รอคุณตรวจรับ |
| ✔️ เสร็จแล้ว | คุณตรวจรับแล้ว ผ่านเกณฑ์ครบทุกข้อ |
| ⚠️ ขัดแย้ง | ขัดกับข้ออื่น ต้องตัดสินก่อน |
| ⛔ ยกเลิก | ถูกแทนที่ด้วยข้ออื่น หรือไม่เอาแล้ว |

## R-MINI-001 · แอป tray เบา ๆ ดึงโควตาแล้วป้อนจอ AIMonitor-ESP32

| | |
|---|---|
| สถานะ | 🧪 รอตรวจรับ (P1–P4 รวมเข้า main แล้ว 0fdc493 · ติ๊กเฉพาะเกณฑ์ที่ทดสอบเองได้) — เดิม ✅ ผู้ใช้รับรองฉบับแก้ 2026-11-26: "รับรอง" |
| วันที่ | 2026-11-26 |
| แตะส่วนไหน | solution ใหม่ใน `D:\Dev\Apps\AIMonitorMini` (.NET 10) · provider ของ Claude / Codex / AGY · ตัวส่ง serial ตาม protocol v1 · tray icon |
| เกี่ยวกับ | ต้นทางโค้ด `D:\Dev\Apps\AIMonitor2.0` (R-022 ของ 2.0) · firmware/protocol: `github.com/epinephrinerx/AIMonitor-ESP32` (`docs/PROTOCOL.md` v1) |

**คุณระบุ:**
> อ่านโฟลเดอร์ D:\Dev\Apps\AIMonitor2.0 และเริ่มสร้าง AIMonitor mini

คำตอบระหว่างตั้งโครงการ (2026-11-26):
> เป็นโครงการย่อยของ https://github.com/epinephrinerx/AIMonitor-ESP32

และเลือกตัวเลือก "แอป PC เบาๆ ป้อนจอ ESP32" (ไม่มี dashboard เหลือ tray + ดึงโควตา Claude/Codex/AGY แล้วส่งให้จอตาม protocol v1)
กับ "แอป tray เบาๆ ป้อนจอ" เป็นเป้าหมายใน §1

ตอบการทวนร่างแรก (2026-11-26):
> มีเป็น installer ครับและมี login page

ตอบว่า login page ทำอะไร (2026-11-26):
> สถานะ คำแนะนำ และ ปุ่ม login

**ผมเข้าใจว่า:**
สร้างแอป Windows ตัวใหม่ (.NET 10) ที่ไม่มีหน้าต่างหลัก มีแค่ไอคอนบน system tray ทำงานแบบเดียวกับฝั่ง PC ของ AIMonitor 2.0
ในส่วนจอ ESP32 คือ refresh โควตาของ Claude (login ของ Claude Code แบบอ่านอย่างเดียว), OpenAI/Codex (`codex app-server`
กับ login ChatGPT ของ Codex) และ AGY (`agy -p "/usage"`) เป็นรอบ แล้วส่ง snapshot JSON ตาม protocol v1 ทาง USB serial
พร้อม heartbeat อย่างน้อยทุก 60 วินาที หาพอร์ตเองด้วย `ping` → `pong aimonitor-cyd 1` หรือให้เลือกพอร์ตจากเมนู tray

ผมจะนำโค้ดที่ผ่านการทดสอบแล้วจาก 2.0 มาใช้ เช่น provider client, `DisplayFeed`, `SerialPortDisplayPort`, กฎชื่อหน้าต่าง `t`
และ severity โดย**คัดลอกมาเฉพาะที่ต้องใช้**ลง solution ของ Mini ไม่อ้างอิงโปรเจกต์ 2.0 ข้าม repo ตัดส่วนที่ Mini ไม่ใช้ออก
เมนู tray มี: ค่าโควตาแต่ละหน้าต่างพร้อมเวลา reset, สถานะการเชื่อมต่อจอ, เลือกพอร์ต (Auto / COMx), Login…, Refresh และ Exit
ส่วน start with Windows และการตั้ง interval เก็บเป็น setting ไฟล์ JSON ของ Mini เอง

**หน้า Login** (หน้าต่างเล็กที่เปิดจากเมนู tray และเปิดเองตอนรันครั้งแรกถ้ายังไม่มี service ไหน login) มีหนึ่งแถวต่อ service
(Claude / Codex / AGY) แต่ละแถวมี:
- สถานะ: login แล้ว · ยังไม่ login · token หมดอายุ · ไม่พบเครื่องมือ (เช่นไม่มี `agy.exe` บน PATH)
- คำแนะนำสั้น ๆ ว่า login อย่างไร และแอปอ่าน login นั้นแบบ read-only
- ปุ่ม Login ที่เปิด terminal ใหม่ให้รันคำสั่ง login ของเครื่องมือนั้นเอง (`claude` → `/login`, `codex login`, `agy`)
  ให้ผู้ใช้ login กับเครื่องมือโดยตรง เมื่อหน้าต่างกลับมาได้ focus หรือกดปุ่ม Refresh ก็จะตรวจสถานะใหม่
- แอปไม่รับรหัสผ่าน ไม่รับ API key และไม่ทำ OAuth เอง

**Installer:** Inno Setup แบบติดตั้งรายผู้ใช้ (ไม่ต้องใช้สิทธิ์ admin) เหมือน 2.0 แต่ใช้ AppId, ชื่อ exe และโฟลเดอร์ติดตั้ง
แยกจาก AIMonitor เพื่อให้ติดตั้งคู่กันได้โดยไม่ทับกัน มี uninstaller และสคริปต์ build ที่ build → test → publish → ISCC
ได้ในคำสั่งเดียว

**ไม่รวม:**
- ไม่มี dashboard, desk widget, กราฟ usage/cost, report, usage log
- ไม่มี ccusage, OpenCode, การอ่าน transcript ของ Claude และช่องใส่ API key (ยอด usage/cost ไม่อยู่ใน protocol v1)
- ไม่เขียนหรือ refresh credential ของเครื่องมืออื่นเอง (การ login ให้เครื่องมือนั้นทำเองใน terminal) ไม่ส่ง token/account ไปที่จอ (เหมือน R-022 ของ 2.0)
- ไม่แก้ firmware ESP32 และไม่เปลี่ยน protocol v1
- ไม่ทำ Wi-Fi/เครือข่าย (R-023 ของ 2.0 ยังพักอยู่)
- ไม่แก้ AIMonitor 2.0 และไม่ import settings ของ 2.0 / 1.3.x
- installer ไม่ upgrade และไม่ถอน AIMonitor 2.0 / 1.3.x และไม่ลงทะเบียน Run key เอง (แอปเป็นเจ้าของค่า start with Windows แบบเดียวกับ 2.0)
- ไม่ sign code และไม่ publish release ขึ้น GitHub ใน requirement ข้อนี้
- ยังไม่ตัดสินเรื่อง git / การวางใน repo AIMonitor-ESP32

**ตรวจรับเมื่อ:**
- [x] `dotnet build` และ `dotnet test` ของ solution Mini ผ่าน โดยไม่มี warning (TreatWarningsAsErrors เหมือน 2.0) — ✅ ทดสอบแล้ว 2026-11-26: G8 บน main 0fdc493: build -warnaserror 0 warning · test 97/385/413/121 ผ่าน 3 รอบติด · format clean
- [ ] เปิดแอปแล้วมีเฉพาะไอคอน tray ไม่มีหน้าต่างหลัก และปิดได้จากเมนู Exit โดยไม่ค้างใน process
- [ ] เสียบจอ ESP32 แล้วเลือก Auto → จอแสดงค่าโควตาของ Claude/Codex/AGY ภายในหนึ่งรอบ refresh และตรงกับที่ AIMonitor 2.0 แสดงในเวลาเดียวกัน
- [x] JSON ที่ส่งผ่านเทสต์ชุดเดียวกับ `DisplayFrame` ของ 2.0: กฎชื่อ `t`, `pct` = `null` เมื่อไม่มีค่า, ASCII, ไม่เกิน 4096 ไบต์ — ✅ ทดสอบแล้ว 2026-11-26: DisplayFrameSpecTests + เทสต์ที่ port จาก 2.0 (กฎ `t`, pct null, ASCII, ≤ 4096 ไบต์)
- [x] ส่ง heartbeat อย่างน้อยทุก 60 วินาทีแม้ไม่มี refresh ใหม่ (ทดสอบด้วย fake clock) — ✅ ทดสอบแล้ว 2026-11-26: เทสต์ DisplayFeed ด้วย fake clock
- [x] เปิดพอร์ตโดยปิด DTR/RTS — ✅ ทดสอบแล้ว 2026-11-26: เทสต์ SerialPortDisplayPort (ตรวจค่า DtrEnable/RtsEnable) — ผลบนบอร์ดจริงอยู่ใน checklist
- [ ] ถอดสาย/เสียบใหม่/พอร์ตถูกโปรแกรมอื่นใช้ (เช่น AIMonitor 2.0 ที่เปิด ESP32 ไว้) → ไม่ crash ไม่มี error dialog และกลับมาส่งเองเมื่อพอร์ตว่าง — ✏️ 2026-11-26 กรณีผู้ถือพอร์ตเป็น AIMonitor ตัวเดิม ถูกแทนด้วย [[R-MINI-004]] (ถามผู้ใช้) · โปรแกรมอื่นยังเป็นตามข้อนี้
- [x] service ที่ไม่ได้ login หรือไม่มีเครื่องมือ (เช่นไม่มี `agy.exe`) → จอแสดง `--` พร้อมเหตุผลใน `err` ส่วน service อื่นยังทำงานตามปกติ — ✅ ทดสอบแล้ว 2026-11-26: ReadingsBuilder/DisplayFrame spec tests (`--` + `err`, service อื่นไม่กระทบ) — ผลบนจอจริงอยู่ใน checklist
- [ ] แอปไม่เขียนไฟล์ใด ๆ ในโฟลเดอร์ credential ของ Claude Code / Codex / AGY
- [ ] `dotnet publish -r win-x64 --self-contained` ได้ exe ที่รันบนเครื่องที่ไม่ได้ติดตั้ง .NET — ✏️ 2026-11-26 ไม่ทำรุ่น portable แล้ว ([[R-MINI-006]]) · ตรวจแทนด้วย: แอปที่ติดตั้งจาก installer รันได้บนเครื่องที่ไม่มี .NET
- [x] หน้า Login แสดงสถานะของแต่ละ service ถูกต้องทั้งสี่กรณี (login แล้ว / ยังไม่ login / หมดอายุ / ไม่พบเครื่องมือ) — ทดสอบด้วย fixture ปลอม — ✅ ทดสอบแล้ว 2026-11-26: LoginStatusSpecTests + LoginWindowViewModel tests ด้วย fixture ปลอมครบสี่กรณี
- [ ] ปุ่ม Login เปิด terminal พร้อมคำสั่งของ service นั้น และหลัง login เสร็จ สถานะในหน้าเปลี่ยนเป็น "login แล้ว" โดยไม่ต้องเปิดแอปใหม่
- [ ] เปิดแอปครั้งแรกโดยยังไม่มี service ไหน login → หน้า Login เปิดขึ้นมาเอง — ⏳ logic `FirstRunLoginPrompt.ShouldOpen` มีเทสต์แล้ว · ลำดับใน App รอตรวจด้วยมือ
- [ ] สคริปต์ build สร้าง `AIMonitorMini Setup <version>.exe` ได้ · ติดตั้งโดยไม่มี UAC prompt · ติดตั้งคู่กับ AIMonitor 2.0 ได้โดยตัวเดิมยังทำงานปกติ · uninstall แล้วไม่เหลือไฟล์โปรแกรม — ⏳ `build_installer.ps1` สร้าง `installer_out\AIMonitorMini Setup 0.1.0.exe` สำเร็จ · ส่วนติดตั้ง/UAC/คู่กับ 2.0/uninstall รอคุณตรวจ

## R-MINI-002 · installer มาพร้อมโปรแกรม flash บอร์ด ESP32

| | |
|---|---|
| สถานะ | 🧪 รอตรวจรับ (P4 รวมเข้า main แล้ว fe2d5b5 · ติ๊กเฉพาะเกณฑ์ที่ทดสอบเองได้) — เดิม ✅ ผู้ใช้รับรองฉบับแก้ 2026-11-26: "รับรอง" |
| วันที่ | 2026-11-26 |
| แตะส่วนไหน | `installer/` · สคริปต์ build · โปรแกรม flash (หน้าต่างใหม่ในแอป Mini) · `third_party/` (esptool, firmware) · `THIRD-PARTY-NOTICES.md` |
| เกี่ยวกับ | [[R-MINI-001]] installer · firmware จาก release ของ `github.com/epinephrinerx/AIMonitor-ESP32` (`aimonitor-cyd-v0.2.0.bin`) |

**คุณระบุ:**
> ในแผน installer ให้เขียนโปรแกรมที่จะติดตั้งพร้อม flash ESP Board เตรียมไว้ด้วยครับ

ตอบการทวนร่างแรก (2026-11-26):
> โปรแกรมต้องสามารถตรวจ firmware online ได้ด้วยครับ

**ผมเข้าใจว่า:**
installer ของ Mini ติดตั้ง "Flash ESP32 board" ไปพร้อมกันเป็นหน้าต่างหนึ่งของแอป Mini ที่เปิดได้จากเมนู tray, จาก shortcut ใน Start Menu
และจากช่องเลือกท้าย installer ("Flash the ESP32 board now", ไม่ติ๊กไว้เป็นค่าเริ่มต้น) โปรแกรมนี้:
- ใช้ firmware ที่แนบมากับ installer คือ `aimonitor-cyd-v0.2.0.bin` (merged image ที่เขียนที่ offset 0) และ `esptool` แบบ standalone
  Windows exe ที่ล็อกรุ่นไว้ จึงไม่ต้องมี Python บนเครื่อง สคริปต์ build ดาวน์โหลดทั้งสองไฟล์จาก GitHub release และตรวจ SHA-256
  ที่ล็อกไว้ ไม่ตรงแล้ว build ล้ม
- แสดงรายการพอร์ต COM และเลือกพอร์ตของบอร์ดให้เองจาก USB VID/PID ของชิปแปลง USB-serial ที่ CYD ใช้ (CH340 / CP210x)
- ยืนยันก่อน flash (เขียนทับ firmware เดิมบนบอร์ด) แล้วรัน `esptool --port COMx write-flash 0 <bin>` พร้อมแสดงความคืบหน้าและ log
- ระหว่าง flash จะหยุดตัวส่งข้อมูลจอของ Mini และปล่อยพอร์ตก่อน เมื่อ flash เสร็จ ตรวจว่าบอร์ดตอบ `pong aimonitor-cyd 1` แล้วจึงกลับมาส่งข้อมูลต่อ
- บอกผลชัดเจน: สำเร็จ / ไม่พบบอร์ด / พอร์ตถูกโปรแกรมอื่นใช้ / flash ล้ม (พร้อม log ให้คัดลอกได้)

**ตรวจ firmware ออนไลน์:** ปุ่ม "Check online" และตรวจเองทุกครั้งที่เปิดหน้า flash ด้วยการเรียก GitHub API
`repos/epinephrinerx/AIMonitor-ESP32/releases/latest` แบบไม่ส่งข้อมูลระบุตัวผู้ใช้ แล้วแสดงสามค่า: รุ่นที่แนบมากับ installer
รุ่นล่าสุดบน GitHub และรุ่นที่ Mini flash ลงบอร์ดล่าสุด (จำไว้ใน settings) ถ้ามีรุ่นใหม่กว่า ให้เลือก "Download & flash" ได้
- เลือกไฟล์ใน release ที่ชื่อตรงรูปแบบ `aimonitor-cyd-v*.bin` เท่านั้น
- ดาวน์โหลดลง cache ของ Mini (`%LOCALAPPDATA%`) แล้วตรวจ SHA-256 กับค่า `digest` ที่ GitHub API ให้มา ถ้าไม่ตรงหรือไม่มี digest ให้ปฏิเสธไม่ flash
- ไม่มีเน็ต / API ล้ม / ติด rate limit → แจ้งเหตุผล แล้วยัง flash รุ่นที่แนบมาได้ตามปกติ
- รุ่นที่อยู่บนบอร์ดจริง firmware ไม่ได้รายงาน (`pong` บอกแค่รุ่น protocol) จึงแสดงเป็น "รุ่นที่ Mini flash ล่าสุด" หรือ "ไม่ทราบ"
  ไม่เดาค่า

**ไม่รวม:**
- ไม่ build firmware จาก source และไม่แก้ firmware
- ไม่ให้เลือกไฟล์ .bin จากเครื่องเอง · ไม่ flash เองโดยไม่ถาม (ทุกครั้งต้องกดยืนยัน) · ไม่ทำ OTA ผ่าน Wi-Fi
- ไม่แก้ firmware ให้รายงานรุ่นของตัวเอง (ถ้าต้องการ ให้เปิด requirement ฝั่ง AIMonitor-ESP32)
- ไม่ตรวจ release ล่วงหน้า (pre-release) และไม่ใช้ GitHub token
- ไม่ erase ทั้ง flash และไม่แตะ eFuse / flash encryption
- ไม่รองรับบอร์ดอื่นนอกจาก ESP32-2432S028 (CYD) ที่ firmware รองรับ
- ไม่ติดตั้ง driver ของ CH340/CP210x (แจ้งลิงก์ให้ผู้ใช้เมื่อไม่พบบอร์ด)

**ตรวจรับเมื่อ:**
- [x] สคริปต์ build ดาวน์โหลด esptool และ firmware ได้ ตรวจ SHA-256 ผ่าน และถ้า hash ไม่ตรง build ล้มพร้อมข้อความชัดเจน — ✅ ทดสอบแล้ว 2026-11-26: รัน `build_installer.ps1` จริง: ดาวน์โหลดและ SHA-256 ตรง pins.json ทั้งสองไฟล์ · กรณี hash ไม่ตรงมี spec test (Spec/Build)
- [x] installer ติดตั้งทั้งสองไฟล์ มี shortcut "Flash ESP32 board" และมีช่องเลือกท้าย installer ที่ไม่ติ๊กไว้เป็นค่าเริ่มต้น — ✅ ทดสอบแล้ว 2026-11-26: ISCC compile log มี esptool.exe + firmware .bin · `.iss` มี shortcut "Flash ESP32 board" และ task แบบ unchecked (spec test) — การติดตั้งจริงอยู่ใน checklist
- [ ] เสียบบอร์ดแล้วเปิดโปรแกรม flash → เลือกพอร์ตของบอร์ดให้เอง ไม่เลือกพอร์ต Bluetooth
- [ ] flash สำเร็จบนบอร์ดจริง แล้วบอร์ดตอบ `pong aimonitor-cyd 1` และจอกลับมาแสดงโควตาโดยไม่ต้องเปิดแอปใหม่
- [ ] ไม่มีบอร์ด / พอร์ตไม่ว่าง / esptool ล้ม → แสดงสาเหตุและ log ไม่ crash
- [x] เทสต์อัตโนมัติด้วย fake process / fake port: สร้างอาร์กิวเมนต์ esptool ถูกต้อง, หยุดและกลับมาเปิด DisplayFeed ถูกลำดับ, จับ exit code ที่ไม่ใช่ 0 ได้ — ✅ ทดสอบแล้ว 2026-11-26: Spec/Flashing (Application + Infrastructure) ด้วย fake runner/port/`.bat`
- [x] Check online แสดงรุ่นที่แนบมา / รุ่นล่าสุด / รุ่นที่ flash ล่าสุด ถูกต้อง (เทสต์ด้วย JSON ของ release ปลอม รวมกรณีไม่มีไฟล์ที่ตรงรูปแบบ) — ✅ ทดสอบแล้ว 2026-11-26: FirmwareCatalog spec tests ด้วย release JSON ปลอม รวมกรณีไม่มีไฟล์ตรงรูปแบบ
- [x] ไฟล์ที่ดาวน์โหลดมาแล้ว SHA-256 ไม่ตรง `digest` หรือไม่มี digest → ปฏิเสธไม่ flash (เทสต์อัตโนมัติ) — ✅ ทดสอบแล้ว 2026-11-26: FirmwareDownloader spec tests (digest ไม่ตรง / ไม่มี / รูปแบบผิด → ปฏิเสธ)
- [x] ไม่มีเน็ต / API ตอบ error / rate limit → แจ้งเหตุผล และยัง flash รุ่นที่แนบมาได้ — ✅ ทดสอบแล้ว 2026-11-26: FirmwareCatalog spec tests (network error / HTTP error / 403 rate limit → ข้อความเหตุผล) — การ flash รุ่นที่แนบมาหลังจากนั้นอยู่ใน checklist
- [x] `THIRD-PARTY-NOTICES.md` บันทึก esptool (GPL-2.0-or-later) และ firmware AIMonitor-ESP32 พร้อมรุ่นและที่มา — ✅ ทดสอบแล้ว 2026-11-26: ตรวจไฟล์: esptool v5.7.0 GPL-2.0-or-later และ AIMonitor-ESP32 v0.2.0 พร้อม URL ที่มา

## R-MINI-003 · ปุ่ม Login ขนาดเท่ากัน มี padding และกรอบแยกแต่ละ service

| | |
|---|---|
| สถานะ | 🧪 รอตรวจรับ (P5 รวมเข้า main แล้ว e80e662 · ติ๊กเฉพาะเกณฑ์ที่ทดสอบเองได้) — เดิม ✅ ตกลงแล้ว — ผู้ใช้รับรอง 2026-11-26: "รับรอง" |
| วันที่ | 2026-11-26 |
| แตะส่วนไหน | `src/AIMonitorMini.Tray/LoginWindow.cs` (layout ของหน้า Login) |
| เกี่ยวกับ | [[R-MINI-001]] หน้า Login |

**คุณระบุ:**
> 1. ผมอยากให้ปรับปุ่ม login ให้ขนาดเท่ากัน และมี margin ของตัวหนังสือบนปุ่มมากกว่านี้ รวมถึงมีกรอบแยกระหว่างผู้ให้บริการแต่ละคน

**ผมเข้าใจว่า:**
ปุ่ม Log in ของทุกแถว (Claude / Codex / AGY) กว้างและสูงเท่ากัน ตัวหนังสือบนปุ่มมีระยะห่างจากขอบมากขึ้น (padding)
แต่ละ service อยู่ในกรอบของตัวเอง (เส้นขอบ + ระยะห่างระหว่างกรอบ) เพื่อแยกกันชัดเจน

**ไม่รวม:**
- ไม่เปลี่ยนข้อความ สถานะ คำแนะนำ หรือ logic ของหน้า Login (polling, callback, refresh)
- ไม่เปลี่ยนหน้าต่างอื่น

**ตรวจรับเมื่อ:**
- [x] ปุ่ม Log in ทุกแถวกว้างและสูงเท่ากัน ไม่ว่าข้อความในแถวจะยาวแค่ไหน — เทสต์ `LoginLayoutAndPortChoiceSpecTests` (96×32 ทุกแถว รวม Refresh) · หน้าจอจริงรอคุณดู
- [ ] ตัวหนังสือบนปุ่มห่างขอบชัดเจน (ไม่ชิดขอบ) — ⏳ padding 12,4,12,4 มีเทสต์แล้ว · ความ "ชัดเจน" รอคุณดูด้วยตา
- [x] แต่ละ service มีกรอบของตัวเองแยกจากกัน — เทสต์ยืนยันว่าทุกแถวเป็น `Border` ของตัวเอง · หน้าต่างสูงตามเนื้อหา (K49.1) ไม่ตัดกรอบล่าง

## R-MINI-004 · พอร์ตถูก AIMonitor ตัวเดิมใช้ → ถามผู้ใช้ว่าจะปิดหรือหาพอร์ตใหม่

| | |
|---|---|
| สถานะ | 🧪 รอตรวจรับ (P5 รวมเข้า main แล้ว e80e662 · ติ๊กเฉพาะเกณฑ์ที่ทดสอบเองได้) — เดิม ✅ ตกลงแล้ว — ผู้ใช้รับรอง 2026-11-26: "รับรอง" |
| วันที่ | 2026-11-26 |
| แตะส่วนไหน | ตัวส่งข้อมูลจอ (`DisplayFeed` / การเปิดพอร์ต) · Tray (หน้าต่างถาม) · Infrastructure (หา process ของ AIMonitor) |
| เกี่ยวกับ | [[R-MINI-001]] เกณฑ์ "พอร์ตถูกโปรแกรมอื่นใช้" (ถูกแทนเฉพาะกรณี AIMonitor) · [[R-MINI-005]] |

**คุณระบุ:**
> 2. ถ้ามี AIMonitor ตัวเดิมใช้พอร์ตอยู่ ควรจะถามว่าให้ปิดไหม หรือให้หาใหม่

**ผมเข้าใจว่า:**
เมื่อเปิดพอร์ตของจอไม่ได้เพราะถูกใช้อยู่ และพบว่า AIMonitor ตัวเดิม (2.0 หรือ 1.3.x) กำลังทำงาน แอปเด้งหน้าต่างถามหนึ่งครั้งต่อเหตุการณ์ มีสามทาง:
- **ปิด AIMonitor** — ขอให้ปิดแบบปกติก่อน ถ้ายังไม่ปิดใน 10 วินาทีจึงถามอีกครั้งว่าจะบังคับปิดไหม แล้ว Mini ต่อพอร์ตเดิม
- **หาพอร์ตใหม่** — ไล่ `ping` พอร์ตที่ว่างจนเจอบอร์ดที่ตอบ `pong aimonitor-cyd 1`
- **ไม่ทำอะไร** — รอพอร์ตว่างแบบเดิม
ไม่ถามซ้ำทุกรอบที่ลองต่อใหม่ จะถามอีกเมื่อเกิดเหตุการณ์ใหม่ (พอร์ตกลับมาใช้ได้แล้วถูกยึดอีกครั้ง)

**ไม่รวม:**
- ไม่ปิด process อื่นที่ไม่ใช่ AIMonitor และไม่ปิดโดยไม่ถาม
- โปรแกรมอื่นที่ถือพอร์ต → เงียบและรอแบบเดิม (ตาม R-MINI-001)
- ไม่ถอนการติดตั้งหรือแก้ settings ของ AIMonitor ตัวเดิม

**ตรวจรับเมื่อ:**
- [ ] AIMonitor ตัวเดิมถือพอร์ต → ถามหนึ่งครั้งต่อเหตุการณ์ ไม่เด้งซ้ำทุกรอบ — ⏳ logic มีเทสต์ด้วย fake · ของจริงรอคุณตรวจ
- [ ] เลือก "ปิด AIMonitor" → AIMonitor ปิด (ปกติ หรือบังคับหลังยืนยัน) แล้ว Mini ต่อพอร์ตและจอแสดงค่า
- [ ] เลือก "หาพอร์ตใหม่" → ได้พอร์ตที่ตอบ pong หรือแจ้งว่าไม่พบ
- [ ] เลือก "ไม่ทำอะไร" → รอแบบเดิมและกลับมาส่งเองเมื่อพอร์ตว่าง
- [ ] โปรแกรมอื่น (ไม่ใช่ AIMonitor) ถือพอร์ต → ไม่ถาม — ⏳ logic มีเทสต์ด้วย fake · ของจริงรอคุณตรวจ

## R-MINI-005 · หน้า Flash ถามแบบเดียวกัน และค้นหาพอร์ตว่างได้

| | |
|---|---|
| สถานะ | 🧪 รอตรวจรับ (P5 รวมเข้า main แล้ว e80e662 · ติ๊กเฉพาะเกณฑ์ที่ทดสอบเองได้) — เดิม ✅ ตกลงแล้ว — ผู้ใช้รับรอง 2026-11-26: "รับรอง" |
| วันที่ | 2026-11-26 |
| แตะส่วนไหน | หน้าต่าง Flash (Tray) · `BoardPortFinder` / การตรวจพอร์ต (Application/Infrastructure) |
| เกี่ยวกับ | [[R-MINI-002]] · [[R-MINI-004]] |

**คุณระบุ:**
> 3. หน้า Flash Firmware ให้ทำเหมือน 2. รวมถึงค้นหาพอร์ตว่างด้วย

**ผมเข้าใจว่า:**
ในหน้า Flash ถ้าพอร์ตที่เลือกถูก AIMonitor ตัวเดิมใช้อยู่ จะถามสามทางแบบเดียวกับ R-MINI-004 ก่อน flash
และเพิ่มปุ่ม "ค้นหาพอร์ตว่าง" ที่ไล่ตรวจทุกพอร์ต แสดงสถานะของแต่ละพอร์ต (ว่าง / ถูกใช้ / เป็นบอร์ด CYD) แล้วเลือกพอร์ตบอร์ดที่ว่างให้เอง

**ไม่รวม:**
- ไม่ flash เองโดยไม่กดยืนยัน (ตาม R-MINI-002)
- ไม่ติดตั้ง driver ของ CH340/CP210x

**ตรวจรับเมื่อ:**
- [ ] พอร์ตที่เลือกถูก AIMonitor ตัวเดิมใช้ → ถามสามทางก่อน flash
- [ ] ปุ่ม "ค้นหาพอร์ตว่าง" แสดงสถานะของแต่ละพอร์ต
- [ ] เลือกพอร์ตบอร์ดที่ว่างให้เอง และไม่เลือกพอร์ต Bluetooth
- [ ] ทุกกรณียังต้องกดยืนยันก่อน flash — ⏳ เทสต์ `FlashBusyPortSpecTests` ยืนยันที่ view model · หน้าต่างจริงรอคุณตรวจ

## R-MINI-006 · ไม่ทำรุ่น portable

| | |
|---|---|
| สถานะ | 🧪 รอตรวจรับ (P5 รวมเข้า main แล้ว e80e662 · ติ๊กเฉพาะเกณฑ์ที่ทดสอบเองได้) — เดิม ✅ ตกลงแล้ว — ผู้ใช้ตัดสิน 2026-11-26 |
| วันที่ | 2026-11-26 |
| แตะส่วนไหน | `build_installer.ps1` · `docs/ARCHITECTURE.md` / `docs/TESTING.md` |
| เกี่ยวกับ | [[R-MINI-001]] เกณฑ์ `dotnet publish` · [[R-MINI-002]] |

**คุณระบุ** (ตอบคำถามเรื่อง "esptool.exe is missing" ที่เกิดจากการเปิด `installer_out\AIMonitorMini 0.1.0.exe`):
> ไม่ต้องทำรุ่น Portable ครับ เพราะเราต้องใช้เครื่องมือหลายชิ้น น่าจะไม่เหมาะ

**ผมเข้าใจว่า:**
สคริปต์ build ไม่ส่งออก exe แบบ portable ไปที่ `installer_out\` อีก เหลือแค่ `AIMonitorMini Setup <ver>.exe` วิธีติดตั้งที่รองรับมีทางเดียวคือ installer
(exe ใน `publish\` ยังเป็น self-contained เพื่อให้รันได้บนเครื่องที่ไม่มี .NET)

**ไม่รวม:**
- ไม่เปลี่ยนวิธี publish ภายใน (ยัง self-contained single-file)
- ไม่ทำ zip หรือรุ่นพกพาแบบอื่น

**ตรวจรับเมื่อ:**
- [x] `build_installer.ps1` สร้างเฉพาะ `installer_out\AIMonitorMini Setup <ver>.exe` ไม่มี exe portable — รันจริง 2026-11-26: ได้ `AIMonitorMini Setup 0.1.0.exe` ไฟล์เดียว และ `AIMonitorMini 0.1.0.exe` เดิมถูกลบออก
- [x] เอกสารไม่อ้างถึงรุ่น portable — grep `portable` ใน README/docs (ยกเว้นบันทึกการตัดสินใน SPEC) ไม่พบ

## R-MINI-007 · เมนู tray "ESP32 display…" เลือกมุมมองและรูปแบบของจอ

| | |
|---|---|
| สถานะ | 🧪 รอตรวจรับ (P6 รวมเข้า main แล้ว 8ee9589 · ติ๊กเฉพาะเกณฑ์ที่ทดสอบเองได้) — เดิม ✅ ตกลงแล้ว — ผู้ใช้รับรอง 2026-12-04: "รับรอง" |
| วันที่ | 2026-12-04 |
| แตะส่วนไหน | `MiniSettings` (ค่าใหม่สองค่า) · ตัวสร้างเฟรม JSON ของจอ (เพิ่มฟิลด์ `style` / `view` แบบไม่บังคับ) · Tray: หน้าต่างใหม่ + เมนู |
| เกี่ยวกับ | [[R-MINI-001]] (protocol v1) · AIMonitor R-029 (`D:\Dev\Apps\AIMonitor\Requirements.md`, `Docs/SPEC_R029.md`) · firmware R-003 / R-004 ใน `D:\Dev\ESP32\AIMonitor` |

**คุณระบุ:**
> ดึง requirements จาก AIMonitor และนำมาปรับในเมนูของโปรเจ็คต์นี้ครับ

**ผมเข้าใจว่า:**
ยก R-029 ของ AIMonitor มาที่ Mini: เพิ่มเมนู tray "ESP32 display…" เปิดหน้าต่างเล็กมีสองกลุ่ม
- View: Keep the board's choice / By quota type (Session / Weekly / Other) / By service (one page per service)
- Style: Keep the board's choice / Gauge / Bar

ปุ่ม OK / Cancel / Apply · ค่าตั้งต้น "Keep the board's choice" คือไม่ส่งฟิลด์ (บอร์ดใช้ค่าที่จำไว้)
ค่าอื่นส่งเป็น `"style":"gauge"|"bar"` และ `"view":"quota"|"service"` แบบไม่บังคับ ไปกับทุก snapshot ตามสัญญาเดียวกับ AIMonitor 2.1.0 (protocol ยังเป็น v1)
ข้อความหมายเหตุใต้แต่ละกลุ่มบอกว่าต้องใช้ firmware ที่รองรับ · กด Apply / OK แล้วจอเปลี่ยนโดยไม่ต้องรอรอบ refresh

**ไม่รวม:**
- ไม่แก้ firmware และไม่เปลี่ยน firmware ที่แถมใน installer (v0.2.0 ยังไม่รองรับ Bar · ตัวที่รองรับมีใน repo ESP32 แต่ยังไม่ออกรุ่น · By service ยังไม่มี firmware)
- ไม่ตั้งธีมสว่าง/มืดหรือการหมุนจอจาก PC (ยังใช้ปุ่มบนบอร์ด)
- ไม่ส่งข้อมูลอื่นเพิ่ม (ไม่มี token / account / email)
- ไม่ทำภาพจำลองหน้าจอบอร์ด

**ตรวจรับเมื่อ:**
- [ ] หน้าต่าง ESP32 display เลือกมุมมองและรูปแบบได้ ค่ายังอยู่หลังปิดเปิดแอป — ⏳ การบันทึก/โหลดมีเทสต์แล้ว · หน้าต่างจริงรอคุณตรวจ
- [ ] กด Apply / OK แล้วจอบอร์ด (firmware ที่รองรับ) เปลี่ยนภายใน 2 วินาที
- [x] เฟรม JSON: "Keep the board's choice" ไม่มีฟิลด์ · ค่าอื่นมีฟิลด์ตรงตัวสะกด — มีเทสต์ทุกแบบ — `DisplayFrameStyleViewSpecTests` ครบ 9 แบบ + ลำดับฟิลด์ + ความยาวบรรทัด · ค่าคงอยู่หลังบันทึก/โหลด ตรวจด้วย `SettingsEspDisplayRoundTripSpecTests`
- [ ] บอร์ด firmware v0.2.0 ยังแสดงผลเหมือนเดิมเมื่อได้รับเฟรมที่มีฟิลด์ใหม่

## R-MINI-008 · เมนู tray "About"

| | |
|---|---|
| สถานะ | 🧪 รอตรวจรับ (P6 รวมเข้า main แล้ว 8ee9589 · ติ๊กเฉพาะเกณฑ์ที่ทดสอบเองได้) — เดิม ✅ ตกลงแล้ว — ผู้ใช้รับรอง 2026-12-04: "รับรอง" |
| วันที่ | 2026-12-04 |
| แตะส่วนไหน | Tray (เมนู + หน้าต่างแสดงข้อความ) · `THIRD-PARTY-NOTICES.md` / license ที่แถมใน installer |
| เกี่ยวกับ | AIMonitor เมนู About |

**คุณระบุ:**
> ดึง requirements จาก AIMonitor และนำมาปรับในเมนูของโปรเจ็คต์นี้ครับ

**ผมเข้าใจว่า:**
เพิ่มเมนูย่อย "About" ใน tray มี Version… (ชื่อและเลข version ของ Mini และ firmware ที่แถม), License… และ Third-party notices… เปิดเป็นหน้าต่างข้อความอ่านอย่างเดียว

**ไม่รวม:**
- ไม่มี Check for updates ของตัวแอป, Readme และ About the developer
- ไม่ส่งข้อมูลใดออกเครือข่าย

**ตรวจรับเมื่อ:**
- [ ] Version แสดงเลขตรงกับ build และชื่อไฟล์ installer — ⏳ `AboutText` มีเทสต์แล้ว · ในแอปที่ติดตั้งรอคุณตรวจ
- [ ] License และ Third-party notices เปิดได้จากแอปที่ติดตั้งแล้ว และเนื้อหาตรงกับไฟล์ในโปรเจกต์
