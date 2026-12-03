# Changelog

## 1.5.0 - 2026-12-03

- Added Razer lid logo light control through the same direct HID interface as the keyboard.
- The logo follows the keyboard automatically: on for a lit colour or white preset, off for black, zero brightness, and the dark part of the daily schedule.
- Added a `Razer logo light` checkbox to the RGB popup and the tray menu so the behaviour can be switched off.
- Added `logo-on` and `logo-off` commands for the existing single-instance command pipe.
- Verified the logo command against the device response, including status, transaction, class, command, checksum, and the read-back logo state.

## 1.4.0 - 2026-07-25

- Added a simple daily scheduler for colour, brightness, time, and enabled state.
- Restore the latest enabled daily schedule at controller startup, including the previous day's last entry before the first time today.
- Apply each new daily occurrence automatically while the tray controller is running.
- Keep manual Black, White, and RGB changes active until the next scheduled time.
- Added accessible schedule controls for adding, updating, enabling, and removing daily entries.
- Closing the RGB or schedule window now hides it instead of disposing it, so it always reopens from the tray.
- Keep automated UI proof background-safe and place test windows on the secondary display without moving the physical mouse or keyboard focus.
- Save settings atomically so schedule edits cannot leave a half-written JSON file after interruption.
- Added a packaged Windows x64 installer ZIP while retaining the portable single-file EXE.
- Added deterministic scheduler selection coverage and a live direct-HID startup schedule test that restores the user's original settings afterward.

## 1.3.0 - 2026-07-25

- Replaced the unreliable Chroma REST path with direct Razer Blade HID control using the hardware command that stopped rainbow cycling on the physical keyboard.
- Verify each static RGB command through the device response, including checksum, transaction, command, 91-byte report length, and Razer success status.
- Retry brief HID failures and reapply the saved state every 30 seconds, so Razer restarts and startup races cannot leave the keyboard cycling.
- Restore the last saved black, white, RGB colour, and brightness directly at Windows startup without waiting for Synapse or Chroma services.
- Support brightness from 0% through 100% while preserving the selected RGB colour.
- Stop only the exact installed controller during build/install; leave Razer's separate ProgramData process untouched.
- Serialize controller and command-client log writes across processes so successful hardware results cannot disappear during rapid commands.
- Cancel background enforcement and exit the WinForms message loop before disposing the picker, so restart/startup tests cannot leave a hidden controller alive.
- Fixed Black to send a real static black Chroma effect instead of clearing the effect and allowing Razer's rainbow default to resume.
- Black now persists as black at 100% brightness, so the next startup restores the requested state.
- Extended the hidden startup controller retry window to five minutes while Chroma services finish loading.
- Wake the installed Razer App Engine before creating the Chroma session, preventing success responses from a service stack that is not yet controlling the Blade keyboard.
- Prevent programmatic Black and White preset updates from firing a delayed RGB commit that overwrites the chosen mode.
- Fall back to `Ctrl+Alt+Shift+B` when another Windows app already owns `Ctrl+Alt+B`, and show the active shortcut in the tray menu.
- Automatically reconnect and restore the last requested lighting state when a Razer Chroma SDK update or service restart invalidates the active session.
- Keep the named-pipe command server alive after a recoverable connection error instead of leaving a stuck controller that owns the single-instance mutex but accepts no commands.

## 1.2.1 - 2026-07-18

- Made the Windows startup launch wait briefly and retry when the Razer Chroma service has not finished starting yet.
- Kept manual launches immediate, with no background retry loop after the tray controller is running.

## 1.2.0 - 2026-07-13

- Renamed public product to Razor Lightweight Keyboard Lighting Control
- Added visible Start with Windows checkbox to RGB popup
- Added Built by Amir footer Follow Amir link and Donate button
- Added embedded executable icon fallback for portable public use
- Added compressed self-contained Windows x64 release build
- Added release packaging script SHA-256 proof and MIT license
- Increased bounded cold Chroma request timeout after live public-name registration exceeded 3 seconds
- Refreshed public copy around full RGB customization and global hotkeys
- Added a real software screenshot to the public README

## 1.1.0 - 2026-07-13

- Added lightweight system tray controller with compact RGB wheel and brightness slider
- Added global hotkeys for black white and RGB popup
- Added persistent color brightness and last-mode settings
- Added Start with Windows registration enabled during install
- Preserved instant desktop shortcuts and hidden no-console controller
- Added safe build-install wrapper that stops the running tray before replacing its executable
- Added deterministic background-safe tray UI hotkey wheel brightness startup smoke coverage
- Assigned RGB popup to conflict-free `Ctrl+Alt+L` after live registration detected `Ctrl+Alt+R` already occupied

## 1.0.0 - 2026-07-13

- Added hidden Razer Chroma REST controller with heartbeat persistence
- Added instant black and white named-pipe commands
- Added two desktop shortcuts with distinct icons
- Added no-console single-file Windows publish flow
