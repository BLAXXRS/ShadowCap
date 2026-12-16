# ShadowCap

> **A lightweight, native Windows screen & game recorder with Instant Replay — inspired by the NVIDIA App overlay.**

![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011%20(x64)-0078D6?style=flat-square&logo=windows)
![Framework](https://img.shields.io/badge/Runtime-.NET%20Framework%204.8%20WPF-512BD4?style=flat-square)
![Capture](https://img.shields.io/badge/Capture-Windows%20Graphics%20Capture%20%2B%20NVENC-76B900?style=flat-square&logo=nvidia)
![Binary](https://img.shields.io/badge/Executable-~138%20KB-16A34A?style=flat-square)

![ShadowCap Overlay](assets/preview.png)

ShadowCap runs silently in the Windows system tray and opens a translucent dark overlay (`Alt+Z`) for hardware-accelerated recording, rolling **Instant Replay** buffering, native **WASAPI** system + microphone audio mixing, screenshots, and instant clip trimming — without heavy web runtimes or external virtual audio drivers.

---

## Key Features

### Instant Replay (Rolling Ring Buffer)
- Continuously buffers the last **`15s` / `30s` / `60s` / `2m` / `5m`** into lightweight 2-second MPEG-TS segments (`seg_%04d.ts`) in `%TEMP%\ShadowCap\Buffer_*`.
- Press **`Alt + F10`** (or click **Save Last Xs**) to concat-remux the buffered segments straight into `.mp4` (`-c copy -movflags +faststart`) in under a second — **without interrupting** the active ring buffer or re-encoding.
- Optional **Start Instant Replay on Launch** setting so buffering is always armed.

### Hardware-Accelerated Recording & Capture
- Uses **Windows Graphics Capture (`gfxcapture`)** to capture any display (`monitor_idx`) or individual application/game window (`hwnd` / title filter) with `display_border=false` and optional cursor capture.
- Auto-detects and verifies available encoders on startup, prioritizing hardware acceleration:
  - **NVIDIA NVENC H.264** (`h264_nvenc`)
  - **NVIDIA NVENC HEVC** (`hevc_nvenc`)
  - **Intel QuickSync H.264** (`h264_qsv`)
  - **AMD AMF H.264** (`h264_amf`)
  - **CPU x264** (`libx264` software fallback)
- Writes **crash-safe fragmented MP4** (`-movflags +frag_keyframe+empty_moov+default_base_moof`) with live elapsed timer and real-time file size counter.
- Supports **30 / 60 / 120 FPS**, **Native / 1440p / 1080p / 720p** scaling, and **5–80 Mbps** VBR bitrate.

### Native WASAPI Audio Engine (No Virtual Audio Cable Required)
- Captures **System Audio** (`AUDCLNT_STREAMFLAGS_LOOPBACK`) and **Microphone** directly via Windows CoreAudio COM interfaces (`IMMDeviceEnumerator`, `IAudioClient`, `IAudioCaptureClient`).
- Resamples and wall-clock-paces incoming audio into `48 kHz` stereo 16-bit PCM (`s16le`) over Windows named pipes (`\\.\pipe\shadowcap_*`), automatically padding silence during quiet desktop periods to prevent A/V drift.
- **Live Audio Mixer** in the overlay with real-time VU meters, `0–200%` gain sliders, instant mute/unmute, and **Push-to-Talk** key binding.
- **Separate Audio Tracks** option: save **Track 1 (System Audio)** and **Track 2 (Microphone)** independently inside `.mp4`, or mix them together into a single track.

### NVIDIA-Style Overlay, Corner HUD & Privacy
- **Capture-Excluded UI**: Uses `SetWindowDisplayAffinity` (`WDA_EXCLUDEFROMCAPTURE`) on Windows 10/11 so the ShadowCap overlay, corner HUD status pill, and toast notifications never appear inside recorded footage.
- **Non-Intrusive Corner HUD**: Click-through (`WS_EX_NOACTIVATE | WS_EX_TRANSPARENT`) status pill configurable to **Top Right**, **Top Left**, **Bottom Right**, **Bottom Left**, or **Hidden**, showing armed `REPLAY Xs`, pulsing `REC MM:SS`, and `MIC OFF` indicators.
- **Built-in Gallery & Fast Trimmer**: Browse recent recordings, replays, and screenshots with cached thumbnails, category filters, one-click Play/View, Locate in Explorer, Delete, and stream-copy **Trim** (`-c copy`) without re-encoding.
- **System Tray & Windows Startup**: Minimizes to the tray on close, supports launching directly in `--tray` mode, and registers with `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` when **Start with Windows** is enabled.

---

## Default Global Hotkeys

All shortcuts are global (work while games or other apps are focused) and can be rebound in **Hotkeys & HUD**:

| Action | Default Shortcut | Behavior |
| :--- | :--- | :--- |
| **Open / Hide Overlay** | `Alt + Z` | Toggles the ShadowCap control center |
| **Start / Stop Recording** | `Alt + F9` | Starts or finalizes a manual `.mp4` recording |
| **Save Instant Replay** | `Alt + F10` | Saves the rolling buffer to `Replays\` |
| **Toggle Instant Replay** | `Alt + Shift + R` | Arms or stops the rolling replay buffer |
| **Take Screenshot** | `Alt + F1` | Saves `.png` to `Screenshots\` (+ optional clipboard copy) |
| **Mute / Unmute Microphone** | `Alt + M` | Toggles mic capture live (even mid-recording) |

---

## Overlay Tabs & Configuration Overview

<details>
<summary><strong>Left Control Rail (Always Visible)</strong></summary>

- **Header Bar**: Encoder badge (`NVIDIA NVENC H.264`, etc.), live **Source** selector (`Display 1..N` or specific open window) with Refresh button, Hide (`Alt+Z`), and Quit.
- **Instant Replay Tile**: ON/OFF switch, buffer status LED, and **Save Last Xs** button.
- **Record Tile**: Start/Stop button, live `MM:SS` timer, and live `.mp4` file size.
- **Screenshot Tile**: Instant single-frame PNG capture.
- **Live Audio Mixer**: System Audio & Microphone toggles, `0–200%` volume sliders, and live VU meter bars.

</details>

<details>
<summary><strong>Tab 1: Gallery</strong></summary>

- Filter captures by **All**, **Instant Replay**, **Recording**, or **Screenshot**.
- Displays cached `320px` video thumbnails, duration (`ffprobe`), file size, and timestamp.
- Actions per item: **Play / View**, inline **Trim** (start/end seconds with lossless stream copy), **Locate** in File Explorer, and **Delete**.

</details>

<details>
<summary><strong>Tab 2: Video & Replay</strong></summary>

- **Video Encoder**: `Auto (Best Hardware)`, `NVIDIA NVENC H.264`, `NVIDIA NVENC HEVC`, `Intel QuickSync H.264`, `AMD AMF H.264`, or `CPU x264`.
- **Frame Rate**: `30 FPS`, `60 FPS`, `120 FPS`.
- **Resolution**: `In-Game / Native`, `1440p QHD`, `1080p FHD`, `720p HD`.
- **Bitrate**: `5 – 80 Mbps` slider.
- **Replay Length**: `15s`, `30s`, `60s`, `2m`, `5m`.
- **Toggles**: Capture Mouse Cursor, Exclude Overlay from Capture, Start Instant Replay on Launch.

</details>

<details>
<summary><strong>Tab 3: Audio</strong></summary>

- **System Audio Device** & **Microphone Device** selectors (enumerated via WASAPI `DEVICE_STATE_ACTIVE`).
- **Separate Audio Tracks**: Writes dual AAC tracks (`System Audio` + `Microphone`) into `.mp4`.
- **Push-to-Talk**: Enable toggle + customizable hold key (default `V`).

</details>

<details>
<summary><strong>Tab 4: Hotkeys & HUD</strong></summary>

- Interactive keybind buttons for all 6 global hotkeys (`Esc` to cancel rebinding).
- **Status Indicator Position**: `Top Right`, `Top Left`, `Bottom Right`, `Bottom Left`, `Hidden`.
- **Toggles**: Toast Notifications, Copy Screenshot to Clipboard, **Start with Windows**.
- **Save Location**: Configurable output folder (default `%USERPROFILE%\Videos\ShadowCap` with `Videos\`, `Replays\`, and `Screenshots\` subfolders).

</details>

---

## Architecture

```mermaid
flowchart LR
    subgraph UI["WPF Overlay & Tray (Program.cs)"]
        OV["OverlayWindow (Alt+Z)"]
        HUD["HudIndicatorWindow"]
        TOAST["ToastWindow"]
        HK["RegisterHotKey Sink"]
    end

    subgraph Audio["Native WASAPI (AudioEngine.cs)"]
        SYS["System Loopback Pump"] -->|48kHz s16le Named Pipe| FF
        MIC["Microphone Pump"] -->|48kHz s16le Named Pipe| FF
    end

    subgraph Cap["CaptureEngine.cs"]
        GFX["Windows Graphics Capture (gfxcapture)"] --> FF["FFmpeg (NVENC / QSV / AMF / x264)"]
        FF -->|Manual Record| MP4["Videos/ShadowCap_*.mp4"]
        FF -->|Rolling Ring Buffer| TS["Temp seg_*.ts"]
        TS -->|Concat Remux| REP["Replays/Replay_*.mp4"]
    end

    UI --> Cap
    UI --> Audio
```

### Project Structure

| File | Purpose |
| :--- | :--- |
| [src/Program.cs](src/Program.cs) | Single-instance mutex, WPF app lifecycle, system tray menu, global hotkey routing, crash logging |
| [src/CaptureEngine.cs](src/CaptureEngine.cs) | FFmpeg process management, encoder probing, recording, TS ring-buffer replay, screenshots, trimming |
| [src/AudioEngine.cs](src/AudioEngine.cs) | CoreAudio WASAPI COM interop, resampler, wall-clock silence-padded named pipe pumps, VU metering |
| [src/OverlayWindow.cs](src/OverlayWindow.cs) | NVIDIA-style dark control center, live mixer, Gallery, Video/Replay, Audio, and Hotkeys/HUD tabs |
| [src/HudIndicatorWindow.cs](src/HudIndicatorWindow.cs) | Click-through corner status indicator pill (`REPLAY` / `REC` / `MIC OFF`) |
| [src/ToastWindow.cs](src/ToastWindow.cs) | Auto-hiding corner notification cards |
| [src/NativeInterop.cs](src/NativeInterop.cs) | Win32 P/Invoke (`RegisterHotKey`, `SetWindowDisplayAffinity`, monitor/window enumeration, startup registry) |
| [src/Models.cs](src/Models.cs) | JSON-persisted `AppConfig` (`%LOCALAPPDATA%\ShadowCap\config.json`) and UI models |
| [src/Theme.cs](src/Theme.cs) | Dark palette brushes, custom toggle switches, and dark `ComboBox` templates |
| [tests/SelfTest.cs](tests/SelfTest.cs) | End-to-end automated verification (screenshot, recording, trim, instant replay) |
| [installer/Installer.cs](installer/Installer.cs) | Standalone WPF installer & uninstaller (`ShadowCapSetup.exe`) |
| [build.ps1](build.ps1) | Zero-MSBuild compiler script building `ShadowCap.exe` and `ShadowCapSetup.exe` |

---

## Requirements & Build

### Install (Recommended)
Download and run **`ShadowCapSetup.exe`** from Releases:
- Installs per-user into `%LOCALAPPDATA%\Programs\ShadowCap` (no admin required)
- Detects `ffmpeg` (and offers one-click `winget install Gyan.FFmpeg` if missing)
- Creates Desktop & Start Menu shortcuts, optional **Start with Windows**, and a Windows **Apps & Features** uninstaller (`Uninstall.exe`)

### Prerequisites
- **Windows 10 (2004+) or Windows 11 (x64)**
- **.NET Framework 4.8** (built into Windows 10/11)
- **`ffmpeg` & `ffprobe`** available on `PATH` (or installed via `winget install Gyan.FFmpeg`)

### Build from Source

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

This compiles `src\*.cs` directly with `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe` into `ShadowCap.exe`.

### Run

```powershell
# Launch with the overlay visible
.\ShadowCap.exe

# Launch minimized in the system tray
.\ShadowCap.exe --tray
```

### Run End-to-End Self-Test

```powershell
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$wpf = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"
$fx  = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
& $csc /nologo /platform:x64 /unsafe /out:"$env:TEMP\ShadowCapSelfTest.exe" `
  /reference:"$wpf\PresentationCore.dll" /reference:"$wpf\PresentationFramework.dll" `
  /reference:"$wpf\WindowsBase.dll" /reference:"$fx\System.Xaml.dll" `
  /reference:"$fx\System.Drawing.dll" /reference:"$fx\System.Windows.Forms.dll" `
  /reference:"$fx\System.Runtime.Serialization.dll" `
  src\Models.cs src\NativeInterop.cs src\AudioEngine.cs src\CaptureEngine.cs tests\SelfTest.cs
& "$env:TEMP\ShadowCapSelfTest.exe"
```
