# SPEC — AIMonitor Mini (R-MINI-001, R-MINI-002)

ผู้เขียน: Coding Owner · สถานะ: **นิ่งแล้ว** — ผ่าน Inspector ขั้น A และปิดครบ 17 ข้อ (ดู §7 ซึ่งมีผลเหนือข้อความใน §0–§5 เมื่อขัดกัน) · 2026-11-26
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
      string Detail, IReadOnlyList<DisplayWindow> Windows, bool IsStale);
  ```
  (`Detail` — เหตุผลสั้นที่ส่งเป็น `err` ดู K1)
- **D3 `ReadingsBuilder` (ใหม่ — รวม `ProviderTabViewModel.UpdateFromSnapshot` บรรทัด 622–692 กับ `TrayReadings.Build`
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
  `err` = `Fit(Detail, 47)` เมื่อ Windows ว่าง (เหมือน 2.0 ที่ใช้ `reading.Detail`) ไม่งั้น `""` · `pct` = round(max(0, Percent), 1) หรือ `null` ·
  `reset` = unix seconds หรือ 0 · `lock` = Fit(LockedReason ?? "", 31)
- **D5 `MiniSettings` + `ISettingsStore`:**
  ```csharp
  public sealed record MiniSettings {
      int RefreshIntervalSeconds = 180;   // clamp 30..86400 เมื่อโหลด
      string DisplayPort = "auto";        // "auto" หรือ "COMn"
      bool StartWithWindows = false;
      string? LastFlashedFirmware = null; // เช่น "v0.2.0" (P4 เขียน)
      bool LoginPromptShown = false;      // K4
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
  public enum LoginState { Checking, SignedIn, NotSignedIn, Expired, ToolMissing, Unknown }
  public sealed record LoginCommand(string ExecutablePath, IReadOnlyList<string> Arguments);
  public sealed record LoginStatus(string ProviderId, LoginState State, string Detail, LoginCommand? LoginCommand);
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
- **V7 `ILoginLauncher` (Application port):** `bool TryLaunch(LoginCommand command)` — Infrastructure เปิด console ใหม่ด้วย
  `cmd.exe /k <command>` (`UseShellExecute = true`) · ห้ามส่ง input ใด ๆ เข้า process นั้น · ห้ามรอผล · รายละเอียด quoting
  และกรณีล้มอยู่ที่ K16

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

## 7. คำตัดสินของ Coding Owner ต่อ Inspector ขั้น A (2026-11-26)

ที่มา: `artifacts/handoff/inspector-A.report.md` (ข้อ 1–17) · Kn ตรงกับข้อ n ของรายงาน · ข้อในหมวดนี้มีผลเหนือ §0–§5

- **K1 เหตุผลบนจอ (D2–D4, P1):** `ReadingsBuilder` ตั้ง `Detail` ตามลำดับแรกที่ไม่ว่าง:
  (1) snapshot null → `Checking...` · (2) `snapshot.Error` · (3) `snapshot.Detection?.Hint` · (4) `snapshot.SetupHint` ·
  (5) `Status` — แล้วแทนอักขระควบคุม (`\r`, `\n`, `\t`) ด้วยช่องว่าง · timeout/throw ของ V5 มาในรูป `Error` จึงตกข้อ (2) ·
  `err` ส่งเฉพาะเมื่อ `Windows` ว่าง (รวมกรณีไม่มี last-good) · stale ที่ยังมี window → `err = ""` ·
  เทสต์ `DisplayFrame` ที่คัดลอกจาก 2.0 ยังใช้ได้ เพราะ 2.0 ก็เขียน `reading.Detail` ลง `err` — ต่างกันแค่ค่าที่ป้อนเข้า
- **K2 คำแนะนำ Codex (V2, P2):** ใช้ค่าคงที่ใหม่ของ Mini แทน SetupHint ของ 2.0 ในทุก snapshot และทุก Detection.Hint ของ Codex:
  `Sign in to Codex with your ChatGPT account (run "codex login"). AIMonitor Mini only reads that login.` ·
  ข้อความใด ๆ ที่ Mini แสดงสำหรับ Codex ห้ามมีคำว่า `API key`, `Admin` หรือ `sk-` (มีเทสต์ assert ทั้งกรณีไม่มี login และหมดอายุ)
- **K3 AGY login (V6, P2):** แปลงจาก snapshot ล่าสุดของ AGY: ไม่มี → `Checking` · `Ok` → `SignedIn` ·
  `Detection.State == Limited` (rate limit / timeout / ข้อมูลใช้ไม่ได้) → `Unknown` (UI: `Couldn't check`, Detail = Error) ·
  `NotConnected` → `NotSignedIn` (Detail = Error) · AGY CLI ไม่แยก "หมดอายุ" จาก "ยังไม่ login" ดังนั้น **AGY ไม่มีสถานะ
  `Expired`** — login ที่หมดอายุแสดงเป็น `Not signed in` (จะแจ้งผู้ใช้ตอนตรวจรับเกณฑ์ข้อ 11) · Claude/Codex ไม่ใช้ `Unknown`
- **K4 เปิด Login ครั้งแรก (T7, P3):** "ครั้งแรก" = launch ที่ `LoginPromptShown == false` · หลังได้สถานะครั้งแรกของ launch นั้น
  ถ้าไม่มี provider ไหน `SignedIn` → เปิดหน้าต่าง Login · ไม่ว่าจะเปิดหรือไม่ ตั้ง `LoginPromptShown = true` แล้ว save ·
  launch ถัดไปไม่เปิดเอง (ผู้ใช้เปิดเองได้จากเมนู `Login...`)
- **K5 verify หลัง flash (F3, P4):** verify กับ **พอร์ตที่ผู้ใช้เลือก flash** เสมอ ไม่ใช่พอร์ตของ feed · ลำดับและผล:
  1. `SuspendAsync` รอได้ 5 s · throw/เกินเวลา → ผล `Failed` ข้อความ `Could not pause the display feed.` และไม่รัน esptool
  2. esptool ตาม K14
  3. exit 0 → verify: ภายใน 15 s พยายามเปิดพอร์ตทุก 1 s (เปิดไม่ได้ให้ลองใหม่) เมื่อเปิดได้ส่ง `ping` ทุก 1 s อ่านบรรทัดจนเจอ
     `pong aimonitor-cyd 1` · ครบ 15 s ไม่เจอ → `FlashedNoReply`
  4. `finally`: ปิดพอร์ต verify (ถ้าเปิด) แล้ว `Resume()` **ทุกกรณี** รวมกรณี 1 — `Resume` ห้าม throw · เมื่อ feed เชื่อมต่อได้ใหม่
     ส่งเฟรมล่าสุดหนึ่งครั้งทันที (D1)
- **K6 network (G6):** ข้อยกเว้นเดียวนอก endpoint ของ provider คือ P4: `GET https://api.github.com/repos/epinephrinerx/AIMonitor-ESP32/releases/latest`
  และดาวน์โหลด asset จาก `browser_download_url` ที่ขึ้นต้นด้วย `https://github.com/epinephrinerx/AIMonitor-ESP32/releases/download/`
  (redirect ของ GitHub ไปโดเมน asset ได้) · ส่งเฉพาะ header `User-Agent: AIMonitorMini/<ver>` และ `Accept` · เกิดเฉพาะเมื่อเปิด
  หน้าต่าง Flash หรือกดปุ่ม · URL อื่นปฏิเสธ · สคริปต์ build ดาวน์โหลดได้เฉพาะ URL ใน `pins.json`
- **K7 settings (D5, T4):** เมนู tray เพิ่ม `Refresh every` ▸ `1 min` / `3 min` / `5 min` / `15 min` (radio = 60/180/300/900 s;
  ค่าในไฟล์ที่ไม่ตรงสี่ค่านี้แสดงรายการ `Custom (<n> s)` ที่ติ๊กไว้) · ตรวจทีละฟิลด์: ชนิดผิด → ค่าเริ่มต้นของฟิลด์นั้น ฟิลด์อื่นคงไว้ ·
  `RefreshIntervalSeconds` clamp 30..86400 · `DisplayPort` ต้องเป็น `auto` หรือ `^COM[1-9][0-9]{0,2}$` (ไม่สนตัวพิมพ์ เก็บเป็น
  `auto`/ตัวใหญ่) ไม่งั้น `auto` · save ล้ม → ค่าที่ใช้อยู่ในหน่วยความจำคงเป็นค่าใหม่ log ข้อผิดพลาด ไม่มี dialog ไม่ throw
- **K8 countdown (T4):** `r = ResetsAt − now` · `r ≤ 0` → `now` · `r < 1 min` → `<1m` · `r < 1 h` → `{m}m` · `r < 24 h` → `{h}h {mm}m`
  (mm สองหลัก) · ไม่งั้น `{d}d {hh}h` · ทุกหน่วยปัดลง (floor) · ตัวอย่าง: 59 s → `<1m` · 45 m 59 s → `45m` · 2 h 5 m → `2h 05m` ·
  23 h 59 m 59 s → `23h 59m` · 24 h → `1d 00h` · 3 d 4 h 30 m → `3d 04h`
- **K9 รอบ refresh (T1/T2/V5):** รอ client ทั้งสามจบหรือ timeout ก่อน แล้ว Build+Publish **ครั้งเดียว** ต่อรอบ (ไม่ publish ทีละ provider) ·
  เกณฑ์ข้อ 3 เป็นการตรวจด้วยตาโดยผู้ใช้: เทียบเฉพาะ window ที่ทั้งสองแอปแสดง · % ต่างกันได้ไม่เกิน 1 จุด · เวลา reset ต่างกันได้
  ไม่เกิน 60 s · ข้อมูล Admin/history/cost ของ 2.0 ไม่นับ
- **K10 D1 กรณีขอบ:** `SuspendAsync` เพิ่ม depth ก่อน await · ถูก cancel ระหว่างรอ → throw `OperationCanceledException` แต่ depth
  ยังนับ (ผู้เรียกต้อง `Resume` เอง; F3 ทำใน finally) · `Resume` ที่ depth 0 → ไม่ทำอะไร ไม่ throw · `Dispose` ระหว่าง suspend →
  งานที่รออยู่จบปกติ และ `Resume`/`Configure` หลัง Dispose ไม่ทำอะไร · `Configure` หลายครั้งระหว่าง suspend → ค่าสุดท้ายชนะ และใช้เมื่อ
  depth กลับเป็น 0 · ทุกเมธอดเรียกจาก thread ใดก็ได้ (lock ภายใน) · หลังเชื่อมต่อใหม่ส่งเฟรมล่าสุดครั้งเดียว แล้วต่อด้วย heartbeat ตามรอบเดิม
- **K11 timeout ของ V5:** แต่ละ client ได้ token ที่ link กับของผู้เรียกและ `CancelAfter(60 s)` · ครบ 60 s → ยกเลิก token นั้น บันทึก
  `Timed out` และไม่รอ client ต่อ (ผลที่มาช้าทิ้ง) · ผู้เรียก cancel → `RefreshAllUseCase` throw `OperationCanceledException`
  ไม่คืนผลบางส่วน
- **K12 สถานะจอและ --flash (T4/T9):** `Off` → `Display: Off` · `Searching` → `Display: Searching...` · `Connected` →
  `Display: Connected (COMn)` · suspend depth > 0 → `Display: Paused (flashing)` (มาก่อนสถานะอื่น) · instance ที่สองกับ `--flash`:
  เปิด EventWaitHandle แล้ว set · เปิดไม่ได้ ลองใหม่ทุก 500 ms นาน 5 s แล้วจบเงียบ ๆ (ไม่เปิด instance ซ้อน) · instance หลักได้สัญญาณ
  ขณะหน้าต่าง Flash เปิดอยู่ → `Activate()` หน้าต่างเดิม ไม่เปิดใหม่
- **K13 เลือกพอร์ต (F1):** การเลือกเป็นค่าแนะนำ · dropdown แสดงทุก COM ยกเว้น Bluetooth รูปแบบ `COMn — <Description>` และต่อท้าย
  ` (ESP32 board?)` ถ้า IsLikelyBoard · บอร์ดน่าจะใช่หลายตัว → เลือกเลขพอร์ตน้อยสุดแล้วแสดง `More than one possible board found. Check the port.` ·
  flash พอร์ตที่ไม่ใช่ IsLikelyBoard ได้เมื่อผู้ใช้เลือกเองและยืนยัน dialog เดิม
- **K14 ผลของ esptool (F2/F3/F6):** ลำดับตัดสิน: ไม่มีไฟล์ esptool → `Failed` `esptool.exe is missing. Reinstall AIMonitor Mini.` ·
  start ไม่ได้ → `Failed` `Could not start esptool.` · เกิน 180 s → kill ทั้ง process tree → `TimedOut` `Flashing timed out after 180 s.` ·
  exit ≠ 0 และ log มี (ไม่สนตัวพิมพ์) `could not open port` / `PermissionError` / `Access is denied` → `PortBusy`
  `The port is in use by another program. Close it and try again.` · exit ≠ 0 อื่น → `Failed` `esptool exited with code <n>.` ·
  exit 0 → ตาม K5 (`Succeeded` / `FlashedNoReply` `Flashed, but the board did not answer. Unplug and replug it.`) ·
  ทุกผล: ข้อความขึ้นบนหน้าต่าง + ต่อท้าย log · ปุ่มกลับมาใช้ได้ · feed resume (K5) · ระหว่าง flash เมนู `Exit` ถูกปิดไว้
- **K15 firmware ออนไลน์ (F4–F6):** `tag_name` ต้องตรง `^v(\d+)\.(\d+)\.(\d+)$` และ asset ต้องชื่อเท่ากับ `aimonitor-cyd-<tag_name>.bin`
  พอดี (จึงมีได้ตัวเดียว) ไม่งั้น `Latest release has no firmware file` · ไฟล์ใน cache ตรวจ SHA-256 กับ `digest` ปัจจุบัน **ทุกครั้ง**
  ก่อนใช้ ไม่ตรง → ลบแล้วดาวน์โหลดใหม่ · `size` ของ asset > 8 MB หรือสตรีมเกิน 8 MB → หยุด ลบ `.part` แจ้ง
  `Firmware file is too large; not flashing.` · ดาวน์โหลดขาด/ผิดพลาด → ลบ `.part` แจ้ง `Download failed: <สาเหตุสั้น>` · ทุกกรณียัง flash รุ่นที่แนบมาได้
- **K16 Login launcher (V6/V7/T6):** `LoginCommand.ExecutablePath` ต้องเป็น absolute path ที่มีไฟล์อยู่จริงและไม่มีอักขระ `"&|<>^%`
  (ไม่ผ่าน → `TryLaunch` คืน false) · `Arguments` มาจากชุดคงที่เท่านั้น: Claude `["auth","login"]` · Codex `["login"]` · AGY `[]` ·
  บรรทัดคำสั่ง = `cmd.exe` + argument string `/k ""<exe>" <args คั่นด้วยช่องว่าง>"` · start ล้ม → false · UI เมื่อ false:
  Detail ของแถวนั้นเป็น `Could not open a terminal.` และไม่เริ่มการตรวจทุก 5 s · ห้าม crash
- **K17 (nit):** อ้างอิงช่วงบรรทัด 622–692 แล้วใน D3

## 8. คำตัดสินต่อคำถาม Test Author P1 (2026-11-26)

- **K18 API ของ P1** (Q1–Q6, Q11, Q12):
  - namespace: `AIMonitorMini.Application.Display` (`DisplayFeed`, `DisplayReading`, `DisplayWindow`, `ReadingsBuilder`, `DisplayFrame`) ·
    `AIMonitorMini.Application.Settings` (`MiniSettings`, `ISettingsStore`) · `AIMonitorMini.Infrastructure.Settings` (`JsonSettingsStore`) ·
    `AIMonitorMini.Infrastructure.Windows` (registrar, mutex) · `AIMonitorMini.Application.Providers` (`ProviderSnapshotRequest`)
  - `DisplayFrame` เป็น `public` · ทุก src project ประกาศ `InternalsVisibleTo` ให้ test project ของตัวเอง
  - `SuspendAsync(ct)`: เพิ่ม depth ก่อน แล้วถ้า `ct` ถูก cancel อยู่แล้ว → throw `OperationCanceledException` (depth ยังนับ, feed ยังหยุด) ·
    ไม่งั้นปิดพอร์ตภายในการเรียกนั้นเลย (ใต้ lock) แล้วคืน task ที่จบแล้ว · Dispose ระหว่าง suspend ไม่ throw
  - `ISettingsStore`: `MiniSettings Load()` · `bool Save(MiniSettings)` — คืน false เมื่อเขียนไม่ได้ ไม่ throw (K7) ·
    `JsonSettingsStore(string filePath)` + constructor เปล่าที่ใช้ `%APPDATA%\AIMonitorMini\settings.json` · `Save` สร้างโฟลเดอร์ที่ขาด ·
    save สำเร็จต้องไม่เหลือไฟล์ชั่วคราวข้างไฟล์จริง
  - `MiniSettings` เป็น `sealed record` ที่ใช้ `init` properties และเทียบค่าแบบ value equality
  - `NamedMutexSingleInstance`: constructor เปล่าใช้ชื่อคงที่ · `public const string MutexName = @"Local\AIMonitorMini.SingleInstance"`
  - registrar: `public const string ValueName = "AIMonitorMini"` · การทดสอบค่า `--tray` อยู่ใน P3
- **K19 กติกาย่อย** (Q7–Q10): control char แต่ละตัวแทนด้วยช่องว่างหนึ่งตัว ไม่ยุบรวม (`"a\r\nb"` → `"a  b"`) ·
  `Kind == "session"` เทียบแบบ ordinal ตรงตัวตาม 2.0 ส่วน Subtitle ไม่สนตัวพิมพ์ · heartbeat 30 s (ไม่เกิน 60 s ตาม requirement) ·
  `DisplayPort` trim ก่อน แล้วต้องตรงทั้งสตริงด้วย `^COM[1-9][0-9]{0,2}\z` (ไม่สนตัวพิมพ์)

- **K20 ปรับ K18 ให้ตรงพฤติกรรมที่ port จาก 2.0 (หลังตรวจโค้ด P1 รอบแรก):**
  - `SuspendAsync` ไม่ต้องปิดพอร์ตภายในการเรียกนั้น — task จบเมื่อ loop ของ feed ปิดพอร์ตจริงแล้ว (ปลุก loop ทันที) ·
    `ct` ถูก cancel ระหว่างรอ → task เป็น canceled (depth ยังนับ) · feed ที่ Off อยู่แล้วหรือ disposed → จบทันที
  - ชื่อ mutex ใช้รูปแบบเดิมของ 2.0 ด้วย appId `AIMonitorMini`: `Local\AIMonitorMini_<12 hex ของ SHA-256(appId_SID)>` (แทน §2.3) ·
    ตรวจผ่าน property `MutexName` ของ instance ที่สร้างด้วย constructor เปล่า (ขึ้นต้นด้วย `Local\AIMonitorMini_`)
  - registrar ใช้ `public const string DefaultValueName = "AIMonitorMini"` และ property `ValueName` (แทน const `ValueName`)

## 9. API ของ P4 (Coding Owner, 2026-11-26)

- **K21** namespace `AIMonitorMini.Application.Flashing`: `IBoardPortFinder` · `record BoardPort(string PortName, string Description, bool IsLikelyBoard)` ·
  `BoardPortClassifier` (ล้วน ไม่แตะ WMI: รับข้อมูล PnP ดิบ → รายการ `BoardPort` เรียงตามเลขพอร์ต, พอร์ตเริ่มต้น, คำเตือนบอร์ดหลายตัว ตาม F1/K13) ·
  `IEsptoolRunner` · `EsptoolArguments.Build(port, binPath)` (ลำดับตาม F2) · `EsptoolProgress.TryParse(line, out int percent)` ·
  `enum FlashResult { Succeeded, FlashedNoReply, PortBusy, Failed, TimedOut }` พร้อมข้อความตาม K14 · `FirmwareFlasher` (F3/K5) ·
  `FirmwareCatalog` (F4/K15 รับ `HttpClient` จากภายนอก) · `FirmwareDownloader` (F5/K15 รับโฟลเดอร์ปลายทางจากภายนอก) ·
  เวลา 5 s / 15 s / 1 s / 180 s ต้องจำลองได้ในเทสต์ (ผ่าน `IClock`/ตัวหน่วงที่ inject ได้) · ชื่อ member ที่ไม่ได้ระบุ ให้ WO1 เลือกแล้วรายงาน
  ใน handoff — Test Author เขียนตาม spec แล้วปรับชื่อให้ compile ได้ภายหลัง
- Tray: `FlashWindowHost.ShowOrActivate(...)` (เปิดครั้งเดียว ถ้าเปิดอยู่ให้ `Activate()`) · เมนูและ `--flash` เป็นของ P3
- `LICENSE` ของ Mini = GPL-3.0 (คัดลอกจาก 2.0 เพราะ Mini port โค้ด GPL-3.0 ของ 2.0)

## 10. คำตัดสินต่อ Reviewer1 P1 (2026-11-26)

- **K22**
  1. `SuspendAsync` ห้ามจบก่อนที่พอร์ตจะปิดจริงและ loop จะไม่เปิดพอร์ตอีก: การ "Off อยู่แล้ว → จบทันที" (K20) ใช้ได้เฉพาะเมื่อไม่มี `Step` กำลังทำงาน
     (หรือ Step ที่กำลังทำงานจะตรวจ depth ซ้ำภายใต้ lock ก่อนเปิดพอร์ต และปิดเองถ้าถูก suspend ระหว่างทาง) · `_connection` อ่าน/เขียนภายใต้ lock เดียวกัน ·
     เส้นทางนี้ต้องปลุก loop (`Wake()`) ด้วย
  2. `Resume` ที่ทำให้ depth เป็น 0 → waiter ที่ค้างอยู่ทุกตัวจบแบบสำเร็จ · waiter ที่ถูก cancel ต้องถูกเอาออกจากรายการทันที
  3. `Status` ใช้กฎของ 2.0 ตรงตัว (`Error is not null` → `Error`) · ลำดับ `Detail` ของ K1 ข้ามค่าที่เป็น null/ว่าง/ช่องว่างล้วน
  4. `refreshIntervalSeconds` ที่เป็นตัวเลข JSON ใด ๆ (รวมทศนิยมและเกิน int) → ตัดทศนิยมทิ้งแล้ว clamp 30..86400 · ไม่ใช่ตัวเลข → 180
  5. หัวไฟล์ `// Ported from AIMonitor 2.0 <path>` ต้องเป็น path จริงของ 2.0 (`src/AIMonitor.*`, `tests/AIMonitor.TestSupport/*`)
  6. ปรับ K5 ข้อ 1: รอ `SuspendAsync` ได้ **15 s** (แทน 5 s) เพราะ probe ของ feed ใช้ได้ถึง 6 × 1.5 s ต่อพอร์ต

## 11. คำตัดสินต่อ Reviewer2 P1 (2026-11-26)

- **K23**
  1. (blocker 1) = K22 ข้อ 1
  2. (blocker 2) หลัง `Dispose()` คืนค่า ห้ามมี connection ใดเปิดอยู่หรือถูกเปิดภายหลัง: probe/`TryConnect` ต้องตรวจ `_disposed` และ suspend depth ภายใต้ lock
     ก่อน assign `_connection` — ถ้า disposed หรือ suspended ให้ปิด candidate ทันทีและไม่เปลี่ยน state เป็น `Connected` · waiter ของ `SuspendAsync` จบเมื่อไม่มี
     connection เหลือจริงเท่านั้น (หรือเมื่อ Dispose จบแล้ว) · การรอ loop ใน Dispose เกินเวลาได้ แต่ connection ที่เกิดทีหลังต้องถูกปิดโดย step นั้นเอง
  3. (should-fix 3) `JsonSettingsStore` ไม่มี logger — ผู้เรียก (P3, T8 log) เป็นผู้ log เมื่อ `Save` คืน false · P1 ไม่ต้องแก้

## 12. คำตัดสินต่อคำถาม Test Author P4 (2026-11-26)

- **K24**
  1. `BoardPortClassifier` ตัดพอร์ต `BTHENUM` ออกจากรายการที่คืน · `Description` = ชื่อ PnP ที่ตัด ` (COMn)` ท้ายออก
  2. 8 MB = 8,388,608 ไบต์ · เท่ากับพอดีรับได้ · มากกว่าปฏิเสธ
  3. release ที่ `prerelease=true` หรือ `browser_download_url` ไม่อยู่ใต้ prefix ของ K6 → `Latest release has no firmware file` (catalog ตรวจด้วย ไม่ใช่แค่ downloader)
  4. `digest` ที่ไม่อยู่ในรูป `sha256:<64 hex>` → `Release has no checksum; not flashing`
  5. `LastFlashedFirmware` เก็บรูป tag เช่น `v0.2.0`
  6. ตรวจว่ามี esptool ก่อน suspend — ไม่มี → `Failed` (K14) โดยไม่เรียก `SuspendAsync`/`Resume`
  7. progress ที่เกิน 100 → 100
  8. ไม่มีปุ่มยกเลิกการ flash ใน v1 · `ct` ของ `FlashAsync` ใช้ตอนปิดแอปเท่านั้น: ถูก cancel → kill esptool, `Resume()`, แล้ว throw `OperationCanceledException`
  9. ย้ำ K22 ข้อ 6: รอ `SuspendAsync` ได้ **15 s** (ไม่ใช่ 5 s)

## 13. API ของ P2 (Coding Owner, 2026-11-26)

- **K25** `AIMonitorMini.Application.Providers.RefreshAllUseCase(IEnumerable<IProviderQuotaClient>, IClock[, TimeSpan perClientTimeout = 60 s])` ·
  `Task<IReadOnlyDictionary<string, ProviderSnapshot>> RefreshAsync(ProviderSnapshotRequest, CancellationToken)` ·
  `AIMonitorMini.Application.Login`: `LoginState`, `LoginCommand`, `LoginStatus` (ตาม V6), `ILoginStatusProvider.GetStatusesAsync(IReadOnlyDictionary<string, ProviderSnapshot>? latest, CancellationToken)`,
  `ILoginLauncher.TryLaunch(LoginCommand)`, `LoginCommandLine.Build(LoginCommand)` (คืน argument string ของ `cmd.exe` ตาม K16 หรือ null เมื่อไม่ผ่าน) ·
  Infrastructure: `AIMonitorMini.Infrastructure.Providers.{Claude,OpenAi,Agy}`, `AIMonitorMini.Infrastructure.Login` (`LoginStatusProvider`, `ConsoleLoginLauncher`) ·
  การหาไฟล์ executable/PATH/env ต้อง inject ได้ · ชื่อ member ที่ไม่ได้ระบุ WO2 เลือกแล้วรายงาน

## 14. คำตัดสินต่อ Inspector ขั้น B P1 (2026-11-26)

- **K26**
  1. ต้องมีเทสต์: probe รอ pong 1.5 s ต่อบรรทัด และอ่านได้ ≤ 6 บรรทัด (pong บรรทัดที่ 6 = เชื่อมต่อ · บรรทัดที่ 7 = ไม่เชื่อมต่อ) — F6/F7
  2. ต้องมีเทสต์: detection `Expired` ที่มี meter → ใช้ window ปัจจุบันและจำเป็น last-good (configured ตาม D3) — B6
  3. ไม่ต้องทำ: provider id เทียบแบบ ordinal ตรงตัว (B5) · save ไม่ต้อง normalize ซ้ำ (S3)
  4. seam ใหม่ให้ทดสอบได้: `JsonSettingsStore.DefaultFilePath` (static, = `%APPDATA%\AIMonitorMini\settings.json`) — S6 ·
     `SerialPortDisplayPort.CreatePort(string portName)` (internal static, คืน `SerialPort` ที่ตั้งค่าแล้วแต่ยังไม่เปิด) เพื่อ assert 115200 8N1,
     DtrEnable/RtsEnable = false, NewLine `\n` (เกณฑ์ข้อ 6)
  5. เทสต์ที่อ่อน (vacuous) ให้ Test Author ทำให้แข็งขึ้น โดยเฉพาะเทสต์ thread-safety ต้องเรียก `Step`/`SuspendAsync`/`Resume`/`Dispose` พร้อมกันจริง
     และเพิ่ม regression ของ K22.1 และ K23.2 ตาม repro ของ Reviewer1/2
  6. `"<exe>" --tray` ทดสอบใน P3

## 15. คำตัดสินต่อคำถาม Test Author P2 (2026-11-26)

- **K27** (แก้ K25 บางส่วน)
  1. `IProviderQuotaClient` ไม่มี id → `RefreshAllUseCase` รับ `IEnumerable<ProviderRegistration>` โดย
     `public sealed record ProviderRegistration(string Id, string Name, IProviderQuotaClient Client)` (Application.Providers) · ผลลัพธ์ key ด้วย `Id` ·
     ลงทะเบียนตาม V4: (`claude`,`Claude`), (`openai`,`Codex`), (`agy`,`Antigravity`) — ชื่อที่แสดงมาจาก `Name`
  2. AGY ไม่มี argument → `/k ""<exe>""`
  3. `LoginCommandLine.Build` บังคับชุด argument เอง: ยอมรับเฉพาะ `[]`, `["login"]`, `["auth","login"]` · อื่น → null
  4. `LoginCommand` ไม่เป็น null ทุกครั้งที่หาเครื่องมือเจอ (รวม SignedIn — ใช้ login ใหม่ได้) · null เฉพาะ ToolMissing
  5. AGY snapshot ที่มี Error แต่ Detection null → `NotSignedIn`, Detail = Error
  6. client throw `OperationCanceledException` โดยผู้เรียกไม่ได้ cancel และไม่ timeout → `Refresh failed`
  7. `request` ส่งต่อให้ client ทุกตัวตามเดิมไม่แก้
  8. Detail ของ SignedIn ไม่บังคับค่า (ต้องผ่าน G6 เท่านั้น)

## 16. คำตัดสินระหว่างรวม P1 รอบ 2 (2026-11-26)

- **K28** `DisplayFeed.Step()` เป็นตัวขับ loop สำหรับเทสต์ (production ใช้ `Start`) — ไม่รองรับการเรียก `Step` ซ้อนกันหลาย thread หรือพร้อมกับ loop ของ `Start` ·
  "ทุกเมธอดเรียกจาก thread ใดก็ได้" (K10) หมายถึง `Configure`/`Publish`/`SuspendAsync`/`Resume`/`Dispose` ที่ถูกเรียกพร้อมกับ loop ตัวเดียว (Start หรือ Step จาก thread เดียว)

## 17. API ของ P3 (Coding Owner, 2026-11-26)

- **K29** ส่วนที่ต้องทดสอบได้โดยไม่เปิด UI แยกเป็นคลาสล้วนใน `AIMonitorMini.Tray` (namespace `AIMonitorMini.Tray.Presentation`):
  - `CountdownFormatter.Format(DateTimeOffset? resetsAt, DateTimeOffset now)` → K8 (null → null)
  - `TrayMenuModel.Build(IReadOnlyList<DisplayReading>, DisplayFeedState state, string? connectedPort, bool suspended, DateTimeOffset now)` → รายการบรรทัดของเมนูส่วน 1–2 ของ T4
    (หัวข้อ provider, บรรทัด window `<Label>  <pct|-->%  · resets <countdown>` + ` (stale)`, บรรทัด `<Status>` เมื่อไม่มี window, บรรทัด `Display: ...` ตาม K12) ·
    `<Label>` ใช้กฎเดียวกับ `t` ของ `DisplayFrame` · pct แสดงทศนิยม 0 ตำแหน่ง (ปัดแบบ `MidpointRounding.AwayFromZero`)
  - `TooltipText.Build(DisplayFeedState, string? port, bool suspended)` → `AIMonitor Mini · <display state>` ตัดให้ ≤ 63 ตัวอักษร
  - `RefreshIntervalMenu` → รายการ 60/180/300/900 + `Custom (<n> s)` ตาม K7
  - `StartupArgs.Parse(string[])` → `{ OpenFlash: bool }` (T9: ไม่มี / `--tray` / `--flash`; อาร์กิวเมนต์อื่นไม่สนใจ)
  - `FirstRunLoginPrompt.ShouldOpen(MiniSettings, IReadOnlyList<LoginStatus>)` → K4
  - `LoginWindowViewModel` (T6) รับ `ILoginStatusProvider`, `ILoginLauncher`, `IClock`, `IDelay` และ callback "refresh provider นี้" · คุมการตรวจทุก 5 s นาน 10 นาที
    หลังกด Log in (หยุดเมื่อ SignedIn แล้วเรียก callback ทันที) · ข้อความสถานะตาม T6 + `Couldn't check` (K3) · ข้อความ `Could not open a terminal.` (K16)
  - Infrastructure `AIMonitorMini.Infrastructure.Logging.FileLog(string path, long maxBytes = 1 MB)` → T8 (หมุนเป็น `<path>.1` หนึ่งรุ่น)
  - `IFlashWindowOpener` (Tray) — P3 ใส่ตัวว่างไว้ · ตอนรวมกับ P4 จะผูกกับ `FlashWindowHost.ShowOrActivate`
  - Run key: `"<exe path>" --tray` (D6)

## 18. คำตัดสินต่อคำถาม Test Author P3 (2026-11-26)

- **K31**
  1. `<display state>` ใน tooltip = ข้อความบรรทัด Display โดยตัด `Display: ` ออก (`Connected (COM5)`, `Searching...`, `Off`, `Paused (flashing)`)
  2. `IDelay` = `AIMonitorMini.Application.Time.IDelay { Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken = default); }` (นิยามเดียวกับ P4 — ตอนรวมใช้ไฟล์เดียว)
  3. ชื่อ member ที่ K29 ไม่ได้กำหนด ให้ WO2 เลือกแล้วรายงาน · `TrayMenuModel.Build` คืน `IReadOnlyList<string>`
  4. callback refresh-provider เรียกเฉพาะแถวที่กด Log in แล้วเปลี่ยนเป็น SignedIn ระหว่างการตรวจทุก 5 s · Refresh/Activated ที่ไม่มี Log in และแถวที่ไม่ได้กด → ไม่เรียก
  5. `FileLog` สร้างโฟลเดอร์แม่เอง · นับขนาดเป็นไบต์ UTF-8 · บรรทัดเดียวที่ยาวกว่า cap → หมุนไฟล์ก่อนแล้วเขียนบรรทัดนั้นตัดให้ไม่เกิน cap
  6. `FirstRunLoginPrompt.ShouldOpen` กับรายการสถานะว่าง → true (ไม่มี SignedIn)
  7. `StartupArgs.Parse` เทียบแบบไม่สนตัวพิมพ์ (`--FLASH` = `--flash`) แต่ต้องตรงทั้งคำ
  8. Tray อ้าง Infrastructure ได้ (composition root ตาม §1) · Tray.Tests อ้าง Infrastructure ได้ถ้าจำเป็น

## 19. คำตัดสินต่อ Reviewer1/Reviewer2 P2 (2026-11-26)

- **K30** — หลักใหญ่: โค้ด provider ต้อง **คัดลอก** จาก 2.0 แล้วตัดเฉพาะส่วนที่ spec สั่งตัด (G3) ห้ามเขียนใหม่
  1. `ClaudeLiveQuotaClient`: คืน `FetchUsageAsync`, `ReadResponseBodyAsync` (stream + cap ระหว่างอ่าน), `HandleErrorResponse`, `RateLimitMessage`, ข้อความ error,
     `unauthorized`, `ThrowIfCancellationRequested` และการตรวจ timeout ของ 2.0 ทุกบรรทัด · ตัดแค่ transcript/history/admin
  2. `CodexQuotaMapper`: คัดลอกจาก 2.0 ทั้งไฟล์ (รวม ValueKind guard, IsNullOrEmpty, fallback limit id, InvariantCulture, `(long)` duration) · ตัดเฉพาะส่วนที่สร้าง stats/history
  3. `OpenAiLiveQuotaClient`: เส้นทาง Codex ของ 2.0 ตรงตัว — ส่ง `ex.Message`/`ex.Unauthorized` ต่อ, error เมื่อไม่มี window (`OpenAI returned no percentage quota windows for this account.`),
     ข้อความไม่พบ executable, ข้อความหมดอายุของ 2.0, รับ `userProfileDirectory` ทาง constructor · ข้อยกเว้นเดียวคือ SetupHint/Detection.Hint ใช้ข้อความ K2
  4. namespace ของไฟล์ที่ port ใช้ตาม 2.0 ตรงตัว (`...Providers.OpenAi` หรือ `...Providers.OpenAI` ตามที่ 2.0 ประกาศในไฟล์นั้น) — K25 ชื่อ namespace เป็นค่าโดยประมาณ
  5. แก้ mojibake (UTF-8 ซ้อน) ทุกไฟล์ รวมชื่อ window ของ AGY (`·` ต้องเป็น U+00B7 ตัวเดียว) · ใส่หัว `// Ported from AIMonitor 2.0 <path>` ทุกไฟล์ที่ port
  6. `RefreshAllUseCase`: รอผลแต่ละ client ด้วย `WaitAsync(timeout)` ที่ไม่ขึ้นกับ client เคารพ token · ครบเวลา → `Timed out` ทันทีและทิ้งผลที่มาช้า ·
     caller cancel → throw `OperationCanceledException` แม้ client ไม่เคารพ token · ตรวจ caller token อีกครั้งก่อนคืนผล
  7. `LoginCommandLine.Build`: allowlist argument ตาม K27.3 (นอกนั้น null) · `ConsoleLoginLauncher.TryLaunch(null)` → false ไม่ throw
  8. `LoginStatusProvider`: หา Codex ด้วย `CodexExecutableLocator` (รวม `%LOCALAPPDATA%\OpenAI\Codex\bin`) · ข้าม PATH entry ที่ไม่ใช่ absolute (แบบ `AgyUsageRunner`) ·
     ไม่ใช่ SignedIn + ไม่พบเครื่องมือ → `ToolMissing` เสมอ (รวม Expired) · Detail ของ ToolMissing ระบุชื่อ: `Claude Code CLI (claude) was not found.` /
     `Codex CLI (codex) was not found.` / `AGY CLI (agy) was not found.` · AGY: `snapshot.Ok` → SignedIn แม้ Detection null · Detail ของ AGY รับเฉพาะข้อความที่รู้จัก
     (ค่าคงที่ใน `AgyQuotaClient`, `Refresh failed`, `Timed out`) นอกนั้นใช้ `AgyQuotaClient.ActionableError` · ToolMissing ไม่ใช้ Detail จาก snapshot เก่า
  9. port เทสต์ 2.0 ที่ครอบโค้ดที่เก็บไว้ (G4): `ClaudeLiveQuotaClientTests`, `CodexQuotaMapperTests`, `OpenAiLiveQuotaClientTests`, `AgyQuotaTests`, เทสต์ credential และ JSON-RPC —
     ตัดเฉพาะเคสของฟีเจอร์ที่ตัด
  10. `DetectionInfo.Account` ห้ามแสดงที่ใดใน Mini (P3 ห้ามนำไปใช้)

## 20. คำตัดสินต่อ triage ของ Test Author P2 (2026-11-26)

- **K32**
  1. Codex ไม่มี login → `Error = null`, configured false, Detection `NotConnected` + Hint = ข้อความ K2 (เพื่อให้ K1 แสดงข้อความ K2 บนจอ) — ยกเว้นจาก K30.3
  2. `RefreshAllUseCase` ข้าม client ที่ถูกตัดด้วย `DisabledProviders`/`OnlyProviderId` ได้ (ไม่อยู่ในผลลัพธ์) · K27.7 ใช้กับ client ที่ถูกเรียก
  3. literal `ApiKey` ใน `OpenAiCredentialKind` และ comment ที่อ้าง `OpenAiApiKeyCandidate` ให้ตัดออก (เป็นส่วนของ API key ที่ถูกตัด) ถ้า compile ได้
  4. namespace ตาม K30.4 (ตาม 2.0 ตรงตัว) — เทสต์ปรับตาม

## 21. คำตัดสินต่อ Test Author / Reviewer1 P3 (2026-11-26)

- **K33**
  1. `IDelay` ใช้ `AIMonitorMini.Application.Time.IDelay` (K31.2) ไฟล์ `src/AIMonitorMini.Application/Time/IDelay.cs` เนื้อหาตรงกับของ P4 ทุกไบต์ · `SystemDelay` อยู่ Infrastructure/Time
  2. `LoginWindowViewModel` ต้องเปิดเผยต่อแถว: `StatusText` (T6 + `Couldn't check` สำหรับ Unknown), `Hint` (ข้อความคงที่ของ T6 หรือ `Install <tool> and make sure it is on PATH.`
     สำหรับ ToolMissing โดย `<tool>` = `Claude Code` / `Codex` / `AGY`), `Detail` (ค่าของ provider ไม่ถูกแทน), `CanLogIn` — หน้าต่าง WPF แค่แสดงค่าเหล่านี้
  3. ViewModel รับ `Func<IReadOnlyDictionary<string, ProviderSnapshot>>` สำหรับ snapshot ล่าสุด และส่งเข้า `GetStatusesAsync` ทุกครั้ง (รวมตอน poll) — AGY จึงเปลี่ยนสถานะได้ ·
     K4 ตรวจหลัง refresh รอบแรกจบแล้วเท่านั้น
  4. หน้าต่าง Login re-render ทุกครั้งที่ VM เปลี่ยน (PropertyChanged) — รวมข้อความ `Could not open a terminal.` และแถวที่เปลี่ยนเป็น SignedIn ระหว่าง poll
  5. refresh มีได้ทีละรอบ (gate): timer/`Refresh now`/เปลี่ยน interval/callback หลัง sign-in ขณะมีรอบกำลังทำ → จองไว้หนึ่งรอบ ทำต่อทันทีเมื่อรอบเดิมจบ (ไม่ซ้อน)
  6. callback หลัง sign-in: refresh provider นั้น แล้ว **รวม** ผลเข้ากับ snapshot เดิมของ provider อื่น → Build+Publish+อัปเดตเมนู/tooltip
  7. เมนู tray สร้างใหม่ตอน `Opening` (สถานะจอ, รายชื่อพอร์ต, countdown ปัจจุบัน) · ห้าม dispose เมนูที่เปิดอยู่ · dispose เมนูเก่าทุกครั้งที่แทน · tooltip อัปเดตเมื่อ state ของ feed เปลี่ยน (ตรวจทุก 2 s ได้)
  8. tooltip ตอนเริ่มใช้ `TooltipText.Build` (ไม่มีข้อความ hard-code)
  9. `FileLog`: บรรทัดที่ยาวเกิน cap → หมุนแล้วเขียนตัดให้ไฟล์ ≤ cap (K31.5)
  10. กด Log in ซ้ำได้: เปิด terminal ใหม่และเริ่มนับ 10 นาทีใหม่
  11. exception ในการตรวจ first-run หลัง tray ขึ้นแล้ว → log และทำงานต่อ ไม่ Shutdown · handler ของ single-instance ใช้ `Dispatcher.BeginInvoke` · การเปิด Flash ซ้ำต้อง idempotent
- **K34** (เพิ่มจาก Reviewer2 P3)
  1. ห้ามมี warning ใด (เช่น CS1998 async ที่ไม่มี await) — G8
  2. instance ที่สองกับ `--flash`: เมื่อ set EventWaitHandle สำเร็จให้จบทันที ไม่ส่ง pipe ซ้ำ · รวมทั้งหมดต้องจบภายใน 5 s (K12)
  3. callback refresh-provider เรียกเฉพาะเมื่อสถานะ **เปลี่ยน** จากไม่ใช่ SignedIn เป็น SignedIn ระหว่าง poll (แถวที่ SignedIn อยู่แล้วตอนกด Log in → ไม่เรียก)

## 22. คำตัดสินต่อ Reviewer1 P4 (2026-11-26)

- **K35**
  1. `build_installer.ps1` ต้องมี UTF-8 BOM **หนึ่งชุด** เท่านั้น และ parse ผ่านทั้ง Windows PowerShell 5.1 และ pwsh 7
  2. อ่าน `VersionPrefix` ให้ทำงานใต้ `Set-StrictMode -Version Latest` (เลือก PropertyGroup ที่มี `VersionPrefix`)
  3. publish ใส่ `-p:IncludeNativeLibrariesForSelfExtract=true` ให้ portable exe ทำงานเดี่ยวได้ · portable ไม่มี esptool/firmware — หน้าต่าง Flash ของ portable
     แสดง `esptool.exe is missing. Reinstall AIMonitor Mini.` / ไม่มี bundled firmware ตามกฎเดิม (ยังตรวจออนไลน์ได้)
  4. ตรวจ prefix ของ K6 กับ `new Uri(url).AbsoluteUri` หลัง normalize (dot segment / `%2e%2e`) ทั้ง catalog และ downloader
  5. `FirmwareDownloader` ไม่ throw ยกเว้นผู้เรียก cancel: timeout ของ HttpClient, IO/permission ของ cache/โฟลเดอร์ → `Download failed: <สาเหตุสั้น>` · การอ่าน body มี timeout รวม 120 s ·
     handler ของหน้าต่าง Flash ทุกตัวจับ exception (แสดงข้อความ + log ไม่ crash)
  6. WMI ล้ม → รายการพอร์ตว่าง + ข้อความ `Could not list serial ports.` · หน้าต่าง Flash ยังเปิดได้และ Flash bundled ได้เมื่อผู้ใช้เลือกพอร์ตเอง (พิมพ์/เลือกจาก SerialPort.GetPortNames)
  7. ระหว่าง Check online ปิดปุ่ม Download & flash · DownloadAndFlash จับ release ไว้ในตัวแปร local ตั้งแต่เริ่ม
  8. verify port ต้องถูกปิดทุกกรณีรวม cancel (ก่อน Resume)
  9. asset ต้องชื่อ `aimonitor-cyd-<tag_name ตามตัวอักษร>.bin` · tag ห้ามมีช่องว่าง · `tag_name` ไม่ใช่ string → `Latest release has no firmware file`
  10. digest ต้องขึ้นต้นด้วย `sha256:` ตัวเล็ก ตามด้วย 64 hex พอดี (ไม่ trim) — hex เทียบไม่สนตัวพิมพ์
  11. timeout 180 s ของ `EsptoolProcessRunner` รับจาก constructor (ค่าเริ่ม 180 s) เพื่อทดสอบได้
  12. ปุ่ม Copy log ปิดระหว่าง flash · Clipboard/Process.Start ห่อ try/catch
  13. `.iss` uninstall: `taskkill /F /T /IM AIMonitorMini.exe` และ `taskkill /F /IM esptool.exe` ที่อยู่ใต้ `{app}` · ลบค่า Run `AIMonitorMini` ของ HKCU ตอน uninstall ใน `[Code]`
      (ไม่ใช่ `[Registry]` — installer ยังห้ามเขียน Run key)

## 23. คำตัดสินต่อ Test Author P3 (2026-11-26)

- **K36** Log in แล้ว `TryLaunch` คืน false → แถวนั้นแสดง **Detail** = `Could not open a terminal.` (K16 ชนะ K33.2 ในกรณีนี้ — K33.2 พูดถึง hint ของ ToolMissing) ·
  ไม่ poll · StatusText คงตามสถานะ · ข้อความนี้อยู่จนกว่าจะ refresh รอบถัดไปหรือกด Log in ใหม่

## 24. คำตัดสินต่อ Reviewer1 P3 รอบสอง (2026-11-26)

- **K37**
  1. (N1) เมนู tray rebuild ตอน Opening ต้องไม่ throw — dispose รายการเก่าจากสำเนา (ไม่ enumerate collection ที่กำลังถูกแก้) · เมนูแสดงบรรทัด provider ล่าสุดทุกครั้งที่เปิด
  2. (N2) หน้าต่าง Login re-render เมื่อ **แถวใดก็ได้** เปลี่ยน (row PropertyChanged และ collection changed) ไม่ใช่เฉพาะ VM ระดับหน้าต่าง — `Could not open a terminal.` ต้องเห็นบนหน้าจอ
  3. (N3) callback refresh-provider (K34.3) อิงสถานะ **ตอนกด Log in**: แถวที่ไม่ใช่ SignedIn ตอนกด → เมื่อ refresh ใด ๆ (poll, Activated, ปุ่ม Refresh) เห็น SignedIn ครั้งแรก
     ให้เรียก callback หนึ่งครั้งและหยุด poll ของแถวนั้น · แถวที่ SignedIn อยู่แล้วตอนกด → ไม่เรียก
  4. (N4) `--flash` และ listener ของ instance ที่สองเริ่มก่อน refresh รอบแรก — Flash window เปิดทันที (T9) · prompt Login รอบแรก (K4) ยังรอหลัง refresh รอบแรกตามเดิม
  5. (N5) instance ที่สอง: ถ้า set event ไม่สำเร็จภายใน 5 s ให้จบเงียบ ๆ ทันที (ไม่ลอง pipe ต่อ) — รวมไม่เกิน 5 s
  6. (N6) ช่องคิว refresh ต้องไม่ลดรอบเต็มเป็นรอบ provider เดียว: ถ้ามีรอบเต็มในคิว ให้คงรอบเต็ม (provider-only ถูกรวมเข้าไป) · ถ้างานที่รันอยู่ throw งานในคิวยังต้องรันต่อ

## 25. คำตัดสินต่อ Reviewer2 P4 + Inspector B P4 (2026-11-26)

- **K38**
  1. uninstall ปิด `esptool.exe` เฉพาะตัวที่ ExecutablePath อยู่ใต้ `{app}` (เช่น `powershell -NoProfile -Command "Get-CimInstance Win32_Process -Filter \"Name='esptool.exe'\" | Where-Object { $_.ExecutablePath -like '{app}\*' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }"`) — ห้าม `taskkill /IM esptool.exe` แบบไม่จำกัด path
  2. `EsptoolProcessRunner`: timeout รวม (ค่าเริ่ม 180 s) ครอบทั้งการรอ process **และ** การอ่าน stdout/stderr — เมื่อหมดเวลา kill tree แล้วรอ drain ไม่เกิน 5 s จากนั้นคืน `TimedOut` (ไม่ค้าง)
  3. `FirmwareFlasher`: หลังได้ pong ให้ตรวจ cancellation อีกครั้งก่อนตัดสิน Succeeded/บันทึก `LastFlashedFirmware` — ถูก cancel → OCE ตาม K24.8
  4. timeout 10 s ของ `FirmwareCatalog` และ 120 s ของ `FirmwareDownloader` รับจาก constructor (optional, ค่าเริ่มตามเดิม) เพื่อทดสอบได้

## 26. คำตัดสินต่อ Reviewer1 P2 รอบสอง (2026-11-26)

- **K39**
  1. `RefreshAllUseCase`: ใช้ timer เดียว — เมื่อครบ timeout ต้อง **cancel token ของ client ก่อน** คืน `Timed out` เสมอ (K11) · ห้ามมีสอง timer แข่งกัน
  2. `ClaudeLiveQuotaClient` ส่วนหัวคลาส (ctor, ValidateTimeout/MaxSupportedTimeout, GetSnapshotAsync) ต้องตรง 2.0: Missing/Invalid → `unauthorized: true`,
     มี `ThrowIfCancellationRequested()` ก่อนแต่ละ branch, timeout เกิน `MaxSupportedTimeout` → `ArgumentOutOfRangeException`
     · เทสต์ที่ port ห้ามแก้ assertion ของพฤติกรรมที่ยังคงอยู่ — คืน `Assert.True(snapshot.Unauthorized)` และเคส `uint.MaxValue`
  3. `LoginStatusProvider` ค้น PATH: `Trim().Trim('"')` ก่อนตรวจ `IsPathFullyQualified` (เหมือน `AgyUsageRunner.ResolveExecutable`) ทั้ง claude และ agy
  4. AGY Unknown: Detail = Error ของ snapshot เมื่อเป็นข้อความคงที่ที่ `AgyQuotaClient` สร้างเอง (ทั้ง 7 ข้อความ) — ให้ย้ายข้อความเหล่านั้นเป็น `const` ใน `AgyQuotaClient` แล้วอ้างจาก allowlist
  5. header `// Ported from AIMonitor 2.0 <path>` ทุกไฟล์ใต้ `src/**/Providers/**` ที่มาจาก 2.0
  6. nit ทั้งหมดให้คืนพฤติกรรม 2.0: signed-in ไม่มี executable → configured true + Connected · Limited → configured false, ไม่มี error, เหตุผลอยู่ใน hint ·
     ThrowIfCancellationRequested ก่อน early return · port `Meters_GoldenCodexRateLimitsFixture_MapsEveryWindowInServerOrder` พร้อม fixture (สังเคราะห์)
  7. ห้าม log / แสดง `ProviderSnapshot` หรือ `DetectionInfo` ทั้งก้อน (`ToString()`) ที่ใดเลย — log ได้เฉพาะข้อความคงที่ + ชื่อชนิด exception (ย้ำ K30.10)
- **K39 (ขยายความ)** K39.4 "7 ข้อความ" นับเกิน — ที่ถูกคือ **ทุกข้อความคงที่ที่ `AgyQuotaClient` สร้าง** (ActionableError + 4 ข้อความตามชนิด failure + SetupHint) ·
  K39.6 Limited: `Detection.Hint` = เหตุผลแบบเดียวกับ 2.0 (ข้อความ LimitedReason ของ 2.0 ตามตัวอักษร) · `SetupHint` คงเป็นข้อความ K2
- **K38 (ขยายความ)** K38.4 timeout ของ `FirmwareDownloader` (ค่าเริ่ม 120 s) ครอบคลุม **ทั้งการดาวน์โหลด** ตั้งแต่ส่ง request จนอ่าน body จบ
  (รวมช่วงรอ response header) ไม่ใช่เฉพาะช่วงอ่าน body · เกินเวลา → `FilePath` null, ข้อความขึ้นต้นด้วยคำว่า download failed ตาม K35.5, ไม่มีไฟล์ค้างใน cache ·
  caller cancel ยังเป็น OCE เหมือนเดิม

## 27. คำตัดสินต่อ Reviewer2 P4 รอบสอง (2026-11-26)

- **K40** (แทนวิธีใน K38.1 — เป้าหมายเดิม: หยุดเฉพาะ esptool.exe ที่อยู่ใต้ `{app}`)
  1. ย้ายการหยุด esptool ออกจาก `[UninstallRun]` ไปไว้ใน `[Code]` (`CurUninstallStepChanged`, ขั้น `usUninstall`) แล้วเรียก PowerShell ผ่าน `Exec` —
     สร้างบรรทัดคำสั่งใน Pascal เพื่อเลี่ยงการ escape `{{`/`}}` ของ Inno
  2. ห้ามใช้ wildcard (`-like`, `-match`) กับ path — ใช้การเทียบ prefix ตามตัวอักษร: `ExecutablePath.StartsWith(<app> + '\', OrdinalIgnoreCase)`
     path ที่มี `[ ] * ?` ต้องเทียบแบบตรงตัว
  3. path ของ `{app}` ที่ใส่ใน string literal ของ PowerShell ต้อง escape: อยู่ใน single quote และแทน `'` ด้วย `''` (`StringChangeEx`) · path ที่มี `'`, `[`, `]`, ช่องว่าง ต้องได้คำสั่งที่ parse ผ่าน
  4. คง `taskkill /F /T /IM AIMonitorMini.exe` ใน `[UninstallRun]` และการลบค่า HKCU Run ใน `[Code]` ตาม K35.13 · `Exec` ล้มเหลวต้องไม่ทำให้ uninstall ล้ม
  5. `FirmwareFlasher` ช่วงตรวจ pong: การ cancel ของ caller token ณ จุดใดก็ตาม (รวมกรณีได้ pong ตรงเส้นตาย 15 s) → `OperationCanceledException` เสมอ ·
     `catch` แบบกว้างต้องไม่กลืน OCE ของ caller token (`catch (Exception) when (!cancellationToken.IsCancellationRequested)` หรือเทียบเท่า) และตรวจ cancellation อีกครั้งหลังจบ loop ก่อนคืนผล

## 28. คำตัดสินต่อ Inspector B P2 (2026-11-26)

- **K41** `ValueNote` ของ Codex snapshot ไม่ใช่ค่าที่ spec กำหนด (ไม่แสดงบนจอ ไม่อยู่ใน protocol v1) — เทสต์ตรวจเพียงว่าไม่ว่างและไม่มีคำ `API key`/`Admin`/`sk-` ก็พอ ·
  mutant ที่เปลี่ยนข้อความนี้ถือว่ายอมรับได้ ไม่ต้อง pin

## 29. คำตัดสินต่อ Inspector B P3 (2026-11-26)

- **K42**
  1. ต้องมีเทสต์ฆ่า mutant ที่ทดสอบระดับ unit ได้: M08 (`LoginWindowViewModel` ห้ามทิ้ง recheck ที่เข้าคิวระหว่าง refresh กำลังรัน — ต้องรันต่อหลังรอบปัจจุบันจบ),
     M17 (ค่าเริ่ม cap ของ `FileLog` = 1,048,576 ไบต์พอดี — เขียนเกิน 1 MB แต่ไม่ถึง 2 MB ต้อง rotate), M18 (`FileLog` บันทึกเฉพาะชื่อชนิด exception ไม่มี message/stack —
     ใช้ข้อความ exception สังเคราะห์ที่มี marker แล้วตรวจว่า marker ไม่อยู่ในไฟล์)
  2. M13/M14/M15/M20 (การ render แถวใน WPF window, ลำดับคิว refresh ใน `App`, การรับ event `--flash` ของ instance แรก, การตั้ง event ของ instance ที่สอง) อยู่ใน composition
     ของ `App`/WPF — ย้ายไป manual checklist ไม่บังคับแยกโค้ดเพื่อเทสต์ในรอบนี้ (K37 ผ่าน Reviewer1 แล้วด้วย probe)

## 30. คำตัดสินต่อ flaky test หลังรวม P4 (2026-11-26)

- **K43** `Ported/NamedMutexSingleInstanceTests.TryAcquire_WhenAbandonedMutex_RecoversOwnershipSafely` fail 1 ใน 6 รอบเมื่อรันทั้ง solution พร้อมกัน (ผ่าน 5/5 เมื่อรันเฉพาะ project)
  สาเหตุคือ setup ที่พึ่ง `Thread.Sleep(50)` รอให้ kernel เปลี่ยน mutex เป็น abandoned (มีมาตั้งแต่ 2.0) — ให้ Test Author เปลี่ยน**เฉพาะ setup** เป็นการรอแบบมีเงื่อนไข
  (เช่น รอ thread จบ แล้ว `WaitOne(0)` ในอีก handle เพื่อยืนยันว่า abandoned ภายใน ≤ 5 s) · **assertion ทั้งสามข้อต้องคงตาม 2.0** (K39.2) · ห้ามแก้โค้ด production

## 31. เฟส P5 — R-MINI-003…006 (Coding Owner, 2026-11-26)

ลำดับ: Inspector ขั้น A → WO1 (Application/Infrastructure/build) ∥ WO2 (Tray UI) ∥ Test Author → Inspector ขั้น B ∥ Reviewer1/2 → Integrator
ข้อความ UI เป็นภาษาอังกฤษตามของเดิม ค่าในเครื่องหมาย `"..."` เป็นข้อความตามตัวอักษร (เทสต์เทียบได้)

### 31.1 R-MINI-003 — layout หน้า Login (WO2, `src/AIMonitorMini.Tray/LoginWindow.cs`)
- L1 แต่ละแถว (Claude / Codex / AGY) อยู่ใน `Border`: `BorderThickness = 1`, `CornerRadius = 4`, `Padding = 10`, ระยะห่างระหว่างกรอบ `Margin = (0,0,0,8)`, สีเส้นจาก `SystemColors.ActiveBorderBrush`
- L2 ปุ่ม `Log in` ทุกแถวขนาดคงที่เท่ากัน: `Width = 96`, `Height = 32`, `Padding = (12,4,12,4)`, ชิดขวา กลางแนวตั้ง · ข้อความในแถวกินพื้นที่ที่เหลือ (เลิก fix ความกว้าง 440)
- L3 ปุ่ม `Refresh` ใช้ขนาดเดียวกับ L2
- L4 สร้าง layout ผ่าน helper ที่เทสต์ได้: `internal static class LoginLayout` มี `public const double ButtonWidth = 96;`, `public const double ButtonHeight = 32;`,
  `public static readonly Thickness ButtonPadding = new(12, 4, 12, 4);`, `public static Border BuildRow(LoginRowViewModel row, Action<string> onLogIn)` (เรียกบน STA)
  — ไม่เปลี่ยนข้อความ สถานะ หรือ logic เดิม (K33/K36/K37 คงเดิม) · Tray.Tests มี `InternalsVisibleTo` อยู่แล้วหรือให้เพิ่ม

### 31.2 R-MINI-004 — พอร์ตถูก AIMonitor ตัวเดิมใช้
- P1 "AIMonitor ตัวเดิม" = process ชื่อ `AIUsageMonitor` (2.0 และ 1.3.x ใช้ชื่อ exe นี้)
- P2 (WO1, Application) `DisplayFeed` แยก "พอร์ตถูกใช้" ออกจากความล้มเหลวอื่น: ใน `TryConnect` ถ้า `Open(name)` โยน `UnauthorizedAccessException` ให้จด `name` เป็น busy
  - เพิ่ม `public IReadOnlyList<string> BusyPorts { get; }` (พอร์ตที่ busy ในความพยายามต่อครั้งล่าสุด · ว่างเมื่อ Connected)
  - เพิ่ม `public event EventHandler<BusyPortsEventArgs>? BusyPortsChanged` และ `public sealed class BusyPortsEventArgs(IReadOnlyList<string> ports) : EventArgs` (property `Ports`)
    ยิงเมื่อชุด busy เปลี่ยน (เทียบแบบไม่สนลำดับและตัวพิมพ์) รวมกรณีกลับเป็นชุดว่าง · ยิงนอก lock · handler โยน → กลืน ไม่ทำให้ loop ตาย
  - เพิ่ม `public void RetryNow()` — ล้างเวลารอ retry แล้วปลุก loop (ไม่เปลี่ยน setting)
  - พฤติกรรมเดิมคงไว้ทั้งหมด (retry ทุก `RetryInterval`, ไม่โยน exception ให้ผู้เรียก)
- P3 (WO1) `public interface ILegacyMonitorProcesses { bool IsRunning(); Task<bool> RequestCloseAsync(TimeSpan wait, CancellationToken cancellationToken); bool ForceClose(); }`
  ใน namespace `AIMonitorMini.Application.Display`
  - Infrastructure `LegacyMonitorProcesses`: `IsRunning` = มี process `AIUsageMonitor` · `RequestCloseAsync` = `CloseMainWindow()` ทุกตัว แล้วรอให้ออกครบภายใน `wait` (ตรวจทุก 250 ms) คืน true เมื่อไม่เหลือ
    (2.0 ซ่อนหน้าต่างแทนการปิด จึงอาจไม่ออก — ข้อความระหว่างรอบอกให้ผู้ใช้กด Exit ในเมนู tray ของ AIMonitor ได้)
  - `ForceClose` = `Kill()` เฉพาะ process ชื่อนั้น (ไม่ kill ทั้ง tree) คืน true เมื่อไม่เหลือภายใน 5 s · ห้ามแตะ process อื่น · error ทุกชนิด → คืน false ไม่โยน
- P4 (WO1, Application) `public sealed class FreePortSearch(ISerialDisplayPort port)` มี `public string? FindDisplay(IReadOnlyCollection<string> exclude)`:
  ไล่ `GetPortNames()` ที่ไม่อยู่ใน `exclude` (ไม่สนตัวพิมพ์) เปิดแล้ว `ping` แบบเดียวกับ `DisplayFeed` (ค่า probe เดิม) คืนพอร์ตแรกที่ตอบ `pong aimonitor-cyd 1` หรือ null · ปิด connection ทุกตัว · ไม่โยน
- P5 (WO2, Tray) เมื่อ `BusyPortsChanged` ยิงด้วยชุดไม่ว่าง และ `IsRunning()` เป็นจริง และยังไม่ได้ถามใน "เหตุการณ์" นี้ → แสดงหน้าต่างถาม (UI thread, ครั้งละหน้าต่างเดียว):
  - หัวเรื่อง `"AIMonitor Mini"` · ข้อความ `"AIMonitor is using the display port (<ports>). What would you like to do?"` (`<ports>` คั่นด้วย `", "`)
  - ปุ่ม `"Close AIMonitor"` / `"Find another port"` / `"Do nothing"`
  - "เหตุการณ์" จบเมื่อ `BusyPortsChanged` ยิงด้วยชุดว่าง หรือ feed เป็น Connected → ครั้งต่อไปถามได้อีก · ในเหตุการณ์เดียวกันห้ามถามซ้ำ (แม้สมาชิกเปลี่ยน)
  - AIMonitor ไม่ได้ทำงาน → ไม่ถาม (โปรแกรมอื่นถือพอร์ต: เงียบตาม R-MINI-001)
- P6 การกระทำ:
  - `Close AIMonitor` → แสดง `"Closing AIMonitor… You can also choose Exit in AIMonitor's tray menu."` แล้ว `RequestCloseAsync(10 s)` · สำเร็จ → `RetryNow()`
    · ไม่สำเร็จ → ถาม `"AIMonitor did not close. Force it to close?"` ปุ่ม `"Force close"` / `"Cancel"` · Force close สำเร็จ → `RetryNow()` · ล้มเหลว → balloon `"Could not close AIMonitor."`
  - `Find another port` → `FreePortSearch.FindDisplay(exclude: BusyPorts)` นอก UI thread · เจอ → บันทึก `DisplayPort = <port>` แล้ว `Configure(true, port)` · ไม่เจอ → balloon `"No other AIMonitor display was found."`
  - `Do nothing` → ไม่ทำอะไร (feed retry ตามเดิม)
- P7 ตรรกะทั้งหมดอยู่ใน class ที่เทสต์ได้โดยไม่มี WPF: `internal sealed class BusyPortPrompter` (Tray/Presentation) constructor รับ
  `ILegacyMonitorProcesses processes`, `Func<IReadOnlyList<string>, Task<BusyPortChoice>> ask`, `Func<Task<bool>> askForce`, `Action<string> notify`,
  `Func<IReadOnlyCollection<string>, string?> findPort`, `Action<string> usePort`, `Action retryNow`
  และมี `public Task OnBusyPortsChangedAsync(IReadOnlyList<string> ports, bool feedConnected)` · `public enum BusyPortChoice { CloseMonitor, FindAnotherPort, DoNothing }`
  (`notify` ใช้ทั้งข้อความสถานะ "Closing AIMonitor…" และ balloon)

### 31.3 R-MINI-005 — หน้า Flash
- F8 (WO1, Application) `public enum PortAvailability { Free, Busy, UsedByMini }` · `public sealed record PortScanEntry(BoardPort Port, PortAvailability Availability)`
  · `public sealed class PortAvailabilityScanner(IBoardPortFinder finder, ISerialDisplayPort port, Func<string?> miniConnectedPort)` มี `public IReadOnlyList<PortScanEntry> Scan()`:
  - พอร์ตที่ตรงกับ `miniConnectedPort()` (ไม่สนตัวพิมพ์) → `UsedByMini` (Mini ปล่อยเองตอน flash) · อื่น ๆ ลอง `Open` แล้วปิดทันที: สำเร็จ → `Free` · exception ใด ๆ → `Busy`
  - ไม่ส่ง `ping` (บอร์ดที่ยังไม่มี firmware ไม่ตอบ) · `finder` โยน → คืนรายการว่าง · ไม่โยน
  - `public static BoardPort? PickBoard(IReadOnlyList<PortScanEntry> entries)` = พอร์ตแรกที่ `IsLikelyBoard` และ (`Free` หรือ `UsedByMini`) หรือ null (classifier เดิมกัน Bluetooth อยู่แล้ว)
- F9 (WO2, Flash window) ปุ่ม `"Find free ports"`: scan นอก UI thread แล้วแสดงรายการพร้อมสถานะต่อท้าย `DisplayLabel` เป็น `" — free"` / `" — in use"` / `" — used by AIMonitor Mini"`
  แล้วเลือก `PickBoard` ให้เอง · ไม่เจอ → แสดง `BoardPortClassifier.NoBoardFoundMessage` · ปุ่มนี้ปิดระหว่าง flash / download / check online
- F10 (WO2) ก่อน flash (หลังผู้ใช้กดยืนยันแล้ว — การยืนยันยังจำเป็นเสมอ) scan พอร์ตที่เลือก ถ้า `Busy` และ `IsRunning()` → ถามสามทางแบบ P5/P6 โดยปุ่มที่สามเป็น `"Cancel"`
  - `Close AIMonitor` สำเร็จ (ปกติหรือ force) → flash ต่อด้วยพอร์ตเดิม · ไม่สำเร็จ/ยกเลิก → ไม่ flash
  - `Find another port` → scan แล้วเลือก `PickBoard` · ไม่ flash ต่อเอง (ผู้ใช้กด Flash และยืนยันใหม่)
  - `Busy` แต่ AIMonitor ไม่ได้ทำงาน → flash ตามเดิม (esptool รายงาน PortBusy ตามกฎเดิม)
  - ตรรกะอยู่ใน `FlashViewModel` ผ่าน delegate ถาม/ยืนยัน (เทสต์ได้โดยไม่มี WPF) · `FlashDependencies` เพิ่ม `PortAvailabilityScanner Scanner` และ `ILegacyMonitorProcesses LegacyMonitor`

### 31.4 R-MINI-006 — ไม่มีรุ่น portable (WO1)
- B1 `build_installer.ps1` ไม่คัดลอก exe ไป `installer_out\` อีก · output เดียวคือ `installer_out\AIMonitorMini Setup <ver>.exe` · ตอน build ลบไฟล์ portable เก่าที่ตรงรูปแบบ `installer_out\AIMonitorMini <ver>.exe` ถ้ามี
- B2 K35.3 ส่วนที่พูดถึง portable ถูกแทน (ยังคง `IncludeNativeLibrariesForSelfExtract=true`)

### 31.5 ทั่วไป
- เทสต์ห้ามเปิด COM port จริงและห้าม kill process จริง (ใช้ fake ของ `ISerialDisplayPort` / `ILegacyMonitorProcesses`) · `LegacyMonitorProcesses` ทดสอบได้เฉพาะกรณีไม่มี process ชื่อนั้น
- G8 ผ่าน · ไม่มี token/account ใน log หรือ UI (K30.10/K39.7)

### 31.6 K44 — คำตัดสินต่อ Inspector ขั้น A P5 (แทนข้อความใน §31.1–31.4 ที่ขัดกัน)

1. L4 ใช้ `BuildRow(LoginStatusRowViewModel row, Action<string> onLogIn)`
2. Windows ไม่มีวิธีที่ไม่ต้องใช้สิทธิ์ admin ในการรู้ว่า process ไหนถือ COM port → **ไม่อ้างว่ารู้เจ้าของพอร์ต**: ถามเมื่อ (มีพอร์ต busy) และ (มี process `AIUsageMonitor`)
   ข้อความเปลี่ยนเป็น `"AIMonitor may be using the display port (<ports>). What would you like to do?"` · การปิดทุกแบบต้องผ่านการกดของผู้ใช้ (ไม่ทำเองอัตโนมัติ)
   ถือเป็นการตีความ R-MINI-004 "พบ AIMonitor ตัวเดิมกำลังทำงาน" ตามที่ผู้ใช้รับรอง
3. `ILegacyMonitorProcesses` เปลี่ยนเป็นทำงานกับ snapshot:
   `IReadOnlyList<LegacyMonitorProcess> Find();` · `Task<bool> RequestCloseAsync(IReadOnlyList<LegacyMonitorProcess> targets, TimeSpan wait, CancellationToken cancellationToken);` · `bool ForceClose(IReadOnlyList<LegacyMonitorProcess> targets);`
   `public sealed record LegacyMonitorProcess(int ProcessId, DateTime StartTimeUtc);` — จับตอนแสดงหน้าต่างถาม · ก่อนปิด/kill ทุกครั้ง revalidate ว่า PID เดิมยังเป็น `AIUsageMonitor`
   และ StartTime ตรงกัน (ไม่ตรง = ถือว่าออกไปแล้ว ห้ามแตะ) · สำเร็จ = target ทุกตัวออกแล้ว (process ใหม่ที่เกิดภายหลังไม่นับและไม่แตะ)
4. ความล้มเหลว: `Find` error → รายการว่าง (ไม่ถาม) · access denied / process ออกไปแล้ว / error อื่นระหว่างปิด → ถือว่า "ปิดไม่สำเร็จ" ไม่โยน ·
   `RequestCloseAsync` เมื่อ caller cancel → โยน `OperationCanceledException` และห้าม force close ต่อ · `ForceClose` ไม่โยน
5. "busy" (ทั้ง P2 และ F8) = `Open` โยน `UnauthorizedAccessException` เท่านั้น · F8 แยก `Busy` (Unauthorized) กับ `Unavailable` (exception อื่น: พอร์ตหาย/driver error) —
   เพิ่ม `Unavailable` ใน `PortAvailability` · `Unavailable` ไม่ทำให้ถามปิด AIMonitor
6. ขอบเขต busy ใน `DisplayFeed`: หลังความพยายามต่อแต่ละรอบจบ (ไล่ครบทุก candidate หรือต่อได้) จึงสรุป busy set ครั้งเดียว (ไม่รายงานระหว่างรอบ) · ต่อสำเร็จ → ชุดว่าง ·
   `Configure` เปลี่ยนพอร์ต/ปิด feed, `SuspendAsync`, `Dispose` → ชุดว่าง · `GetPortNames` ล้ม → ชุดว่าง · event ยิงตามลำดับบน thread ของ loop
7. เพิ่มการตรวจซ้ำโดยไม่ต้องรอ event ใหม่: Tray ตรวจ `BusyPorts` ไม่ว่าง + `Find()` ไม่ว่าง ทุกครั้งที่ feed จบรอบ (ผ่าน `BusyPortsChanged` **หรือ** event ใหม่
   `public event EventHandler? ConnectAttemptCompleted` ที่ยิงหลังทุกรอบ) · ยังคงถามได้ครั้งเดียวต่อเหตุการณ์
8. เหตุการณ์มีลำดับ (`int` เพิ่มขึ้นทุกครั้งที่ busy set เปลี่ยนจากว่างเป็นไม่ว่าง) · ก่อนแสดงหน้าต่างและก่อนลงมือ ตรวจซ้ำว่าเหตุการณ์ยังเป็นอันเดิม และ feed ยังไม่ Connected
   ไม่ตรง → ไม่แสดง/ไม่ทำ · หน้าต่างที่เปิดอยู่ปล่อยให้ผู้ใช้ตอบจนจบ แต่ถ้าเหตุการณ์จบแล้วการกระทำจะถูกข้าม (ยกเว้น Do nothing) · มีหน้าต่างถามได้ครั้งละหนึ่ง ไม่เข้าคิว
9. หน้าต่างถามเป็น `MessageBox`/dialog แบบ modal ไม่มี owner (tray) · ถ้าหน้า Flash กำลัง flash/download อยู่ → ไม่ถามจาก tray (feed ถูก suspend อยู่แล้ว) · หน้า Login ไม่กระทบ
10. `FreePortSearch` exclude ทั้ง busy ports และพอร์ตที่ feed ต่ออยู่ · รันเมื่อ feed ไม่ Connected เท่านั้น · ไม่รันระหว่าง feed ถูก suspend (flash) · ผลลัพธ์ที่เจอ **บันทึกเป็นพอร์ตคงที่ (COMx)**
    แทน Auto — แสดงใน balloon `"Display found on <port>. Port set to <port>."` · ไม่เจอ → `"No other AIMonitor display was found."`
11. F8 `UsedByMini` = `miniConnectedPort()` หรือพอร์ตที่ feed กำลัง probe อยู่ · เพิ่มใน `DisplayFeed`: `public string? ActivePort { get; }` (Connected port หรือพอร์ตที่กำลังเปิด/probe; null เมื่อไม่มี) —
    scanner ใช้ `ActivePort` แทน `ConnectedPort`
12. F8 `finder` โยน → Flash window แสดง `"Could not list serial ports."` และคง fallback ของ K35.6 (`SerialPort.GetPortNames`) · ปุ่ม scan ห้ามลบ fallback นี้
13. F9 รายการแสดงผลเป็น `public sealed record PortChoice(BoardPort Port, PortAvailability? Availability)` มี `DisplayLabel` = `Port.DisplayLabel` + suffix
    (`" — free"` / `" — in use"` / `" — unavailable"` / `" — used by AIMonitor Mini"`, ไม่มี suffix เมื่อ null) · `SelectedPort` ของ view model ยังเป็น `BoardPort` (map จาก `PortChoice.Port`)
14. F10 ตรวจ availability **ทันทีก่อนเรียก flasher** ด้วยพอร์ตที่จับไว้ตอนยืนยัน (รวม Download & flash หลังดาวน์โหลดเสร็จ) · `Find another port` จบคำขอ flash ครั้งนั้น ผู้ใช้ต้องกด Flash และยืนยันใหม่ (ข้อความยืนยันระบุพอร์ตใหม่)
15. ไม่อ้างว่าเป็น CYD: ใช้ป้าย `(ESP32 board?)` เดิมของ classifier · availability บอกแค่ว่าเปิดพอร์ตได้หรือไม่
16. B1 ลบเฉพาะไฟล์ใน `installer_out\` ที่ชื่อตรง regex `^AIMonitorMini \d+\.\d+\.\d+\.exe$` (ทุกรุ่น) ไม่แตะไฟล์อื่น · `-SkipInstaller` → ไม่มีไฟล์ใน `installer_out\` จากรอบนั้น ·
    Coding Owner แก้ `docs/TESTING.md` / `docs/ARCHITECTURE.md` เอง
17. log ของ P5 ใช้ข้อความคงที่ + ชื่อชนิด exception เท่านั้น (ผ่าน `FileLog` เดิม) · ห้าม log command line, path, ชื่อผู้ใช้ หรือข้อความ exception · ข้อความ UI ใช้ข้อความคงที่ข้างบน

### 31.7 K45 — API ของ F10 (หน้า Flash) ให้เทสต์ได้

- `FlashViewModel` เพิ่ม property ที่ตั้งได้ (ค่าเริ่ม = ไม่ถาม/ตอบปลอดภัย) ให้ window ผูก dialog จริง:
  `public Func<IReadOnlyList<string>, Task<BusyPortChoice>>? AskBusyPort { get; set; }` (ปุ่มที่สาม "Cancel" = `BusyPortChoice.DoNothing`) ·
  `public Func<Task<bool>>? AskForceClose { get; set; }` · ค่า null → ถือเป็น `DoNothing` / `false`
- ลำดับ (บน method เดิมที่ window เรียกหลังผู้ใช้ยืนยัน, รวม Download & flash หลังดาวน์โหลดเสร็จ): scan พอร์ตที่จับไว้ →
  ถ้า `Busy` และ `LegacyMonitor.Find()` ไม่ว่าง → `AskBusyPort([port])`
  - `CloseMonitor` → `RequestCloseAsync(targets, 10 s)` → ไม่สำเร็จ → `AskForceClose()` → true → `ForceClose(targets)` · ปิดสำเร็จ → flash ต่อพอร์ตเดิม · ไม่สำเร็จ/ปฏิเสธ → ไม่ flash, StatusMessage `"Could not close AIMonitor."` หรือ `"Flash cancelled."`
  - `FindAnotherPort` → scan ทั้งหมด → `PickBoard` → ตั้ง `SelectedPort` · ไม่ flash · StatusMessage `"Selected <port>. Press Flash to continue."` หรือ `BoardPortClassifier.NoBoardFoundMessage`
  - `DoNothing` → ไม่ flash · StatusMessage `"Flash cancelled."`
  - การกด Flash ครั้งถัดไปผ่านการยืนยันของ window ตามเดิม (ข้อความยืนยันระบุชื่อพอร์ตที่เลือกอยู่)
- **K46** ผู้ใช้กด `"Cancel"` ในหน้าต่าง force close → ไม่แสดง balloon ใด ๆ (เป็นการเลือกของผู้ใช้) · balloon `"Could not close AIMonitor."` แสดงเฉพาะเมื่อ `ForceClose` คืน false
- **K47** (API ของ `BusyPortPrompter` — แทนส่วนที่ขัดใน P7)
  - constructor = 7 delegate ตาม P7 ตามลำดับเดิม ตามด้วย optional สองตัว: `Func<bool>? isFeedConnected = null`, `Func<bool>? isFlashBusy = null`
  - `public Task OnBusyPortsChangedAsync(IReadOnlyList<string> ports, bool feedConnected)` ตาม P7 (คงไว้)
  - "feed connected" ณ เวลาตรวจซ้ำ = ค่า `feedConnected` ล่าสุดที่ถูกส่งเข้ามา **หรือ** `isFeedConnected?.Invoke() == true`
  - `isFlashBusy?.Invoke() == true` → ไม่แสดงหน้าต่าง (K44.9) และไม่ลงมือ
  - `BusyPortChoice` มีสามค่าเท่านั้น `{ CloseMonitor, FindAnotherPort, DoNothing }` — ปุ่ม "Cancel" ของหน้า Flash = `DoNothing` (K45)
- **K48** (ต่อ Reviewer2 P5)
  1. `PortAvailabilityScanner` เพิ่ม `public bool LastListingFailed { get; }` = true เมื่อ `finder.FindPorts()` ของการ `Scan()` ครั้งล่าสุดโยน (Scan ยังคืนรายการว่างตาม F8) ·
     `FlashViewModel` เมื่อ `LastListingFailed` → คงรายการ fallback ของ K35.6 ไว้ ไม่ล้าง `PortChoices`/`SelectedPort` และแสดง `"Could not list serial ports."`
  2. scanner อ่าน `miniActivePort()` ใหม่ทุกพอร์ตก่อนเปิด (ไม่ใช่ครั้งเดียวต่อ scan)
  3. สแกนแล้ว `PickBoard` เป็น null (และ listing ไม่ล้ม) → `SelectedPort = null` → Flash กดไม่ได้
  4. ระหว่าง `IsScanning` ปุ่ม Flash / Download & flash / Check online ปิด และพอร์ตที่จับตอนยืนยันเป็นพอร์ตที่ใช้ flash เสมอ (K44.14)
  5. หน้า Flash ใช้ snapshot ของ `Find()` ที่จับ **ก่อน** แสดง `AskBusyPort` เป็น target ของ close/force (K44.3) ห้ามเรียก `Find()` ใหม่หลังผู้ใช้ตอบ
- **K49** (ต่อ Reviewer1 P5)
  1. หน้า Login: `SizeToContent = Height` (คงความกว้าง 540, `MinHeight` 200) ให้กรอบทั้งสามแสดงครบไม่ถูกตัด ไม่ว่าข้อความจะยาวแค่ไหน
  2. `FindFreePortsAsync` ออกทันทีถ้า `IsScanning` · ปุ่ม Find free ports / Refresh / Flash / Download & flash / Check online ปิดระหว่าง `IsScanning` (รวมกับ K48.4)
  3. การตรวจก่อน flash ตรวจ**เฉพาะพอร์ตที่จับไว้**: `PortAvailabilityScanner` เพิ่ม `public PortAvailability Check(string portName)` (กฎเดียวกับ Scan: UsedByMini/Free/Busy/Unavailable, อ่าน `miniActivePort()` ตอนนั้น, ไม่โยน)
  4. `ForceClose` และ `RequestCloseAsync` ห้ามบล็อก UI thread: เรียก `ForceClose` ผ่าน `Task.Run`
  5. หน้าต่างถามจาก tray ตั้ง `Topmost = true` และ `Activate()` ตอนแสดง ให้ขึ้นหน้าสุดเสมอ
  6. เลือก `"Do nothing"` → ไม่ถามอีกจนกว่า feed จะ Connected ได้หนึ่งครั้ง, ผู้ใช้เปลี่ยนพอร์ตจากเมนู, หรือเปิดแอปใหม่ (กันถามซ้ำเมื่อ probe ของ 2.0 กับ Mini ชนกันเป็นระยะ)
- **K50** (ต่อ Reviewer2 P5 รอบสาม) ข้อยกเว้นของ K44.6: event ที่เกิดจาก `Dispose` (ชุด busy ว่างครั้งสุดท้าย) ส่งบน thread ที่เรียก `Dispose` ได้ เพราะ loop หยุดแล้ว —
  แต่ต้องส่งหลังจากที่ loop หยุดหรือหมดเวลารอแล้วเท่านั้น และต้องไม่ซ้อนกับ drain อื่น (ธง drain ถูกปล่อยครั้งเดียวโดยเจ้าของเท่านั้น)

## 32. เฟส P6 — R-MINI-007, R-MINI-008 (Coding Owner, 2026-12-04)

ที่มา: AIMonitor R-029 (`D:\Dev\Apps\AIMonitor\Docs\SPEC_R029.md` — อ่านอย่างเดียว) · สัญญาฟิลด์ของ firmware: `"style"` / `"view"` ไม่บังคับ, ตรงตัวสะกด, ไม่ส่ง = บอร์ดใช้ค่าที่จำไว้ · protocol ยังเป็น v1
ผู้เขียน: **WO1** = Application (§32.1–32.2) · **WO2** = Tray (§32.3–32.5) · **TA** = เทสต์ตามสเปกนี้ทั้งหมด
ทั่วไป: ไม่เพิ่ม dependency · ข้อความ UI เป็นภาษาอังกฤษตรงตามที่เขียนไว้ทุกตัวอักษร · ไม่ส่ง token/account/email ไปไหน · log ห้ามมีเนื้อหาไฟล์ license/notices หรือ path ของผู้ใช้

### 32.1 R-MINI-007 — ค่าใน `MiniSettings` (WO1)
- S1 เพิ่ม `public string EspDisplayView { get; init; } = "";` และ `public string EspDisplayStyle { get; init; } = "";`
  · ค่าคงที่ `EspDisplayViewQuota = "quota"`, `EspDisplayViewService = "service"`, `EspDisplayStyleGauge = "gauge"`, `EspDisplayStyleBar = "bar"`
  · `""` = Keep the board's choice (ยังไม่เลือก)
- S2 `Normalize()` เก็บเฉพาะค่าที่ตรงตัวสะกดทุกตัวอักษร (ordinal, case-sensitive) ค่าอื่นทั้งหมด (null, ตัวพิมพ์ต่าง, ช่องว่าง, ค่าแปลก) → `""`
- S3 ไฟล์ settings เดิมที่ไม่มีสองค่านี้ โหลดได้เป็น `""` ทั้งคู่ · ค่าที่บันทึกแล้วอยู่ครบหลังเปิดแอปใหม่

### 32.2 R-MINI-007 — เฟรม (WO1, `DisplayFrame`)
- S4 เพิ่ม overload `Build(IReadOnlyList<DisplayReading> readings, DateTimeOffset now, TimeSpan utcOffset, string? view, string? style)`
- S5 หลัง `"tz"` และก่อน `"p"` เขียน `"style"` แล้วตามด้วย `"view"` **เฉพาะ**เมื่อค่าตรงกับค่าคงที่ใน S1 ทุกตัวอักษร · ค่าอื่น/`""`/null → **ไม่เขียนฟิลด์นั้นเลย** (ห้ามเขียน `null` หรือ `""`)
- S6 overload 3 อาร์กิวเมนต์เดิมเรียก overload ใหม่ด้วย `""`, `""` → ได้เฟรม byte-identical กับก่อน P6
- S7 การตัด window ให้บรรทัดไม่เกิน `MaxLineLength` ทำเหมือนเดิม โดยนับฟิลด์ใหม่รวมในความยาวด้วย

### 32.3 R-MINI-007 — หน้าต่าง ESP32 display (WO2, `src/AIMonitorMini.Tray`)
- S8 `internal sealed class EspDisplayViewModel` (Presentation) ทดสอบได้โดยไม่ต้องมี WPF:
  ctor `(string view, string style, Action<string, string> save)` · property `SelectedView`, `SelectedStyle` (string, ค่าตาม S1) เริ่มจากค่าที่ส่งเข้ามาหลังผ่านกฎ S2
  · `void Apply()` เรียก `save(SelectedView, SelectedStyle)` หนึ่งครั้ง · `IReadOnlyList<(string Value, string Label)> ViewOptions` / `StyleOptions` ตามลำดับใน S9
- S9 ข้อความ (ตรงทุกตัวอักษร):
  - หัวข้อหน้าต่าง `"ESP32 display"` · กลุ่ม `"View"`: `"Keep the board's choice"` (`""`), `"By quota type (Session / Weekly / Other)"` (`quota`), `"By service (one page per service)"` (`service`)
    · หมายเหตุใต้กลุ่ม: `"By service needs ESP32 firmware with view support; older firmware keeps showing quota pages."`
  - กลุ่ม `"Style"`: `"Keep the board's choice"` (`""`), `"Gauge"` (`gauge`), `"Bar"` (`bar`) · หมายเหตุ: `"Needs ESP32 firmware with bar support."`
  - ปุ่ม `"OK"`, `"Cancel"`, `"Apply"` — OK = Apply แล้วปิด · Cancel ปิดโดยไม่บันทึก (ค่าที่ Apply ไปก่อนหน้ายังอยู่) · ปุ่มเป็น radio button หนึ่งกลุ่มต่อหัวข้อ
- S10 `save` ใน App: บันทึก settings (เปลี่ยนเฉพาะสองค่านี้) แล้ว publish เฟรมใหม่ทันทีด้วยค่าใหม่ (ไม่รอรอบ refresh) · `BuildAndPublish` ใช้ค่าจาก settings ปัจจุบันทุกครั้ง
- S11 เมนู tray `"ESP32 display..."` อยู่ถัดจาก `"Flash ESP32 board..."` · เปิดได้ทีละหน้าต่าง: ถ้าเปิดอยู่แล้วให้ `Activate()` ตัวเดิม · หน้าต่าง `SizeToContent = WidthAndHeight`, `ResizeMode = NoResize`, `MinWidth = 380`, ตำแหน่งกลางจอ, `Topmost = true`

### 32.4 R-MINI-008 — เมนู About (WO2)
- S12 เมนู tray `"About"` (submenu) อยู่ก่อน `"Exit"` มีสามรายการ: `"Version..."`, `"License..."`, `"Third-party notices..."`
- S13 `internal static class AboutText` (Presentation):
  - `string Version(string appVersion, string? bundledFirmware)` → สองบรรทัดคั่นด้วย `\n`: `"AIMonitor Mini <appVersion>"` และ `"Bundled firmware: <bundledFirmware>"` (null/ว่าง → `"Bundled firmware: none"`)
  - `string AppVersion(System.Reflection.Assembly assembly)` → `AssemblyInformationalVersionAttribute` ตัดส่วนตั้งแต่ `+` ทิ้ง · ไม่มี attribute → `"unknown"`
  - `string LoadDocument(string directory, string fileName)` → เนื้อหาไฟล์ (UTF-8) · ไม่พบ/อ่านไม่ได้ → `"<fileName> was not found."` · ไม่โยน exception · ไฟล์ใหญ่เกิน 1 MiB → อ่านแค่ 1 MiB แรก
- S14 Version ใช้ `AppVersion(entry assembly)` และ firmware ที่แถมจาก `FirmwareCatalog` (รุ่นเดียวกับที่หน้า Flash แสดง) · License อ่าน `LICENSE` และ notices อ่าน `THIRD-PARTY-NOTICES.md` จาก `AppContext.BaseDirectory` (installer วางไว้ที่ `{app}` แล้ว — ตรวจว่าที่เดียวกับ exe)
- S15 แสดงในหน้าต่างข้อความอ่านอย่างเดียว (TextBox ReadOnly, ฟอนต์ monospace, scroll ได้, ปุ่ม `"Close"`) ชื่อหน้าต่าง `"Version"` / `"License"` / `"Third-party notices"` · เปิดทีละหน้าต่างต่อชนิด

### 32.5 ทั่วไป P6
- ห้ามแก้ firmware, AIMonitor หรือ installer layout (นอกจากถ้า S14 พบว่าไฟล์ไม่อยู่ข้าง exe — ให้รายงานกลับ Coding Owner ก่อนแก้)
- เทสต์ใช้ข้อมูลสังเคราะห์ · ห้ามเปิด COM port จริง · ห้ามแตะ process `AIUsageMonitor`
- CPU: `dotnet build -m:12` · `dotnet test ... -- RunConfiguration.MaxCpuCount=12 xUnit.MaxParallelThreads=12` · ระหว่างทำใช้ `--filter`

## 33. เฟส P7 — R-MINI-009 Privacy Policy (Coding Owner, 2026-12-04)

ผู้เขียน: **WO1** = ทั้งหมด §33.1–33.3 (งานเล็ก ใช้ writing owner ตัวเดียว) · **TA** = เทสต์ §33.4 · Reviewer1 ตรวจเอกสารเทียบโค้ดรายข้อ

### 33.1 เนื้อหา `PRIVACY.md` (WO1, root ของ repo)
- PV1 ไฟล์ UTF-8 (ไม่มี BOM) สองส่วน: `# AIMonitor Mini Privacy Policy` (อังกฤษ) แล้ว `# นโยบายความเป็นส่วนตัวของ AIMonitor Mini` (ไทย) เนื้อหาเท่ากันทุกหัวข้อ · บรรทัดที่สองของแต่ละส่วนคือ `Last updated: 2026-12-04` / `ปรับปรุงล่าสุด: 2026-12-04`
- PV2 หัวข้อ (ทั้งสองภาษา ลำดับเดียวกัน): What the app reads · Where data is sent · What is sent to the ESP32 display · What is stored on this PC · What is not collected · Deleting your data · Contact
- PV3 **ทุกข้อความต้องมีที่มาในโค้ด** — WO1 อ่านโค้ดจริงก่อนเขียน (providers ใน `src/AIMonitorMini.Infrastructure/Providers/**`, `DisplayFrame`, `FirmwareCatalog`/downloader, `JsonSettingsStore`, FileLog, installer) แล้วระบุ:
  ไฟล์ที่อ่านของแต่ละ service (บอกเป็น path ทั่วไปเช่น `%USERPROFILE%\.claude\...`) · host ที่แอปติดต่อจริงทั้งหมด (ผู้ให้บริการแต่ละราย + GitHub) และส่งอะไรไป · โปรแกรมภายนอกที่แอปเรียก (เช่น codex CLI, esptool) ·
  ตำแหน่ง settings และ log จริง · การเก็บ log (ขนาด/อายุ ถ้ามี) · ไม่เขียนลงโฟลเดอร์ credential
- PV4 ห้ามเขียนข้อความที่โค้ดไม่ได้ทำ ถ้าพบว่าโค้ดทำสิ่งที่ขัดกับ R-MINI-001 (เช่น เขียนไฟล์ credential, ส่ง account ไปที่อื่น) **ห้ามแก้โค้ดและห้ามเขียนกลบ** ให้รายงาน Coding Owner
- PV5 Contact: `https://github.com/epinephrinerx/AIMonitorMini/issues` · ไม่มี email / ชื่อบุคคล
- PV6 ส่งรายงานกลับเป็นตาราง "ข้อความในเอกสาร → ไฟล์:บรรทัดในโค้ดที่ยืนยัน" ให้ Reviewer ใช้ตรวจ

### 33.2 การแจกจ่าย (WO1)
- PV7 `installer/AIMonitorMini.iss` เพิ่ม `Source: "..\PRIVACY.md"; DestDir: "{app}"; Flags: ignoreversion` ต่อจากบรรทัด THIRD-PARTY-NOTICES
- PV8 `docs/RELEASE_0.2.0.md` ไม่แก้ (ออกไปแล้ว) · เพิ่มบรรทัดใน release note ของรุ่นถัดไปเมื่อออกรุ่น (Coding Owner ทำตอน release)

### 33.3 เมนู (WO1)
- PV9 เมนู About เพิ่ม `"Privacy policy..."` ต่อจาก `"Third-party notices..."` · เปิด `TextWindow` ชื่อ `"Privacy policy"` ด้วย `AboutText.LoadDocument(AppContext.BaseDirectory, "PRIVACY.md")` (กฎเดียวกับ S13–S15 · หน้าต่างเดียวต่อชนิด)

### 33.4 เทสต์ (TA)
- PV10 `PRIVACY.md` มีอยู่, UTF-8 ไม่มี BOM, มีทั้งสองหัวเรื่องใน PV1 และหัวข้อครบตาม PV2 ทั้งสองภาษา (ฉบับไทยใช้หัวข้อภาษาไทยที่ WO1 เลือก — ทดสอบแค่จำนวนหัวข้อระดับ `##` เท่ากันทั้งสองส่วน และส่วนอังกฤษมีหัวข้อตรงตาม PV2)
- PV11 ไม่มี pattern ของ email และไม่มี path ที่มีชื่อผู้ใช้จริง (`C:\Users\<name>`) · มี URL ของ Issues ตาม PV5
- PV12 `.iss` ติดตั้ง `PRIVACY.md` ไปที่ `{app}`
- PV13 (2026-12-06, R-MINI-010/011) เมื่อเนื้อหาเปลี่ยน วันที่ใน PV1 เปลี่ยนตาม — ตอนนี้ `2026-12-06` · เพิ่มข้อความเรื่องสแกนพอร์ตตอนเปิดแอป/Refresh port list และ CenterMonitor Bridge (TCP ไป `127.0.0.1` เท่านั้น) ในหัวข้อ Where data is sent และ What is sent to the ESP32 display
- **K51** (ต่อ Test Author P7) PV1 "บรรทัดที่สอง" หมายถึงบรรทัดแรกที่ไม่ว่างถัดจากหัวเรื่อง `#` ของส่วนนั้น (มีบรรทัดว่างคั่นได้ตามรูปแบบ Markdown)
