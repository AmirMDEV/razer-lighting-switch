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
