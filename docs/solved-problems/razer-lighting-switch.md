# Razer lighting switch

## Static black fell back to rainbow and Chroma started too slowly

- **Symptom:** Selecting **Black** logged success but the keyboard returned to Razer's cycling colours. The RGB panel could save a very low brightness, and the startup controller could exit before Chroma opened its local REST service.
- **Root cause:** `ChromaClient.ApplyCommandAsync` sent `CHROMA_NONE` for black. That clears the SDK effect instead of applying black, so Chroma resumes its own default effect. Startup retried a fixed number of times and then exited. The local settings had also persisted `rgb` at 1% brightness.
- **Fix:** Send static `Color.Black` at 100% for the black command; persist black, `#000000`, and 100%; retry the startup Chroma connection for up to five minutes. The tray smoke test now drives the native brightness trackbar rather than only testing the external RGB command.
- **Files:** `ChromaClient.cs`, `TrayAppContext.cs`, `Program.cs`, `scripts/test_tray_ui.ps1`, `CHANGELOG.md`.
- **Commands:** `dotnet build RazerLightingSwitch.csproj -c Release`; `scripts/build_install.ps1 -Configuration Release`; `scripts/test_tray_ui.ps1`.
- **Proof:** The installed controller accepted real Chroma black and persisted `LastMode=black`, `ColorArgb=-16777216`, `Brightness=100`; tray test proved hotkeys, wheel, native brightness control (42%), startup registration, and Chroma responses.
- **Final health:** The Run entry starts the installed publish executable with `startup` and the current controller state is static black at 100%.
- **Do not retry:** Do not use `CHROMA_NONE` for an off/black effect. Do not treat a successful log entry as proof of black unless the command is a static black effect. Do not assume six startup retries cover a slow Chroma boot.

## Controller logged success after reboot but the Blade keyboard did not change

- **Symptom:** The lightweight controller connected to a Chroma session and logged successful Black or White commands, but the physical Blade keyboard did not respond after reboot. Black could also revert to `rgb`, and `Ctrl+Alt+B` failed to register.
- **Root cause:** The installed Razer App Engine was not running even though the legacy Chroma SDK service still accepted effect requests. Programmatic preset updates also moved the brightness slider, which queued a delayed RGB commit and overwrote the preset. Another Windows app owned `Ctrl+Alt+B`.
- **Fix:** Wake the installed Razer App Engine before registering the Chroma session, suppress RGB commits during programmatic picker updates, and use `Ctrl+Alt+Shift+B` when the primary Black hotkey is occupied.
- **Files:** `Program.cs`, `RgbPickerForm.cs`, `TrayAppContext.cs`, `scripts/smoke_test.ps1`, `RazerLightingSwitch.csproj`, `README.md`, `CHANGELOG.md`.
- **Commands:** `dotnet build RazerLightingSwitch.csproj -c Release`; `scripts/build_install.ps1 -Configuration Release`; `scripts/smoke_test.ps1`; `scripts/test_tray_ui.ps1`.
- **Proof:** Release build and install passed; smoke coverage changed RGB to 42%, applied Black, and proved no delayed `Applied rgb` overwrite; tray UI coverage passed every hotkey/control; restart simulation stopped both controller and Razer App Engine, then the controller relaunched the engine, restored Black at 100%, and stayed alive as the only current host.
- **Final health:** Controller, dependency wake, preset persistence, fallback hotkey, startup registration, and live Chroma commands are healthy. Physical key appearance still needs a human visual check because controller/session success is not hardware-camera proof.
- **Do not retry:** Do not trust Chroma result `0` when `RazerAppEngine` is absent. Do not let `SetColor` emit a user RGB commit. Do not assume `Ctrl+Alt+B` registered when the Win32 return value is false.

## Razer Chroma update left the controller alive but unable to accept commands

- **Symptom:** Razer Chroma remained on `Updating`; after its SDK services restarted, the lightweight controller process stayed alive, but new commands timed out with `Pipe send failed: The operation was canceled`.
- **Root cause:** Razer App Engine 4.0.697 installed 4.0.698 and the Chroma SDK components without completing its original UI cycle. That invalidated the controller's REST session. The heartbeat did not recover the session, and one pipe-server error could permanently end the command listener while the host still owned its mutex.
- **Fix:** Let the signed Razer update finish, reopen Razer Chroma 4.0.698, verify `CHROMA APPS` is enabled and the controller entry is enabled, then reconnect the controller. The controller now retries Chroma registration after heartbeat failure, reapplies the latest requested colour, and recovers its named-pipe server after non-cancellation errors.
- **Files:** `ChromaClient.cs`, `Program.cs`, `RazerLightingSwitch.csproj`, `README.md`, `CHANGELOG.md`.
- **Commands:** `dotnet build RazerLightingSwitch.csproj -c Release`; `scripts/build_install.ps1 -Configuration Release`; `scripts/smoke_test.ps1`; `scripts/test_tray_ui.ps1`.
- **Proof:** Razer Chroma loaded from `app-4.0.698`; Chroma Apps reported SDK 3.40.02, global enabled, and the lightweight controller enabled; all three Chroma SDK services ran; the reconnected controller accepted White then Black and persisted Black at 100%.
- **Final health:** Razer's live SDK stack is loaded, the installed controller is connected, and Black is the latest requested and stored state.
- **Do not retry:** Do not treat an indeterminate `Updating` animation as progress. Check the Razer App Engine log and installed `app-*` folders. Do not leave a controller with a dead REST session or a dead pipe server merely because its process still exists.
