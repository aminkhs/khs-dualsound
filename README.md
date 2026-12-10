<p align="center">
  <img src="assets/app-icon.png" alt="KHS DualSound Icon" width="112" />
</p>

<h1 align="center">KHS DualSound (صدای دوگانه)</h1>

<p align="center">
  <strong>Cross-platform dual audio output &amp; synchronized playback for Windows 10/11 and Android 8+ — built with KHS Design System.</strong>
</p>

<p align="center">
  <a href="https://dualsound.aminkhs.com">Website &amp; Download</a> •
  <a href="https://github.com/aminkhs/khs-dualsound/releases">GitHub Releases</a> •
  <a href="https://aminkhs.com">aminkhs.com</a>
</p>

---

## Features (`v1.1.1`)

### 1. Cross-Platform Radar & Sync (Android ↔ Android & Windows ↔ Android)
- **SHAREit-Style Discovery Radar:** Automatic UDP broadcast discovery over **Wi-Fi / Mobile Hotspot** (default, lowest latency) plus **Bluetooth Classic RFCOMM** fallback.
- **LocalSend-Style Device Aliases:** Every device receives a friendly default Persian alias (e.g., «موج لیمویی») with a one-tap **Rename («تغییر نام»)** control directly beneath the device name.
- **Synchronized Track Party & Live System Audio:**
  - Host an audio file (`MP3/M4A/WAV/FLAC`) and start playback across all connected Windows & Android devices at a synchronized NTP-calibrated timestamp (`±1000 ms` live Host & Guest delay controls + `1 kHz` sync pulse).
  - Broadcast **live system audio** from Windows (`WASAPI Loopback`) or Android 10+ (`AudioPlaybackCapture`) over low-latency `48 kHz` 5ms UDP packets.

### 2. Windows Local Dual-Output Router
- **Hybrid Modes:** Instant driverless **Loopback Mirror** mode + full **Virtual Hub** (`VB-Cable` / virtual driver) mode with automatic Windows default device switch & crash-safe restore.
- **Per-Output Control:** Independent volume (`0–120%` with soft limiter), mute, click-free delay (`0–500 ms` + `+150 ms` Bluetooth preset), Hermite sample-rate resampling (`44.1/48/96 kHz`), clock-drift compensation, and 4-stage WASAPI/WaveOut fallback.

---

## Downloads (`v1.1.1`)

| Platform | File | Size | SHA-256 |
|---|---|---|---|
| **Windows 10/11 (x64 Portable)** | `khs-dualsound-windows-portable-v1.1.1.zip` | `68.4 MB` | `ed34a30402440ce149d456e5ef4aee20d6a2c3f047bd8138142d740b3f9cd0eb` |
| **Android 8+ (Signed APK)** | `khs-dualsound-android-v1.1.1.apk` | `1.45 MB` | `cc2f49c25a38e5babd5bad95e40241d967c4b47d628bf461bcbde11ed20c317f` |

Download from **[dualsound.aminkhs.com](https://dualsound.aminkhs.com)** or **[GitHub Releases v1.1.1](https://github.com/aminkhs/khs-dualsound/releases/tag/v1.1.1)**.

---

## Project Structure

```text
KhsDualSound/
├── src/
│   ├── KhsDualSound.App/       # .NET 8 WinForms + WebView2 + WASAPI & Sync engine
│   └── KhsDualSound.Tests/     # xUnit tests (28 tests)
├── frontend/                   # React + TypeScript + Vite UI (KHS Design System)
├── android/                    # Kotlin + Jetpack Compose Android app + Foreground Service
├── server-cpanel/              # PHP 8.1+ / SQLite landing page & download/stats tracker
├── packaging/                  # Portable build script & Inno Setup installer script
└── assets/                     # App icon assets
```

---

## Build & Test from Source

```powershell
# Windows (.NET 8 + React/Vite)
cd frontend && npm install && npm run build && cd ..
dotnet test KhsDualSound.sln -c Release
powershell -ExecutionPolicy Bypass -File .\packaging\build-release.ps1

# Android (JDK 17 + Android SDK)
cd android
.\gradlew.bat testDebugUnitTest assembleRelease
```

---

## License

MIT License — see [LICENSE](LICENSE).
