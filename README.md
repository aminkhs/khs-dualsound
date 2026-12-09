<p align="center">
  <img src="assets/app-icon.png" alt="KHS DualSound Icon" width="112" />
</p>

<h1 align="center">KHS DualSound (صدای دوگانه)</h1>

<p align="center">
  <strong>Windows 10/11 dual audio output router &amp; delay sync app — built with .NET 8, NAudio WASAPI, WebView2, React, and KHS Design System.</strong>
</p>

<p align="center">
  <a href="https://dualsound.aminkhs.com">Website &amp; Download</a> •
  <a href="https://github.com/aminkhs/khs-dualsound/releases">GitHub Releases</a> •
  <a href="https://aminkhs.com">aminkhs.com</a>
</p>

---

## Overview

**KHS DualSound** lets you route Windows system audio simultaneously to **two independent playback devices** (wired headphones + Bluetooth, two Bluetooth 5+ headphones, speaker + USB DAC, etc.) without the clutter of studio mixers like VoiceMeeter.

### Key Features
- **Hybrid Routing Modes:**
  - **Loopback Mirror Mode (Driverless):** Captures Output A via `WASAPI Loopback` and mirrors it to Output B immediately with zero virtual driver installation.
  - **Virtual Hub Mode (VB-Cable / Virtual Audio Driver):** Automatically switches Windows default playback to the virtual hub via COM `IPolicyConfig`, provides independent software volume (`0–120%` with soft limiter), mute, and delay on both channels, and safely restores your previous Windows default device on stop, exit, or crash recovery.
- **Sync Delay (`0–500 ms`) & `1 kHz` Sync Test Pulse:** Align wired headphones with Bluetooth latency (including a one-click `+150 ms` Bluetooth preset) using click-free crossfaded delay lines.
- **Sample-Rate & Clock-Drift Compensation:** 4-point Hermite cubic resampler (`44.1 kHz` ↔ `48 kHz` ↔ `96 kHz`) with adaptive `±0.5%` micro-drift compensation for long sessions.
- **Hot-Plug & Bluetooth Resilience:** Watches `IMMNotificationClient` device changes; if one headset disconnects, the other keeps playing and auto-reconnects when the device returns.
- **KHS Design System UI (Persian RTL + Dark/Light/System):** Built on `KHS Design System` tokens with offline bundled `Estedad` & `Inter` fonts, System Tray minimize, and `Ctrl+Alt+D` global hotkey.
- **Landing & Analytics Tracker (`server-cpanel/`):** Includes the Persian landing page for `dualsound.aminkhs.com`, tracked `/download/windows` endpoint, and WordPress-ready JSON stats API (`/api/stats`).

---

## Download (Windows 10/11 64-bit)

Download the self-contained portable release (`v1.0.0`, `68.3 MB`, no `.NET` install required) from:
- **[dualsound.aminkhs.com](https://dualsound.aminkhs.com)**
- **[GitHub Releases](https://github.com/aminkhs/khs-dualsound/releases/tag/v1.0.0)**

`SHA-256 (khs-dualsound-windows-portable-v1.0.0.zip):`
```text
8de4f4d271b59f66766b2d6f287a27fe8175009f932f15915e87cb23887874d0
```

---

## Project Structure

```text
KhsDualSound/
├── src/
│   ├── KhsDualSound.App/       # .NET 8 WinForms + WebView2 host & WASAPI DSP engine
│   └── KhsDualSound.Tests/     # xUnit DSP, bridge parsing, channel mapping & settings tests
├── frontend/                   # React + TypeScript + Vite UI (KHS Design System)
├── server-cpanel/              # PHP 8.1+ / SQLite landing page & download/stats tracker
├── packaging/                  # Portable build script & Inno Setup installer script
└── assets/                     # App icon assets
```

---

## Build & Test from Source

### Prerequisites
- `.NET 8 SDK` (`8.0.x`)
- `Node.js` (`20+`) & `npm`
- Windows 10/11 with `Microsoft Edge WebView2 Runtime`

### Commands
```powershell
# 1. Build frontend bundle into src/KhsDualSound.App/wwwroot
cd frontend
npm install
npm run build
cd ..

# 2. Run unit tests (18 tests)
dotnet test KhsDualSound.sln -c Release

# 3. Publish self-contained win-x64 portable package
powershell -ExecutionPolicy Bypass -File .\packaging\build-release.ps1
```

---

## License

MIT License — see [LICENSE](LICENSE).
