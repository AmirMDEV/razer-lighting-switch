# Razor Lightweight Keyboard Lighting Control

Tiny Windows tray utility for direct Razer Blade RGB keyboard lighting. Pick any colour, adjust brightness, switch presets, or schedule daily changes without opening Synapse.

![Razor Lightweight Keyboard Lighting Control RGB wheel, brightness, startup, and Donate controls](docs/images/razor-lightweight-keyboard-lighting-control.png)

## Features

- Full RGB colour wheel for custom keyboard lighting
- Brightness control from 0% to 100%
- Razer lid logo light follows the keyboard and daily schedule
- Global hotkeys for black, white, and RGB controls
- Fast black and white presets
- Simple daily colour and brightness schedule
- Tiny system tray footprint
- Optional `Start with Windows` checkbox
- Light and dark themes

## Download

Download the Windows x64 installer ZIP from [GitHub Releases](https://github.com/AmirMDEV/razer-lighting-switch/releases/latest), extract it, and run `Install.ps1`. A standalone portable EXE is also provided.

Current direct hardware build targets the Razer Blade 15 Advanced Model (Mid 2021), USB product `1532:0276`. It does not require a Chroma REST session or `CHROMA APPS`. The controller verifies every 91-byte hardware command and reapplies the saved state after Windows startup and every 30 seconds.

## Hotkeys and controls

- Left-click the tray icon for the RGB wheel and brightness slider
- Tick or untick `Start with Windows` inside the popup
- Tick or untick `Razer logo light` to keep the lid logo in step with the keyboard; the tray menu has the same switch
- Select `Daily schedule...` to add, update, enable, or remove daily times
- Each schedule stores its own colour and brightness
- At startup, the latest enabled daily time is restored automatically
- The logo turns on with a lit colour and off for black, zero brightness, and the dark part of the schedule
- `Ctrl+Alt+B` sets black; if another app owns that Windows hotkey, the tray automatically uses `Ctrl+Alt+Shift+B` and shows the active shortcut
- `Ctrl+Alt+W` sets white
- `Ctrl+Alt+L` opens the RGB wheel
- Right-click the tray icon for presets, startup control, or exit
- Desktop shortcuts `Keyboard Black` and `Keyboard White` remain available through the local install helper

The app sends local HID feature reports to the laptop keyboard. Lighting commands stay on the computer.

## Portable use

Run `Razor-Lightweight-Keyboard-Lighting-Control-v1.5.0-win-x64.exe`. Keep the EXE in a permanent folder before enabling `Start with Windows`, since Windows starts that exact file path.

## Support

Built by Amir. Follow Amir at [followamir.com](https://followamir.com).

[Donate to Amir](https://www.paypal.com/donate/?hosted_button_id=2U2GXSKFJKJCA)

## Build

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build_release.ps1
```

Logs: `%LOCALAPPDATA%\Amir\RazerLightingSwitch\controller.log`

Settings: `%LOCALAPPDATA%\Amir\RazerLightingSwitch\settings.json`

## License

MIT
