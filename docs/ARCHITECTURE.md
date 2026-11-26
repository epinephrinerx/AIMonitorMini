# Architecture

เอกสารนี้อธิบายโครงสร้างและขอบเขตของ `AIMonitor Mini` ให้อัปเดตเมื่อมีการเปลี่ยน boundary, data flow, storage, public API หรือ dependency direction
รายละเอียดพฤติกรรมทั้งหมดอยู่ใน `docs/SPEC_MINI.md` (§7 เป็นต้นไปคือคำตัดสิน K-ruling ที่ทับ §0–§5)

## 1. System overview

แอป Windows ขนาดเล็กที่ทำงานบน system tray ดึงค่าโควตาของ Claude, OpenAI/Codex และ AGY แล้วส่งให้จอ AIMonitor-ESP32 ตาม protocol v1 ผู้ใช้หลักคือผู้ที่มีจอ ESP32 และไม่ต้องการติดตั้ง AIMonitor ตัวเต็ม

### Goals

- อ่านโควตาจาก login ที่ CLI ของแต่ละ provider สร้างไว้แล้ว (อ่านอย่างเดียว) และส่งให้จอผ่าน USB serial
- มีหน้า Login (สถานะ คำแนะนำ ปุ่มเปิด terminal), installer (Inno Setup) และการ flash firmware ESP32 ทั้งแบบที่มากับ installer และแบบตรวจออนไลน์

### Non-goals

- ไม่ทำ login/OAuth เอง ไม่เขียนไฟล์ใต้ `~/.claude`, `~/.codex`, AGY, `CLAUDE_CONFIG_DIR`, `CODEX_HOME` (G6)
- ไม่มี history, cost, Admin API/API key, budget, Gemini, OpenCode, update checker ของแอป (G3) และไม่แก้ AIMonitor 2.0 หรือ firmware

## 2. Context diagram

```text
 ผู้ใช้ ── tray icon / เมนู / หน้า Login / หน้า Flash
                     │
             [AIMonitorMini.exe (Tray)]
       ┌─────────────┼─────────────────────────┬────────────────────────┐
       │ อ่านไฟล์ login (read-only)            │ HTTPS                  │ child process
  ~/.claude · ~/.codex · AGY CLI          api.anthropic.com        codex app-server · agy · esptool.exe
       │                                   api.github.com (firmware)          │
       │                                   github.com/.../releases/download   │
       └──── USB serial (COMn, protocol v1) ──► AIMonitor-ESP32 ◄──── esptool flash ┘
```

Trust boundary: token อยู่ในเครื่องและส่งไปเฉพาะ endpoint เดิมของ provider ที่ 2.0 ใช้ · จอ, log และ GitHub ไม่เคยได้รับ token/account/อีเมล (G6, K30.10, K39.7)
· URL ดาวน์โหลด firmware ต้องขึ้นต้นด้วย prefix ของ repo AIMonitor-ESP32 หลัง normalize (K6, K35.4) และตรวจ SHA-256 digest

## 3. Repository map

```text
/
├── src/
│   ├── AIMonitorMini.Domain/          # readings, countdown, ตัดข้อความ — ไม่มี dependency
│   ├── AIMonitorMini.Application/     # DisplayFeed/DisplayFrame, RefreshAllUseCase, Login contracts, Flashing, Time (IClock, IDelay)
│   ├── AIMonitorMini.Infrastructure/  # Providers (Claude/OpenAi/Agy ที่ port จาก 2.0), Login, Settings (JSON), Windows (Run key, single instance),
│   │                                  # Serial port, Flashing (esptool runner, WMI board finder), Logging (FileLog)
│   └── AIMonitorMini.Tray/            # WPF + WinForms NotifyIcon, หน้า Login, หน้า Flash, Presentation (view models ที่ทดสอบได้)
├── tests/                             # Domain/Application/Infrastructure/Tray.Tests — Spec/** = Test Author, Ported/** = เทสต์จาก 2.0
├── installer/AIMonitorMini.iss        # Inno Setup
├── build_installer.ps1                # ดาวน์โหลด esptool/firmware ตาม pins → build → test → publish → ISCC
├── third_party/                       # pins.json (URL + SHA-256), README · downloads/ ไม่ commit
├── assets/icon.ico
├── docs/                              # AI_WORKFLOW, ARCHITECTURE, TESTING, SPEC_MINI
├── artifacts/                         # handoff prompt/report ของ agent (ไม่ใช่ของ runtime)
└── AIMonitorMini.sln · global.json · Directory.Build.props
```

## 4. Components and ownership

| Component | Responsibility | Public interface | Owner (phase) |
|---|---|---|---|
| `DisplayFeed` | ส่ง frame ให้จอ, reconnect, Suspend/Resume ระหว่าง flash | `Publish`, `SuspendAsync`, `Resume`, state | P1 |
| `RefreshAllUseCase` | เรียก provider ทุกตัว, timeout 60 s ต่อตัว, ทิ้งผลที่มาช้า | `RunAsync(request, ct)` | P2 |
| Provider clients | อ่านโควตา Claude / Codex / AGY (port จาก 2.0) | `IProviderQuotaClient.GetSnapshotAsync` | P2 |
| `LoginStatusProvider` / `LoginCommandLine` | สถานะ login ต่อ provider + คำสั่งเปิด terminal (allowlist) | `GetStatusesAsync`, `Build` | P2 |
| Tray `App` + Presentation | tray menu, tooltip, refresh timer/gate, single instance, `--flash` | `TrayMenuModel`, `TooltipText`, `LoginWindowViewModel` | P3 |
| Flashing | ตรวจ firmware ออนไลน์, ดาวน์โหลด, flash ด้วย esptool, verify ด้วย ping | `FirmwareCatalog`, `FirmwareDownloader`, `FirmwareFlasher` | P4 |
| Installer | ติดตั้งแบบ per-user, bundle esptool + firmware, uninstall สะอาด | `build_installer.ps1`, `AIMonitorMini.iss` | P4 |

## 5. Dependency rules

- Tray → Infrastructure → Application → Domain (ห้ามย้อนทาง ห้าม circular)
- Domain ไม่มี dependency · Application ห้ามอ้าง WPF/WinForms/System.IO.Ports/System.Management
- Infrastructure implement interface ที่ Application กำหนด (`IProviderQuotaClient`, `ILoginLauncher`, `IDisplayPort`, `IEsptoolRunner`, `IBoardPortFinder`, `ISettingsStore`)
- เวลาและการรอผ่าน `IClock` / `IDelay` เสมอ เพื่อให้ทดสอบได้โดยไม่รอจริง
- Package ใหม่ต้องบันทึกเหตุผลและ license ใน `THIRD-PARTY-NOTICES.md` (G5)

## 6. Runtime data flow

### Refresh → จอ

1. Timer (1/3/5/15 นาที หรือ custom) หรือ "Refresh now" ขอ refresh ผ่าน gate (ทีละรอบ, คิวได้หนึ่ง — K33.5, K37.6)
2. `RefreshAllUseCase` เรียก provider ทุกตัวพร้อมกัน แต่ละตัว timeout 60 s
3. `ReadingsBuilder` สร้าง readings (Detail chain K1) → `DisplayFeed.Publish` ส่ง frame protocol v1 ไป COM port ที่ตั้งไว้
4. Tray อัปเดตเมนูตอนเปิด (K37.1) และ tooltip ตามสถานะจอ

### Login

1. หน้า Login แสดงสถานะจาก `LoginStatusProvider` + snapshot ล่าสุด
2. กด Log in → เปิด terminal ด้วย `cmd /k` + คำสั่งจาก allowlist (K16, K25) → poll ทุก 5 s สูงสุด 10 นาที
3. เมื่อ refresh ใดเห็น SignedIn ครั้งแรก → refresh provider นั้นแล้ว publish (K33.6, K37.3)

### Flash

1. Check online: GitHub API latest release → asset `aimonitor-cyd-<tag>.bin` + digest (K15)
2. ดาวน์โหลด (≤ 8 MB, `.part` → rename, ตรวจ SHA-256) หรือใช้ firmware ที่มากับ installer
3. `DisplayFeed.SuspendAsync` (≤ 15 s) → esptool write_flash (timeout 180 s) → verify ด้วย ping บนพอร์ตเดียวกัน (15 s) → `Resume` เสมอใน finally (K5)

Failure behavior:

- Provider ล้ม/timeout → แถวนั้นแสดง error คงที่ ไม่กระทบ provider อื่น
- ไม่ได้ login → `Not signed in` + คำแนะนำ (K2, K3, K32.1) ไม่ใช่ error
- จอหลุด → `Display: Searching...` แล้วต่อใหม่เอง
- ดาวน์โหลด/flash ล้ม → ข้อความตาม K14/K15 ไม่ crash และจอกลับมาทำงาน (Resume)

## 7. Data model and storage

| Data | Purpose | Owner | Retention/notes |
|---|---|---|---|
| `settings.json` (`%APPDATA%\AIMonitorMini\`) | interval, DisplayPort, DisabledProviders, LoginPromptShown, LastFlashedFirmware | `JsonSettingsStore` | ผู้ใช้ลบได้; ไม่มี token |
| `mini.log` (+ backup) | log ข้อความคงที่ + ชื่อชนิด exception | `FileLog` | จำกัดขนาด 1 MB ต่อไฟล์ ตัดบรรทัดที่ยาวเกิน |
| firmware cache (`%LOCALAPPDATA%`) | firmware ที่ดาวน์โหลดแล้ว | `FirmwareDownloader` | ตรวจ SHA-256 ใหม่ทุกครั้งที่ใช้ |
| HKCU `...\Run\AIMonitorMini` | start with Windows | แอปเขียนเมื่อผู้ใช้เลือก | installer ไม่เขียน, uninstall ลบ |

- Source of truth ของโควตา: provider แต่ละราย (ไม่เก็บ history)
- ไม่มี database และ migration

## 8. Interfaces

### Device protocol

- AIMonitor-ESP32 protocol v1 ผ่าน USB serial — format ของ frame อยู่ใน `DisplayFrame` (port จาก 2.0) และ `docs/SPEC_MINI.md` §2

### Events and jobs

| Name | Producer | Consumer | Delivery/idempotency |
|---|---|---|---|
| Refresh round | timer / เมนู / sign-in callback | `RefreshAllUseCase` | ทีละรอบ, คิวหนึ่ง, ผลเก่าที่มาช้าถูกทิ้ง |
| `--flash` signal | instance ที่สอง | instance หลัก (EventWaitHandle) | idempotent — เปิดหน้าต่าง Flash เดิม (K12, K34.2) |

### External dependencies

| Dependency | Purpose | Timeout/retry | Failure impact |
|---|---|---|---|
| Claude usage API | โควตา Claude | ตาม client ที่ port จาก 2.0, รอบละ ≤ 60 s | แถว Claude แสดง error |
| `codex app-server` (JSON-RPC) | โควตา Codex | ≤ 60 s ต่อรอบ | แถว Codex แสดง error |
| `agy` CLI | โควตา AGY | ≤ 60 s ต่อรอบ | แถว AGY แสดง `Couldn't check` |
| GitHub API | ตรวจ firmware ล่าสุด | 10 s | `Could not check online: ...` |
| GitHub releases download | ดาวน์โหลด firmware | body 120 s | `Download failed: ...` |
| esptool v5.7.0 (bundled, pinned SHA-256) | flash | 180 s, kill tree | `Flash failed ...` + Resume |

## 9. Cross-cutting concerns

- Authentication: ใช้ login ที่ CLI ของ provider สร้างไว้ อ่านอย่างเดียว
- Configuration: `settings.json` ต่อผู้ใช้
- Secrets: ไม่เก็บ ไม่ log ไม่แสดง token/account/อีเมล (G6, K30.10, K39.7)
- Logging: ข้อความคงที่ + ชื่อชนิด exception เท่านั้น ห้าม log object ทั้งก้อน
- Rate limiting: GitHub 403/429 → ข้อความ rate limit · AGY rate limited → ข้อความคงที่
- Localization: UI ภาษาอังกฤษสั้นแบบ 2.0 (G7) · เวลาแสดง countdown ตาม K8

## 10. Quality attributes

| Attribute | Target | How verified |
|---|---|---|
| Robustness | provider ใด ๆ ค้างไม่ทำให้รอบ refresh ค้าง | Spec tests ของ RefreshAllUseCase |
| Device safety | เปิดพอร์ตไม่ reset บอร์ด, Resume หลัง flash ทุกกรณี | FirmwareFlasher tests + manual |
| Security/privacy | ไม่มีข้อมูลระบุตัวไปถึงจอ/log/GitHub | review (Reviewer1/2) + เทสต์ redaction |
| Install hygiene | uninstall ไม่เหลือไฟล์ ไม่กระทบ 2.0 | Spec/Build tests + manual |

## 11. Architecture decisions

การตัดสินใจทั้งหมดบันทึกเป็น K-ruling ใน `docs/SPEC_MINI.md` §7 เป็นต้นไป (K1–K39) แทน ADR แยกไฟล์

## 12. Known constraints and technical debt

- เทสต์ UI ของหน้าต่าง WPF (Login, Flash) และพฤติกรรม App-level (เมนู, single instance) เป็น manual
- regex progress ของ esptool และข้อความ PortBusy ยังไม่ได้ยืนยันกับ esptool v5.7.0 จริง (ต้องใช้บอร์ด)
