# SPEC — AIMonitor Mini (R-MINI-001, R-MINI-002)

ผู้เขียน: Coding Owner · สถานะ: ร่าง รอ Inspector ขั้น A · 2026-11-26
ต้นทางโค้ด: `D:\Dev\Apps\AIMonitor2.0` (อ่านอย่างเดียว ห้ามแก้) — เรียกย่อว่า **2.0**
Protocol ของจอ: `https://github.com/epinephrinerx/AIMonitor-ESP32/blob/main/docs/PROTOCOL.md` (v1)

คำในเอกสารนี้: **ต้อง** = บังคับ · **ห้าม** = บังคับ · **ควร** = แนะนำ ทำต่างได้ถ้ามีเหตุผลเขียนไว้ใน handoff

## 0. กติการ่วมทุกเฟส

- G1 .NET SDK ตาม `global.json` ของ 2.0 (`10.0.401`, rollForward latestPatch) · `Directory.Build.props` คัดลอกจาก 2.0
  แล้วเปลี่ยน `VersionPrefix` เป็น `0.1.0`, `Product` เป็น `AIMonitor Mini` (คง Nullable, TreatWarningsAsErrors,
  EnforceCodeStyleInBuild, Deterministic) · คัดลอก `.editorconfig` ของ 2.0 ถ้ามี
- G2 namespace ราก `AIMonitorMini.*` · โค้ดที่คัดลอกจาก 2.0 เปลี่ยน namespace จาก `AIMonitor.` เป็น `AIMonitorMini.`
  และหัวไฟล์ใส่คอมเมนต์หนึ่งบรรทัด `// Ported from AIMonitor 2.0 <path เดิม>` (ไฟล์ใหม่ไม่ต้องใส่)
- G3 โค้ดที่คัดลอก **ต้องคงพฤติกรรมเดิม** ยกเว้นจุดที่ spec นี้สั่งตัด · ตัดได้เฉพาะส่วนที่ Mini ไม่ใช้
  (history, transcript, Admin API, cost, Gemini, OpenCode, ccusage, legacy migration, DPAPI, update checker ของแอป)
- G4 เทสต์ของ 2.0 ที่ครอบโค้ดที่คัดลอกมา **ต้องคัดลอกมาด้วย** (ปรับ namespace และตัดเคสของส่วนที่ถูกตัด) — นี่คือ
  regression baseline · เทสต์ใหม่ของ Mini เขียนโดย Test Author จาก spec นี้
- G5 test framework: xunit 2.9.3 + Microsoft.NET.Test.Sdk 17.14.1 + xunit.runner.visualstudio 3.1.4 + coverlet.collector
  6.0.4 (เหมือน 2.0) · ห้ามเพิ่ม package อื่นโดยไม่บันทึกเหตุผลและ license ใน `THIRD-PARTY-NOTICES.md`
- G6 ห้ามเขียนไฟล์ใด ๆ ใต้ `~/.claude`, `~/.codex`, โฟลเดอร์ของ AGY หรือ `CLAUDE_CONFIG_DIR`/`CODEX_HOME` · ห้ามส่ง
  token/account/email ไปที่จอ, log หรือ network ใด ๆ นอกจาก endpoint เดิมของ provider ที่ 2.0 ใช้
- G7 ข้อความใน UI เป็นภาษาอังกฤษสั้น ๆ แบบเดียวกับ 2.0
- G8 คำสั่งตรวจทุกเฟส: `dotnet build AIMonitorMini.sln -warnaserror` · `dotnet test AIMonitorMini.sln --no-build` ·
  `dotnet format AIMonitorMini.sln --verify-no-changes` — ต้องผ่านทั้งสาม

## 1. โครง solution

```text
AIMonitorMini.sln
global.json · Directory.Build.props · .editorconfig
src/AIMonitorMini.Domain/            net10.0           ไม่มี dependency
src/AIMonitorMini.Application/       net10.0           → Domain
src/AIMonitorMini.Infrastructure/    net10.0-windows   → Application, Domain · System.IO.Ports 10.0.0, System.Management 10.0.0 (P4)
src/AIMonitorMini.Tray/              net10.0-windows   → ทุกตัว · UseWPF + UseWindowsForms · WinExe · AssemblyName AIMonitorMini
tests/AIMonitorMini.Domain.Tests/ · tests/AIMonitorMini.Application.Tests/ · tests/AIMonitorMini.Infrastructure.Tests/ · tests/AIMonitorMini.Tray.Tests/
assets/icon.ico                      คัดลอกจาก 2.0 assets/icon.ico
installer/AIMonitorMini.iss · build_installer.ps1 (P4)
third_party/                         (P4) README ระบุที่มา · ไฟล์ดาวน์โหลดไม่ commit (อยู่ใน third_party/downloads/ ที่ .gitignore แล้ว)
```

Dependency direction: Tray → Infrastructure → Application → Domain · Application ห้ามอ้าง WPF/WinForms/System.IO.Ports

## 2. เฟส P1 — โครง + แกนข้อมูล (Writing Owner 1)

ครอบ R-MINI-001 เกณฑ์ข้อ 1, 4, 5, 6, 7 (ด้วย fake)

### 2.1 Domain (คัดลอก)
`DomainGuard`, `Severity` (+`SeverityLabels`), `SeverityRules`, `Meter`, `MeterReadingOrder`, `DetectionInfo`
(+`DetectionState`), `ProviderSnapshot` — ตัดจาก `ProviderSnapshot`: `Stats`, `History`, `HistoryError`,
`AdminApiConnected`, `AdminOnly` และ type ที่ตามมา (`Stat`, `UsageHistory` ฯลฯ ไม่คัดลอก)

### 2.2 Application
- คัดลอก: `Time/IClock`, `Providers/IProviderQuotaClient`, `Providers/ProviderSnapshotRequest` (ตัด HistoryDays/Metric/
  IncludeHistory ออก คงแค่ `DisabledProviders` และ `OnlyProviderId`), `Display/ISerialDisplayPort`, `Display/DisplayFeed`
- **D1 `DisplayFeed` เพิ่มความสามารถให้ P4:** `Task SuspendAsync(CancellationToken)` — หยุดส่ง ปิดพอร์ต และ resolve เมื่อ
  พอร์ตถูกปิดจริงแล้ว (State = `Off`) · `void Resume()` — กลับไปใช้ค่า enabled/port ก่อน suspend และเริ่มหาใหม่ทันที ·
  ระหว่าง suspend การเรียก `Configure` ให้จำค่าไว้แต่ไม่เปิดพอร์ต · `Publish` ยังจำเฟรมล่าสุด และส่งทันทีหลัง resume
  เชื่อมต่อได้ · Suspend ซ้อนกันสองครั้งต้อง Resume สองครั้ง (นับ depth) · พฤติกรรมอื่นของ DisplayFeed ห้ามเปลี่ยน
  (heartbeat 30 s, retry 15 s, probe 1.5 s, อ่าน ≤ 6 บรรทัดหา pong)
- **D2 `DisplayReading` / `DisplayWindow` (ใหม่ แทน `TrayReading`/`MeterDisplayItem` ของ 2.0):**
  ```csharp
  public sealed record DisplayWindow(string Title, string Subtitle, double? Percent, Severity Severity,
      DateTimeOffset? ResetsAt, string? LockedReason, bool IsFiveHour);
  public sealed record DisplayReading(string ProviderId, string ProviderName, string Status,
      IReadOnlyList<DisplayWindow> Windows, bool IsStale);
  ```
- **D3 `ReadingsBuilder` (ใหม่ — รวม `ProviderTabViewModel.UpdateFromSnapshot` บรรทัด 622–690 กับ `TrayReadings.Build`
  ของ 2.0):** `IReadOnlyList<DisplayReading> Build(IEnumerable<(string Id, string Name, ProviderSnapshot? Snapshot)>)`
  เป็น instance ที่จำ last-good ต่อ provider ไว้ภายใน
  - `DisplayWindow` หนึ่งตัวต่อ `Meter` ตามลำดับใน snapshot (ไม่เรียงใหม่): `Percent` = `Meter.Percent` (null คงเป็น null),
    `Severity` = `Meter.EffectiveSeverity`, `IsFiveHour` = มี Percent และ (`Kind == "session"` หรือ Subtitle trim แล้วเท่ากับ
    `5-hour window` แบบไม่สนตัวพิมพ์)
  - `Status`: ถ้า `snapshot.Detection` ไม่ null → `Connected` / `Limited` / `Expired` / `Not connected` ตาม `DetectionState`
    (Connected/Limited/Expired; ค่าอื่น = Not connected) · ถ้า null → `Connected` เมื่อ `snapshot.Ok`, `Error` เมื่อมี Error,
    ไม่งั้น `Not connected` · snapshot เป็น null (ยังไม่เคย refresh) → `Checking...`
  - "configured" = Detection null ? `snapshot.Ok` : state ∈ {Connected, Limited, Expired}
  - configured และมี meter ≥ 1 → ใช้ windows นี้และจำเป็น last-good · ไม่งั้น → ใช้ last-good (ถ้ามี) และ `IsStale = true`
    เฉพาะเมื่อ last-good มี ≥ 1 window · ไม่มี last-good → windows ว่าง, `IsStale = false`
- **D4 `DisplayFrame` (ย้ายจาก Presentation ของ 2.0 มาที่ Application/Display, รับ `IReadOnlyList<DisplayReading>`):**
  เหมือน 2.0 ทุกค่าคงที่และกฎ (`Label`, `Fit`, ตัด window ท้ายจนบรรทัด ≤ 4000, 6 provider × 8 window) ·
  `err` = `Fit(Status, 47)` เมื่อ Windows ว่าง ไม่งั้น `""` · `pct` = round(max(0, Percent), 1) หรือ `null` ·
  `reset` = unix seconds หรือ 0 · `lock` = Fit(LockedReason ?? "", 31)
- **D5 `MiniSettings` + `ISettingsStore`:**
  ```csharp
  public sealed record MiniSettings {
      int RefreshIntervalSeconds = 180;   // clamp 30..86400 เมื่อโหลด
      string DisplayPort = "auto";        // "auto" หรือ "COMn"
      bool StartWithWindows = false;
      string? LastFlashedFirmware = null; // เช่น "v0.2.0" (P4 เขียน)
  }
  ```
  เก็บที่ `%APPDATA%\AIMonitorMini\settings.json` (UTF-8, camelCase) · ไฟล์ไม่มี/อ่านไม่ได้/JSON เสีย → ใช้ค่าเริ่มต้น
  ไม่ throw และไม่เขียนทับไฟล์เสียจนกว่าจะมีการ save ครั้งถัดไป · ฟิลด์ที่ไม่รู้จักให้ข้าม · save แบบ atomic
  (คัดลอก `AtomicFileWriter` ของ 2.0)
- **D6 `IStartupRegistrar`** (คัดลอก interface) — ค่า Run key ชื่อ `AIMonitorMini`, ค่าเป็น `"<exe path>" --tray`

### 2.3 Infrastructure (P1)
คัดลอก `SerialPortDisplayPort` (DTR/RTS ปิด, 115200 8N1, NewLine `\n`), `SystemClock`, `AtomicFileWriter`,
`WindowsStartupRegistrar` (เปลี่ยนชื่อค่าเป็น `AIMonitorMini`), `NamedMutexSingleInstance` (ชื่อ mutex
`Local\AIMonitorMini.SingleInstance`) · ใหม่: `JsonSettingsStore : ISettingsStore`

### 2.4 Tray project (P1)
แค่ `App.xaml` ว่างที่สร้าง solution ได้ (`ShutdownMode=OnExplicitShutdown`, ไม่มีหน้าต่าง) — เนื้อหาจริงอยู่ P3

## 3. เฟส P2 — providers + สถานะ login (Writing Owner 2)

ครอบ R-MINI-001 เกณฑ์ข้อ 8, 9, 11

- **V1 Claude:** คัดลอก `Providers/Claude/*` ยกเว้น `AnthropicAdminUsageClient`, `ClaudeTranscriptStore`,
  `ClaudeTranscriptPathResolver` · `ClaudeLiveQuotaClient` ตัด constructor arg/field/branch ของ transcript, history และ
  admin key ออก โดย OAuth usage path (`/api/oauth/usage` เดิม) และ `ClaudeQuotaParser` คงเดิมทุกบรรทัด ·
  หลังตัด ต้องไม่มีโค้ดใดเปิดไฟล์ใต้ `projects/` ของ Claude
- **V2 OpenAI/Codex:** คัดลอก `Providers/OpenAi/*` ที่ Codex path ใช้ (`CodexAppServerLauncher`, `CodexJsonRpcClient`,
  `CodexProcess*`, `CodexExecutableLocator`, `CodexEnvironmentSanitizer`, `CodexOAuth*`, `CodexQuotaMapper`,
  `BoundedLineReader`, `TextReaderDrain`, `JwtClaimsReader`, `OpenAiJwt`, `OpenAiEpoch`, path resolvers และ
  ตัวช่วยที่ compile ต้องใช้) · `OpenAiLiveQuotaClient` เหลือ Codex ChatGPT-login path อย่างเดียว ตัด Admin API,
  API key, monthly budget และ HTTP ออก · ไม่มี Codex login → snapshot Not connected พร้อม SetupHint เดิมส่วน Codex
- **V3 AGY:** คัดลอก `Providers/Agy/*` ทั้งชุดไม่แก้พฤติกรรม
- **V4 provider ids/ชื่อ:** `claude`/`Claude` · `openai`/`Codex` · `agy`/`Antigravity` (ชื่อตรงกับ README ของ firmware)
- **V5 `RefreshAllUseCase` (Application, ใหม่):** เรียก 3 client พร้อมกัน แต่ละตัวมี timeout 60 s · client ที่ throw
  (นอกจาก cancel ของผู้เรียก) หรือ timeout → snapshot error ของ provider นั้นด้วยข้อความ `Refresh failed` / `Timed out`
  ส่วน provider อื่นไม่กระทบ · คืน `IReadOnlyDictionary<string, ProviderSnapshot>`
- **V6 `LoginState` + `ILoginStatusProvider` (Application port, Infrastructure implement):**
  ```csharp
  public enum LoginState { Checking, SignedIn, NotSignedIn, Expired, ToolMissing }
  public sealed record LoginStatus(string ProviderId, LoginState State, string Detail, string? LoginCommand);
  ```
  - Claude: อ่าน `ClaudeCredentialReader` (read-only) → Found = SignedIn · Expired = Expired · Missing/Invalid =
    NotSignedIn · ถ้าไม่ใช่ SignedIn และหา `claude` (`claude.exe`/`claude.cmd`) บน PATH และ `%USERPROFILE%\.local\bin`
    ไม่เจอ → ToolMissing · LoginCommand = `"<path>" auth login`
  - Codex: `CodexExecutableLocator` ไม่เจอ → ToolMissing · ไม่งั้นอ่าน `CodexOAuthFileReader` → Found = SignedIn ·
    Expired = Expired · Missing/Invalid = NotSignedIn · LoginCommand = `"<path>" login`
  - AGY: หา `agy.exe` ด้วยวิธีเดียวกับ `AgyUsageRunner` ไม่เจอ → ToolMissing · ไม่งั้นดู snapshot ล่าสุดของ AGY ที่ส่งเข้ามา:
    ไม่มี → Checking · Ok → SignedIn · อื่น ๆ → NotSignedIn (Detail = Error ของ snapshot) · LoginCommand = `"<path>"`
    (เปิด AGY แบบ interactive ซึ่งพาไป sign in)
  - ToolMissing → LoginCommand = null · Detail บอกชื่อเครื่องมือที่ต้องติดตั้ง
  - Detail ห้ามมี token, email หรือ path ของไฟล์ credential
- **V7 `ILoginLauncher` (Application port):** `void Launch(string command)` — Infrastructure เปิด console ใหม่ด้วย
  `cmd.exe /k <command>` (`UseShellExecute = true`) · ห้ามส่ง input ใด ๆ เข้า process นั้น · ห้ามรอผล

## 4. เฟส P3 — tray + หน้า Login (Writing Owner 2)

ครอบ R-MINI-001 เกณฑ์ข้อ 2, 3, 12, 13

- **T1 startup:** single instance (ตัวที่สองจบเงียบ ๆ) · โหลด settings · เริ่ม `DisplayFeed` ด้วย `Configure(true, DisplayPort)` ·
  refresh ทันที แล้วทุก `RefreshIntervalSeconds` · ไม่มีหน้าต่างหลัก ไม่มีปุ่มบน taskbar
- **T2 หลัง refresh ทุกรอบ:** `ReadingsBuilder.Build` → `DisplayFeed.Publish(now => DisplayFrame.Build(readings, now, localOffset(now)))`
  → อัปเดตเมนูและ tooltip
- **T3 tray icon:** `assets/icon.ico` · tooltip ≤ 63 ตัวอักษร: `AIMonitor Mini · <display state>`
- **T4 เมนูคลิกขวา (เรียงตามนี้):**
  1. ต่อ provider: หัวข้อ `<Name>` (disabled) + บรรทัดละ window: `<Label>  <pct|-->%  · resets <countdown>`
     (countdown `2h 05m` / `3d 04h` / `now`; ไม่มี reset → ละไว้; stale → ต่อท้าย ` (stale)`) · ไม่มี window → `<Status>`
  2. `Display: Connected (COM5)` / `Display: Searching...` / `Display: Paused (flashing)` (disabled)
  3. `Display port` ▸ `Auto` + รายชื่อพอร์ตปัจจุบัน (radio; เลือกแล้ว save + `Configure`)
  4. `Refresh now` · `Login...` · `Flash ESP32 board...` (P4 ใส่หน้าต่างจริง; P3 ใส่ hook ที่ปิดไว้ได้)
  5. `Start with Windows` (check; ใช้ `IStartupRegistrar` + save) · `Exit`
- **T5 Exit:** หยุด timer, `DisplayFeed.Dispose()`, ซ่อน/ทิ้ง NotifyIcon, `Shutdown()` — process ต้องจบภายใน 5 s
- **T6 หน้าต่าง Login (WPF, เล็ก, เปิดได้ครั้งละหนึ่ง):** หนึ่งแถวต่อ provider: ชื่อ · สถานะ (`Signed in` / `Not signed in`
  / `Expired` / `Not installed` / `Checking...`) · Detail · คำแนะนำคงที่ต่อ provider (ดูข้างล่าง) · ปุ่ม `Log in`
  (disabled เมื่อ LoginCommand null) · ปุ่ม `Refresh` ของหน้าต่าง
  - คำแนะนำ: Claude — "Signs in through Claude Code. AIMonitor Mini only reads that login." · Codex — "Signs in with your
    ChatGPT account through Codex. AIMonitor Mini only reads that login." · Antigravity — "Opens AGY; sign in when it asks.
    AIMonitor Mini only reads that login." · ToolMissing — "Install <tool> and make sure it is on PATH."
  - ตรวจสถานะใหม่เมื่อ: เปิดหน้าต่าง · หน้าต่างได้ focus กลับ (`Activated`) · กด Refresh · ทุก 5 s ขณะที่มีแถวที่กด Log in
    ไปแล้วและยังไม่ SignedIn (หยุดหลัง 10 นาที) — เมื่อแถวไหนเปลี่ยนเป็น SignedIn ให้สั่ง refresh provider นั้นทันที
- **T7 เปิด Login เอง:** หลังได้สถานะครั้งแรกของ launch นั้น ถ้าไม่มี provider ไหนเป็น SignedIn → เปิดหน้าต่าง Login
- **T8 ข้อผิดพลาด:** ไม่มี MessageBox จากการ refresh/serial · exception ที่ไม่คาดใน UI thread ต้องไม่ทำให้ process ตาย
  (log ลง `%LOCALAPPDATA%\AIMonitorMini\logs\mini.log` ขนาดไม่เกิน 1 MB หมุนไฟล์หนึ่งรุ่น; ห้าม log token/response body)
- **T9 อาร์กิวเมนต์:** ไม่มี / `--tray` = ปกติ · `--flash` = ปกติ + เปิดหน้าต่าง Flash ทันที (ถ้ามี instance อยู่แล้ว
  instance ใหม่ส่งสัญญาณให้ตัวเดิมเปิดหน้าต่าง Flash แล้วจบ — ใช้ named EventWaitHandle `Local\AIMonitorMini.OpenFlash`)

## 5. เฟส P4 — installer + flasher + ตรวจ firmware ออนไลน์ (Writing Owner 1)

ครอบ R-MINI-001 เกณฑ์ข้อ 10, 14 และ R-MINI-002 ทุกข้อ

### 5.1 ของที่ล็อกไว้
| ของ | รุ่น | URL | SHA-256 |
|---|---|---|---|
| esptool (Windows standalone) | v5.7.0 | `https://github.com/espressif/esptool/releases/download/v5.7.0/esptool-v5.7.0-windows-amd64.zip` | `c97911246149141eab535b3a6dd5367cd3c16ba17098bce27ac6af780708c9e9` |
| firmware | v0.2.0 | `https://github.com/epinephrinerx/AIMonitor-ESP32/releases/download/v0.2.0/aimonitor-cyd-v0.2.0.bin` | `9778201bb55badc72418c8bcf497796dabeaf2b56f390e02ba803442082fd6b6` |

ค่าเหล่านี้อยู่ใน `third_party/pins.json` ที่เดียว (สคริปต์ build อ่านจากที่นั่น)

### 5.2 `build_installer.ps1` (UTF-8 with BOM)
พารามิเตอร์ `-IsccPath`, `-SkipInstaller`, `-SkipTests` · ขั้นตอน: อ่าน VersionPrefix จาก `Directory.Build.props` →
ดาวน์โหลดของใน 5.1 ลง `third_party/downloads/` (มีไฟล์และ hash ตรงแล้วข้ามการดาวน์โหลด) → ตรวจ SHA-256 ไม่ตรง =
`throw` ข้อความ `SHA-256 mismatch for <file>: expected <x>, got <y>` และ exit ≠ 0 → แตก zip เอา `esptool.exe`
→ `dotnet build -c Release` → `dotnet test` (ยกเว้น -SkipTests) → `dotnet publish src/AIMonitorMini.Tray -c Release -r win-x64
--self-contained true -p:PublishSingleFile=true -o publish/win-x64` → คัดลอก `esptool.exe` ไป `publish/win-x64/tools/esptool/`
และ firmware ไป `publish/win-x64/firmware/` → ISCC (`/DAppVersion=<ver>`) → `installer_out/AIMonitorMini Setup <ver>.exe`
และสำเนา portable `installer_out/AIMonitorMini <ver>.exe` · หา ISCC: `-IsccPath` → `ISCC.exe` บน PATH →
`%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe` → `D:\Dev\Apps\AIMonitor2.0\artifacts\tools\inno\compiler\ISCC.exe` · ไม่เจอ = error ชัดเจน

### 5.3 `installer/AIMonitorMini.iss`
AppId ใหม่ `{{8E4B2C71-5A3D-4F6E-9B12-7C0D3A9E5F41}` · AppName `AIMonitor Mini` · Publisher `Apichart Chantanis` ·
`PrivilegesRequired=lowest` · `DefaultDirName={localappdata}\Programs\AIMonitorMini` · `CloseApplications=yes` ·
ไฟล์: ทุกอย่างใน `publish/win-x64` + `LICENSE` + `THIRD-PARTY-NOTICES.md` · Start Menu: `AIMonitor Mini`, `Flash ESP32 board`
(`AIMonitorMini.exe --flash`), Uninstall · `[Run]` postinstall: `Start AIMonitor Mini` (ติ๊กไว้) และ
`Flash the ESP32 board now` (`--flash`, `Flags: postinstall unchecked nowait`) · ห้ามมี registry Run key ใน installer ·
`[UninstallRun]` ปิด process `AIMonitorMini.exe` ก่อนลบ · ห้ามใช้ AppId, ชื่อโฟลเดอร์หรือ exe ของ AIMonitor 2.0

### 5.4 Flasher (Application + Infrastructure + หน้าต่าง WPF ใน Tray)
- **F1 `IBoardPortFinder`:** คืนรายการ `(PortName, Description, IsLikelyBoard)` · Infrastructure ใช้ WMI
  `Win32_PnPEntity` ที่ชื่อมี `(COMn)` · `IsLikelyBoard` = VID:PID เป็น `1A86:7523`, `1A86:55D4` (CH340/CH9102) หรือ
  `10C4:EA60` (CP210x) · พอร์ต Bluetooth (`BTHENUM`) ไม่ใช่บอร์ดเสมอ · เลือกพอร์ตเริ่มต้น = บอร์ดตัวแรกตามชื่อพอร์ต
  (เรียงตามตัวเลข) ไม่มีบอร์ด → ไม่เลือก และแสดง "No ESP32 board found. Check the USB cable and the CH340/CP210x driver."
  พร้อมลิงก์ไปหน้า driver ของผู้ผลิต
- **F2 `IEsptoolRunner`:** รัน `<install>\tools\esptool\esptool.exe --chip esp32 --port <COMn> --baud 460800 write-flash 0x0 "<bin>"`
  (เรียงอาร์กิวเมนต์ตามนี้เป๊ะ) ด้วย `ProcessStartInfo` (ไม่ใช้ shell, CreateNoWindow) อ่าน stdout/stderr ทีละบรรทัด ·
  progress = เลข `NN` จากบรรทัดที่ตรง `\((\d{1,3}) ?%\)` · timeout รวม 180 s → kill · คืน exit code + log ทั้งหมด
- **F3 `FirmwareFlasher` (Application):** ลำดับ `await DisplayFeed.SuspendAsync()` → run esptool → ไม่ว่าผลเป็นอย่างไร
  ภายใน `finally` เรียก verify (ถ้า exit 0) แล้ว `DisplayFeed.Resume()` เสมอ · verify = เปิดพอร์ตเดิมผ่าน `ISerialDisplayPort`,
  รอได้สูงสุด 15 s: ส่ง `ping` ทุก 1 s จนได้ `pong aimonitor-cyd 1` แล้วปิดพอร์ต · ผล: `Succeeded` (exit 0 + pong) ·
  `FlashedNoReply` (exit 0 ไม่มี pong) · `PortBusy` (esptool log มี `could not open port` / `PermissionError` / `Access is denied`) ·
  `Failed` (exit ≠ 0 อื่น ๆ) · `Succeeded` แล้ว save `LastFlashedFirmware = <version>`
- **F4 `FirmwareCatalog`:** bundled = ไฟล์ `<install>\firmware\aimonitor-cyd-v<semver>.bin` (ตัวเดียว; รุ่นจากชื่อไฟล์) ·
  online = `GET https://api.github.com/repos/epinephrinerx/AIMonitor-ESP32/releases/latest` header `User-Agent: AIMonitorMini/<ver>`
  และ `Accept: application/vnd.github+json` ไม่มี token · timeout 10 s · ใช้ `tag_name` และ asset แรกที่ชื่อตรง
  `^aimonitor-cyd-v(\d+)\.(\d+)\.(\d+)\.bin$` · ไม่มี asset ที่ตรง → "Latest release has no firmware file" · HTTP 403/429 →
  "GitHub rate limit reached. Try again later." · อื่น ๆ/ไม่มีเน็ต → "Could not check online: <สาเหตุสั้น>" · เปรียบเทียบรุ่น
  แบบ semver ตัวเลข (ไม่สน pre-release; release ที่ `prerelease=true` ไม่นับ)
- **F5 ดาวน์โหลด:** ลง `%LOCALAPPDATA%\AIMonitorMini\firmware\<asset name>` (ไฟล์ชั่วคราว `.part` แล้ว rename) · ขนาดสูงสุด 8 MB ·
  `digest` ต้องเป็น `sha256:<64 hex>` และตรงกับ SHA-256 ของไฟล์ (เทียบไม่สนตัวพิมพ์) ไม่งั้นลบไฟล์และปฏิเสธ
  "Downloaded firmware failed the integrity check" · ไม่มี digest → ปฏิเสธ "Release has no checksum; not flashing"
- **F6 หน้าต่าง Flash:** แสดง `Bundled firmware: v0.2.0` · `Latest online: vX / checking... / <error>` ·
  `Last flashed by Mini: vY / Unknown` · หมายเหตุ "The board does not report its firmware version." · dropdown พอร์ต +
  ปุ่ม refresh พอร์ต · ปุ่ม `Flash bundled vX` · ปุ่ม `Download & flash vZ` (แสดงเมื่อ online ใหม่กว่า bundled) · ปุ่ม
  `Check online` · progress bar · log (read-only, ปุ่ม `Copy log`) · ทุกการ flash ต้องผ่าน dialog ยืนยัน "This replaces the
  firmware on the board at COMn. Continue?" · ตรวจออนไลน์เองครั้งเดียวเมื่อเปิดหน้าต่าง · ระหว่าง flash ปิดปุ่มทั้งหมด
  และห้ามปิดหน้าต่าง (ถามยืนยัน → ไม่อนุญาตจนกว่าจะจบ)
- **F7 `THIRD-PARTY-NOTICES.md`:** esptool v5.7.0 (Espressif, GPL-2.0-or-later, URL) · firmware AIMonitor-ESP32 v0.2.0
  (GPL-3.0, URL) · System.IO.Ports / System.Management (MIT, .NET Foundation)

## 6. นอก spec (ห้ามทำ)
ดู "ไม่รวม" ของ R-MINI-001 และ R-MINI-002 ใน `Requirements.md` — ถ้าต้องตัดสินเรื่องที่ spec ไม่ได้เขียน ให้ถาม Coding Owner
