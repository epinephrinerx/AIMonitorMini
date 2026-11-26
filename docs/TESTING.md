# Testing

เอกสารนี้เป็นแหล่งข้อมูลหลักสำหรับวิธีตรวจสอบ `AIMonitor Mini`

## 1. Quick start

```powershell
dotnet restore AIMonitorMini.sln
dotnet build AIMonitorMini.sln -warnaserror          # G8: 0 warning (TreatWarningsAsErrors เปิดใน Directory.Build.props)
dotnet test AIMonitorMini.sln --no-build             # G8: ทุกชุดต้องผ่าน
dotnet format AIMonitorMini.sln --verify-no-changes  # G8: ไม่มีส่วนต่างของ format
```

ข้อกำหนดเบื้องต้น:

- Runtime: `.NET 10 สำหรับ Windows Desktop` (SDK ตาม `global.json`)
- Package manager: `NuGet ผ่าน dotnet CLI`
- Services ที่ต้องใช้: ไม่มี (เทสต์ไม่ใช้ network จริง ไม่เปิด COM port จริง ไม่รัน esptool จริง)
- ห้ามใช้ credential จริง และห้ามอ่าน/เขียน `~/.claude`, `~/.codex`, โฟลเดอร์ AGY, `CLAUDE_CONFIG_DIR`, `CODEX_HOME`

Agent ใน sandbox (Codex) ที่เขียน `%APPDATA%` หรือ compiler server ไม่ได้ ใช้สูตรใน `artifacts/handoff/codex-build-recipe.txt`
(NuGet config แบบ offline ใน `.sandbox/` + `-nodeReuse:false -p:UseSharedCompilation=false`)

## 2. Test levels

| Level | Purpose | Location | Command |
|---|---|---|---|
| Unit (Domain) | readings, countdown, trimming | `tests/AIMonitorMini.Domain.Tests` | `dotnet test tests/AIMonitorMini.Domain.Tests` |
| Unit (Application) | DisplayFeed, RefreshAll, LoginCommandLine, Flashing (fake port/clock/delay) | `tests/AIMonitorMini.Application.Tests` | `dotnet test tests/AIMonitorMini.Application.Tests` |
| Integration (Infrastructure) | settings JSON, FileLog, provider clients กับ fake HTTP/process, esptool runner กับ `.bat` ปลอม, build artefacts (`pins.json`, `.iss`, `build_installer.ps1` ผ่าน PowerShell AST) | `tests/AIMonitorMini.Infrastructure.Tests` | `dotnet test tests/AIMonitorMini.Infrastructure.Tests` |
| Presentation (Tray) | view model ของหน้า Login, เมนู, tooltip, countdown, startup args | `tests/AIMonitorMini.Tray.Tests` | `dotnet test tests/AIMonitorMini.Tray.Tests` |
| Ported 2.0 | เทสต์ของโค้ดที่ port จาก AIMonitor 2.0 (K30.9) | `tests/AIMonitorMini.Infrastructure.Tests/Ported/` | `dotnet test tests/AIMonitorMini.Infrastructure.Tests --filter FullyQualifiedName~Ported` |
| End-to-end / Smoke | ติดตั้ง, ต่อจอจริง, flash บอร์ดจริง | — | manual (§8) |

เทสต์ที่ Test Author เขียนจาก spec อยู่ใต้ `tests/**/Spec/**` (Writing Owner ห้ามแก้)

## 3. เลือกชุดตรวจสอบตามการเปลี่ยนแปลง

| Change | Required checks |
|---|---|
| Docs/comments only | ไม่ต้องรันเทสต์ |
| Domain / Application logic | เทสต์ของ project นั้น แล้วตามด้วย G8 ครบ |
| Provider / Login (Infrastructure) | Infrastructure.Tests ทั้ง `Spec/P2` และ `Ported` + Application.Tests |
| Tray / UI | Tray.Tests + manual checklist ที่เกี่ยวข้อง (§8) |
| Flashing / installer / build script | Application `Spec/Flashing` + Infrastructure `Spec/Build`, `Spec/Flashing` + parse `build_installer.ps1` |
| Shared / core code | G8 ครบทุก project |

## 4. Test design rules

- Test observable behavior ไม่ผูกกับ implementation detail โดยไม่จำเป็น
- ทุก bug fix ควรมี regression test ที่ fail ก่อน fix และ pass หลัง fix
- ครอบคลุม happy path, boundary, invalid input และ failure path ที่สำคัญ
- Tests ต้อง deterministic — เวลาใช้ `IClock` / `IDelay` (`AIMonitorMini.Application.Time`) ปลอม ไม่รอเวลาจริง
- ห้ามพึ่ง network จริง, COM port จริง, esptool จริง หรือ home folder จริง
- Mock เฉพาะ system boundary (HTTP handler, serial port, process runner, file system path)
- เทสต์ที่ port จาก 2.0 ห้ามแก้ assertion ของพฤติกรรมที่ยังคงอยู่ (K39.2); ตัดได้เฉพาะเคสของฟีเจอร์ที่ตัดออก

## 5. Test data and isolation

- ใช้ synthetic data เท่านั้น (token, account, อีเมลปลอม)
- แต่ละ test สร้างไฟล์ใน temp directory ของตัวเองและลบเมื่อจบ
- เทสต์ที่แก้ environment variable (เช่น `LOCALAPPDATA`, `PATH`) อยู่ใน xunit collection แบบ non-parallel และคืนค่าเดิมตอน dispose
- ไม่มี database

## 6. Coverage policy

- ไม่มี threshold เป็นตัวเลข ใช้ Inspector ขั้น B (mutation ด้วยมือ ≥ 12 ตัวต่อเฟส) เป็นตัวชี้วัดคุณภาพเทสต์
- ส่วนที่ทดสอบอัตโนมัติไม่ได้ (WPF window, การต่อจอจริง, flash จริง) ต้องอยู่ใน manual checklist

## 7. Quality gates (G8)

ก่อนรวม branch เข้า `main` ต้องผ่าน:

1. `dotnet build AIMonitorMini.sln -warnaserror` — 0 warning
2. `dotnet test AIMonitorMini.sln --no-build` — 0 failed
3. `dotnet format AIMonitorMini.sln --verify-no-changes`
4. Inspector ขั้น B + Reviewer1 + Reviewer2 ไม่มี blocker ค้าง (`docs/AI_WORKFLOW.md` §5.8)

CI configuration: ยังไม่มี (repo เป็น local) — รัน G8 ด้วยมือ

Flaky test ห้าม rerun จนเขียวแล้วละเลย ให้เก็บหลักฐานและส่ง Coding Owner ตัดสิน (ตัวอย่าง: K28, K39.1)

## 8. Manual verification

บันทึก environment, steps, expected/actual result โดยไม่ใส่ token/account/อีเมล

Critical smoke checklist (ผู้ใช้ตรวจครั้งเดียวตอนท้าย — รายการเต็มอยู่ใน `Requirements.md` เกณฑ์ที่ยังไม่ติ๊ก):

- ติดตั้งด้วย `installer_out\AIMonitorMini-Setup-<ver>.exe` → icon ขึ้นที่ tray, เมนูแสดงโควตา Claude/Codex/AGY
- ต่อจอ ESP32 → จอแสดงค่า, ถอด/เสียบสายแล้วกลับมาเอง, เปิดพอร์ตแล้วบอร์ดไม่ reset
- หน้า Login: สถานะ คำแนะนำ ปุ่ม Log in เปิด terminal ได้ และสถานะเปลี่ยนเองหลัง login
- Flash firmware ที่มากับ installer และ "Check online → Download & flash" แล้วจอกลับมาแสดงค่า
- Uninstall แล้วไม่เหลือไฟล์โปรแกรม และไม่กระทบ AIMonitor 2.0

## 9. Failure handling

1. เก็บ command, error และ environment
2. ยืนยันว่า reproduce ได้
3. แยกว่าเกิดจาก change ปัจจุบัน, pre-existing failure หรือ environment (เช่น temp อยู่คนละไดรฟ์กับ cwd)
4. เทสต์กับโค้ดขัดกัน → spec เป็นผู้ชี้ขาด ถ้า spec กำกวมให้ Coding Owner ตัดสินเป็น K-ruling ใน `docs/SPEC_MINI.md`
5. รัน targeted test ซ้ำ แล้วรัน G8 ครบ

## 10. Performance and security testing

- Performance: ไม่มี target เป็นตัวเลข (แอปเบา refresh ทุก 1–15 นาที)
- Security: ตรวจด้วย review ว่า token/account/อีเมลไม่ไปถึง log, จอ หรือ network (K30.10, K39.7) และ URL ดาวน์โหลด firmware ผูกกับ prefix ของ GitHub repo (K6, K35.4)
- Supply chain: esptool และ firmware ที่ bundle ตรวจ SHA-256 ตาม `third_party/pins.json` ตอน build; firmware ออนไลน์ตรวจ digest จาก GitHub API
- Dependency audit: `dotnet list package --vulnerable`

## 11. Release verification

ก่อน release:

- G8 ผ่านจาก commit ที่จะ release
- `.\build_installer.ps1` สร้าง installer และ portable exe ได้ (ตรวจ SHA-256 ของ esptool/firmware ผ่าน)
- smoke checklist §8 ผ่านบนเครื่องจริง
