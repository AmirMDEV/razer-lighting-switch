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

## Chroma reported success while the physical keyboard kept cycling

- **Symptom:** The controller logged `Applied black`, and its saved profile said Static black, but the Razer Blade keyboard continued cycling colours. Repeated Chroma restarts, profile edits, and SDK commands did not change the physical keyboard.
- **Root cause:** Chroma REST success proved only that the SDK accepted a request. It did not prove the Blade's `rzDevice25LedMatrixBladeWattage` hardware received the effect. The actual keyboard uses HID interface `VID_1532&PID_0276&MI_02` and Razer's 91-byte feature-report protocol.
- **Fix:** Replace Chroma REST with direct HID control. Enumerate and identity-check the exact Blade interface, send command class `3`, command `10`, effect `6` with scaled RGB bytes, validate response checksum and Razer success status `2`, retry short device failures, and enforce the saved state every 30 seconds. Restore the saved state directly from the existing Windows Run entry without starting or waiting for Razer App Engine. Support RGB brightness from 0% through 100%. Narrow build/install process shutdown to the exact repo executable so the separate ProgramData Razer process is preserved. Serialize host/client log writes with a named mutex so rapid commands retain hardware-result proof. Cancel worker tasks and exit the message loop before disposing picker controls so hidden restart shutdown completes.
- **Files:** `RazerHidClient.cs`, `AppPaths.cs`, `Program.cs`, `TrayAppContext.cs`, `RgbPickerForm.cs`, `RazerLightingSwitch.csproj`, `install.ps1`, `scripts/build_install.ps1`, `scripts/build_release.ps1`, `scripts/smoke_test.ps1`, `README.md`, `CHANGELOG.md`.
- **Commands:** `dotnet build RazerLightingSwitch.csproj -c Release`; `.codex-temp\test-direct-hid-build.ps1`; `scripts\build_install.ps1 -Configuration Release`; `scripts\smoke_test.ps1 -PublishDirectory publish`.
- **Proof:** The source build sent Black, RGB `#336699` at 42%, then Black, each returning a 91-byte hardware response with status `2`. Installed v1.3.0 repeated RGB/brightness and preset switches, stopped and relaunched through the real `startup` argument, restored Black, and produced `Enforced black via Razer HID` after 30 seconds. The Run entry points to the installed v1.3.0 executable, which remained hidden and was the only repo controller process. Amir confirmed the same direct HID Static black command stopped physical rainbow cycling before it was integrated.
- **Final health:** Installed v1.3.0 is running from `publish\RazorLightweightKeyboardLightingControl.exe`, saved state is Black at 100%, startup restore passed, periodic enforcement passed, RGB and brightness persistence passed, and the final hardware command returned Razer success status `2`.
- **Do not retry:** Do not use Chroma REST success as Blade hardware proof. Do not require Razer App Engine for this laptop's keyboard. Do not open the HID interface with `GENERIC_READ|GENERIC_WRITE`; use a zero-access metadata handle for `HidD_SetFeature` and `HidD_GetFeature`. Treat Razer status `1` as busy and `2` as success. Do not stop every process sharing the controller filename; match the exact installed executable path.
