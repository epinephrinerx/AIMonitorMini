# Inspector stage A — AIMonitor Mini

**Report only.** No files were changed. Findings below are for the Coding Owner to resolve in the spec before Writing Owners and the Test Author begin.

1. **Blocker — D3, D4, V5; R-MINI-001 acceptance 8.** The spec has no path from a provider’s error or detection hint to the display’s `err`: D4 writes `Status` (`Error` or `Not connected`). A service without login or a missing tool therefore cannot show the required reason. In 2.0, `ProviderTabViewModel` keeps `StatusDetail` separately, while `DisplayFrame` writes a reading’s `Detail` to `err`. **Define** a sanitized display error/detail field, its priority among detection hint, snapshot error, timeout and missing tool, and when `err` is emitted. Reconcile this deliberate change with G4’s copied `DisplayFrame` tests.

2. **Blocker — V2; R-MINI-001 “ไม่รวม”.** The 2.0 `OpenAiLiveQuotaClient` setup hint includes API key and Admin key instructions. “Keep the original Codex SetupHint” can carry those instructions into Mini, which has no API key entry. **Define** a Mini specific Codex hint mentioning only ChatGPT sign in through Codex; test the text shown for missing and expired login.

3. **Blocker — V6; R-MINI-001 acceptance 11.** AGY maps every unsuccessful snapshot to `NotSignedIn`. Network, parsing, timeout and quota failures would be reported as login failures, and the spec gives AGY no way to show the required `Expired` case. **Define** which observable AGY results mean signed in, signed out, expired, or checking/error; state whether `Expired` applies to AGY and what its UI shows when it cannot be determined.

4. **Blocker — T7; R-MINI-001 acceptance 13.** The requirement says the Login window opens automatically **on first run** if no service is signed in. T7 opens it on every launch with no signed in provider. **Define** what constitutes first run, where that fact is stored, and whether later launches open Login automatically.

5. **Blocker — F3; R-MINI-002 acceptance 4 and 6.** “Verify on the original port” can mean the feed’s previously connected port or the port selected for flashing. These differ in Auto mode. The result is also undefined if suspend, verify opening, or resume fails. **Define** verification against the selected flashed COM port; specify result and cleanup for each failure, including guaranteed feed resume and a subsequent attempt to send the latest frame.

6. **Should-fix — G3, G6, F4–F5.** G6 forbids network traffic except to the original provider endpoints, while P4 requires GitHub API and firmware downloads. **Define** the explicit firmware check/download exception, permitted destinations and data sent, so implementation and tests agree with both rules.

7. **Should-fix — D5, T4; R-MINI-001 requirement text.** Refresh interval is stored but no UI or other supported way to change it is specified. Settings behavior is also undefined for wrong JSON types, invalid COM names, or a failed save. **Define** how a user sets the interval, validation and fallback per field, and whether a failed save leaves the running value changed.

8. **Should-fix — T4; R-MINI-001 acceptance 3.** Tray countdowns have examples but no rounding rule or definition for a reset just passed, a negative interval, or days plus hours. **Define** the formatting algorithm against the current clock and the exact output at boundaries.

9. **Should-fix — T1, T2, V5; R-MINI-001 acceptance 3.** “Within one refresh” and “equal to 2.0 at the same time” have no comparison rule when provider calls finish at different times or 2.0 shows Admin/history data Mini excludes. **Define** the comparable quota windows and tolerance for percentage/reset time, plus whether Mini publishes partial results or waits for all three clients.

10. **Should-fix — D1.** Suspend depth is specified, but cancellation, disposal during suspend, `Resume` with depth zero, and concurrent `Configure`/`Resume` have no expected result. **Define** state, return/exception behavior and which configuration wins for each case; specify whether the latest frame is sent once after reconnection.

11. **Should-fix — V5.** A provider timeout produces `Timed out`, but the spec does not say whether the client must receive cancellation or how a late result is handled. Caller cancellation also lacks a stated return behavior. **Define** cancellation of the timed out operation, discard of late results, and propagation of caller cancellation.

12. **Should-fix — T4, T8, T9.** The menu lists only Connected, Searching and Paused; `DisplayFeed` also has `Off`. The second instance ends silently except for `--flash`, where signaling failure and an already open Flash window are unspecified. **Define** visible text for every feed state and the outcome of failed or repeated `--flash` signaling.

13. **Should-fix — F1; R-MINI-002 acceptance 3 and “ไม่รวม”.** CH340/CP210x VID/PID identifies a USB serial chip, not necessarily a CYD board. With multiple likely ports, “first numeric port” may select another device. **Define** that selection is a suggestion only, how multiple/unknown ports are presented, and whether flashing an unrecognized port is allowed after explicit selection and confirmation.

14. **Should-fix — F2, F3, F6; R-MINI-002 acceptance 5–6.** A 180 second timeout, process start failure, missing esptool, and user closing the app during flash have no stated result or log text. `PortBusy` is detected by English log substrings alone. **Define** result precedence and user messages for those cases, and how the Flash window remains usable and the feed resumes.

15. **Should-fix — F4–F6; R-MINI-002 acceptance 7–9.** “First matching asset” is ambiguous if a release has several matching files; the asset version may differ from `tag_name`. Cache reuse and an 8 MB rejection have no expected UI result. **Define** a unique asset selection rule tied to the release tag, checksum validation on every cached use, and explicit outcomes for oversized or interrupted downloads.

16. **Should-fix — V7, T6.** `Launch(string command)` passes a command string through `cmd.exe /k`; paths can contain spaces or command metacharacters. Launch failure has no UI outcome. **Define** a structured executable path and arguments contract, quoting/validation, and the status shown when the terminal cannot start.

17. **Nit — D3.** The cited 2.0 range `ProviderTabViewModel.UpdateFromSnapshot` lines 622–690 stops before `Meters = meterList` at line 692. **Define** the source reference as lines 622–692 so the cited behavior includes assignment of the constructed windows.

## Things to define before writing code

- [ ] Display error/detail data and Mini’s Codex login hint.
- [ ] Login state mapping and first-run behavior.
- [ ] Flash port verification, failure results and feed recovery.
- [ ] Refresh comparison, timing, cancellation and settings controls.
- [ ] Firmware asset, cache and download error rules.