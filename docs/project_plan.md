# Audio Router — Project Plan

## Overview

A Windows desktop application that acts as the main playback path for system audio and routes that audio to multiple Bluetooth speakers simultaneously, with per-output channel mixing and equalization. The preferred setup is to make a virtual playback device the Windows default output so all applications flow through the router before being distributed to Bluetooth outputs. Optionally, the app can support surround-style speaker mapping and stereo upmixing across 3+ speakers.

### Goals

- Connect 2 or more Bluetooth speakers (2 channels each)
- Use computer system audio as the source input (all applications)
- Prefer a dedicated virtual playback endpoint as the system-wide source device
- Customize which source channels are sent to each output via a matrix mixer
- Apply per-output parametric equalization
- Calibrate per-output latency offsets for tighter alignment
- Support manual speaker-role mapping for 3 stereo speakers
- Optionally decode 5.1 PCM or upmix stereo into a virtual surround layout when the source path provides multi-channel PCM

---

## Feasibility Notes (Windows + Bluetooth)

- Windows exposes Bluetooth speakers as separate stereo endpoints (A2DP). There is no built-in aggregate "multi-speaker" endpoint, so sync and routing must happen in-app.
- Simultaneous playback to 2+ Bluetooth speakers is adapter/driver dependent. Some setups need multiple Bluetooth adapters or a chipset/driver known to support concurrent A2DP sinks.
- A virtual playback device should be treated as the default input path for the app. WASAPI loopback capture remains a compatibility path, but it is less ideal because it places the router after the system mix rather than in the primary playback chain.
- Bluetooth latency is high and variable (codec + RF jitter). The app should combine auto drift correction with manual per-output delay trim.
- Individual output EQ is straightforward in-app because each output branch is already processed independently before render.
- True surround routing requires the upstream source path to deliver PCM multi-channel audio to the app. Encoded Dolby/DTS passthrough bitstreams are out of scope for v1.
- A practical v1 surround target is "speaker-role mapping" and stereo upmix across 3 stereo speakers. Native 5.1-to-3-speaker routing should be treated as an advanced mode gated by proof-of-concept results.

### Proof-of-Concept Gate (Do First)

Before building the full UI and DSP stack, validate the machine and Bluetooth stack:

1. Verify whether the target Windows setup can keep 2 simultaneous Bluetooth A2DP speakers connected and playing without dropouts.
2. Verify whether 3 simultaneous Bluetooth speakers is possible on the target hardware, or whether a second Bluetooth adapter is required.
3. Measure typical per-device latency and drift over 10-15 minutes of playback.
4. Confirm that a virtual playback device can be set as the default Windows output and successfully captured by the app in real time.
5. Confirm stable render behavior when each speaker has its own output stream and processing chain.
6. Define a go/no-go threshold for v1: for example, "2 speakers guaranteed, 3 speakers best-effort."

If these checks fail, the project should explicitly fall back to either:

- v1 supports only 2 Bluetooth outputs
- v1 recommends a mix of Bluetooth and wired outputs
- v1 requires multiple Bluetooth adapters for 3+ outputs

---

## Technology Stack

| Component | Choice | Reason |
|-----------|--------|--------|
| Language | C# (.NET 8+) | Strong Windows audio ecosystem, NAudio library |
| Audio Library | NAudio | WASAPI capture/render, device enumeration |
| GUI Framework | WPF | Native Windows, simple and functional |
| MVVM Toolkit | CommunityToolkit.Mvvm | RelayCommand, ObservableObject helpers |
| Config Format | JSON (System.Text.Json) | Built-in, human-readable |
| Drift Resampler | NAudio WDL resampler | Smooth fractional resampling for clock correction |
| Virtual Audio | VB-Cable or equivalent virtual playback driver | Primary system-wide audio ingress into the router |

### Audio Format

- Sample rate: 48 kHz
- Bit depth: 32-bit float (internal processing)
- Convert on output if device requires a different format

---

## Architecture

### Audio Pipeline

```
[System Apps]
      |
[Virtual Playback Device]  (preferred default Windows output)
      |
[Audio Router Ingress]
      |
Ring Buffer / Shared Source
      |
+--------------+--------------+
|              |              |
+- Output 1 -+ +- Output 2 -+ +- Output 3 -+
| Matrix Mix  | | Matrix Mix  | | Matrix Mix  |
| Param. EQ   | | Param. EQ   | | Param. EQ   |
| Delay+Sync  | | Delay+Sync  | | Delay+Sync  |
+--+------+--+ +--+------+--+ +--+------+--+
   L      R       L      R       L      R
   +--+---+       +--+---+       +--+---+
 BT Speaker 1   BT Speaker 2   BT Speaker 3
```

Compatibility mode:

```
[Default Windows Output] --> WASAPI Loopback Capture --> Audio Router Ingress
```

Each output branch runs independently: it reads from the shared input buffer, applies its own mix matrix and EQ chain, then writes to its WASAPI render stream. The virtual playback path should be the default architecture because it makes the router the explicit system audio source rather than trying to mirror an already-rendered endpoint.

### Project Structure

```
AudioRouter/
├── AudioRouter.sln
│
├── AudioRouter.Core/                  # Class library — no UI dependency
│   ├── Engine/
│   │   ├── AudioEngine.cs             # Orchestrates the full pipeline
│   │   ├── AudioPipeline.cs           # Per-output processing chain
│   │   └── AudioFormat.cs             # Shared format constants
│   ├── Capture/
│   │   ├── VirtualPlaybackSource.cs   # Primary ingress from virtual playback device
│   │   ├── LoopbackCaptureSource.cs   # Compatibility-mode WASAPI loopback wrapper
│   │   └── CircularBuffer.cs          # Lock-free ring buffer
│   ├── Routing/
│   │   ├── MixMatrix.cs               # N×M gain matrix
│   │   └── ChannelMapper.cs           # Preset mappings (stereo, 5.1, etc.)
│   ├── Processing/
│   │   ├── BiQuadFilter.cs            # Single biquad (IIR 2nd order)
│   │   ├── ParametricEQ.cs            # Ordered chain of BiQuadFilters
│   │   └── FilterDesign.cs            # Coefficient calculator (Audio EQ Cookbook)
│   ├── Output/
│   │   ├── DeviceEnumerator.cs        # List audio output devices
│   │   ├── DeviceOutputStream.cs      # WASAPI shared-mode render stream
│   │   └── SyncController.cs          # Cross-device drift compensation
│   └── Surround/
│       ├── SurroundDecoder.cs         # 5.1/7.1 → N stereo outputs
│       └── StereoUpmixer.cs           # Stereo → virtual surround
│
├── AudioRouter.App/                   # WPF application
│   ├── App.xaml / App.xaml.cs
│   ├── MainWindow.xaml                # Tab-based single window
│   ├── ViewModels/
│   │   ├── MainViewModel.cs
│   │   ├── DeviceSelectionViewModel.cs
│   │   ├── MixMatrixViewModel.cs
│   │   ├── EqualizerViewModel.cs
│   │   └── SurroundViewModel.cs
│   ├── Views/
│   │   ├── DeviceSelectionView.xaml   # Pick input + outputs
│   │   ├── MixMatrixView.xaml         # Grid of sliders
│   │   ├── EqualizerView.xaml         # Per-output EQ bands
│   │   └── SurroundView.xaml          # Speaker layout + mode
│   └── Helpers/
│       └── RelayCommand.cs
│
└── AudioRouter.Tests/                 # xUnit tests
    ├── MixMatrixTests.cs
    ├── BiQuadFilterTests.cs
    └── CircularBufferTests.cs
```

---

## Key Components

### 1. Matrix Mixer (`MixMatrix.cs`)

An N-input x M-output gain matrix. For stereo ingress into 3 stereo speakers (6 output channels):

```
              Spk1.L  Spk1.R  Spk2.L  Spk2.R  Spk3.L  Spk3.R
Input.Left  [  1.0     0.0     0.0     0.0     0.7     0.0   ]
Input.Right [  0.0     1.0     0.0     0.0     0.0     0.7   ]
```

- Each cell is a `float` gain (0.0 = silent, 1.0 = unity, >1.0 = amplify).
- The UI presents this as a grid of sliders.
- The mixing operation per sample frame is a matrix-vector multiply — extremely cheap at audio rates.

### 2. Parametric EQ (`ParametricEQ.cs` + `BiQuadFilter.cs`)

Per output device, a chain of **8 biquad bands**, each configurable:

| Parameter | Range | Description |
|-----------|-------|-------------|
| Type | Peak, LowShelf, HighShelf, LowPass, HighPass | Filter shape |
| Frequency | 20 Hz – 20 kHz | Center/corner frequency |
| Gain | -24 dB to +24 dB | Boost or cut |
| Q | 0.1 – 20.0 | Bandwidth (narrowness) |

- Coefficients computed using **Robert Bristow-Johnson Audio EQ Cookbook** formulas (industry standard).
- Each biquad is a 2nd-order IIR filter — 5 multiplies + 4 additions per sample.
- Eight bands per output is negligible CPU.

### 3. Clock Sync + Latency Alignment (`SyncController.cs`)

Bluetooth devices run on independent DAC clocks. Over time, one speaker will play slightly faster or slower than another.

**Strategy:**

- Each `DeviceOutputStream` monitors its WASAPI buffer fill level.
- `SyncController` compares fill levels across all outputs every ~100ms.
- If one output is drifting ahead/behind, apply a tiny **fractional resample ratio** adjustment (for example 0.999x-1.001x) instead of hard sample drops/inserts.
- Add a manual per-output delay trim (ms) for initial alignment of static Bluetooth latency differences.
- Target: keep outputs within a ~10-20ms alignment window after calibration for media playback.

### 4. Surround Sound

There are two levels of surround support, and they should be treated differently in the roadmap.

**Level A: speaker-role mapping (recommended v1)**  
The user assigns each stereo speaker pair a role such as front, rear, or center-fill. This works even when the source is only stereo because the app can upmix or duplicate selected channels through the matrix.

**Level B: 5.1 PCM routing (advanced mode)**  
Available only when the ingress path provides 6-channel PCM to the app, typically via a multi-channel virtual playback endpoint.

**5.1 PCM routing example**:

| Input Channel | Routed To |
|---------------|-----------|
| Front Left | Speaker 1 Left |
| Front Right | Speaker 1 Right |
| Center | Speaker 3 Left + Right (equal mix) |
| LFE (Sub) | All speakers (low-passed, configurable gain) |
| Rear Left | Speaker 2 Left |
| Rear Right | Speaker 2 Right |

**Stereo Upmix mode** — creates a surround-like layout from 2-channel content:

- **Front pair**: Original stereo signal (passed through).
- **Center**: Sum of L+R, attenuated by ~3dB (phantom center extraction).
- **Rear pair**: Difference signal (L-R), delayed by ~15-30ms, with some high-frequency roll-off — extracts ambience and reverb, creating a sense of envelopment.
- All configurable via the matrix mixer for fine-tuning.
- This mode is more realistic than true 5.1 ingest for early versions because most desktop content and Bluetooth paths will still be stereo.

---

## Development Plan

### Phase 0 — Feasibility + Risk Burn-Down

| Step | What | Key Work |
|------|------|----------|
| 0.1 | Bluetooth concurrency probe | Test 2 and 3 simultaneous Bluetooth A2DP outputs on target hardware |
| 0.2 | Multi-adapter fallback | Test whether a second Bluetooth adapter improves stability or output count |
| 0.3 | Latency/drift measurement | Log latency offsets, underruns, and drift over sustained playback |
| 0.4 | Virtual device validation | Make virtual playback device the default output and confirm clean capture ingress |
| 0.5 | Minimal multi-output prototype | Capture one source and fan out to 2+ render streams without UI |
| 0.6 | Go/no-go decision | Freeze realistic v1 device-count and surround scope based on measured behavior |

### Phase 1 — Core Audio Router + EQ

| Step | What | Key Work |
|------|------|----------|
| 1.1 | Project scaffolding | Solution, projects, NAudio NuGet, WPF skeleton |
| 1.2 | Device enumeration | List all audio output devices, detect Bluetooth endpoints |
| 1.3 | Capability checks | Surface Phase 0 findings and warn about adapter/driver limitations |
| 1.4 | Virtual playback ingress | Capture from the virtual playback endpoint used as system default |
| 1.5 | Loopback compatibility mode | Support capture from default output as a fallback path |
| 1.6 | Single-device output | Render captured audio to one selected speaker |
| 1.7 | Multi-device output | Render simultaneously to 2+ speakers |
| 1.8 | Per-output processing isolation | Keep each speaker on its own render stream and DSP chain |
| 1.9 | Circular buffer + threading | Lock-free shared buffer, separate capture/render threads |
| 1.10 | Matrix mixer | N×M routing with per-cell gain |
| 1.11 | Parametric EQ | 8-band biquad chain per output |
| 1.12 | Clock sync + delay trim | Drift detection + fractional resampling + per-output delay offsets |
| 1.13 | UI — Device selection | Pick ingress source + add/remove outputs |
| 1.14 | UI — Matrix mixer | Grid of sliders with left/right assignment presets |
| 1.15 | UI — EQ | Per-output band controls with frequency response preview |
| 1.16 | UI — latency calibration | Test tone/pulse and per-output delay controls |
| 1.17 | Config save/load | Persist settings to JSON |

### Phase 2 — Surround Sound

| Step | What | Key Work |
|------|------|----------|
| 2.1 | Speaker-role mapping | Let users assign outputs as front/rear/center-fill pairs |
| 2.2 | Stereo upmixer | L-R extraction, delay line, filtering for rear channels |
| 2.3 | UI — Surround config | Speaker layout diagram, mode selector (stereo/upmix/advanced 5.1) |
| 2.4 | Multi-channel ingress | Detect and capture 5.1/7.1 PCM when the virtual device provides it |
| 2.5 | 5.1 decoder | Map 6 input channels to 3 speaker pairs via matrix presets |
| 2.6 | Preset management | Save/load surround configurations |

---

## Dependencies

| Package | Source | Purpose |
|---------|--------|---------|
| NAudio | NuGet | WASAPI capture, render, device enumeration |
| CommunityToolkit.Mvvm | NuGet | MVVM helpers for WPF |
| System.Text.Json | Built-in | Config serialization |
| xUnit | NuGet | Unit testing |
| VB-Cable or equivalent | External | Virtual playback device for system-wide ingress |

---

## Constraints & Assumptions

- **Max outputs**: Designed for 2-6 simultaneous outputs; practical Bluetooth limit is typically 2-4 depending on adapter/driver.
- **Latency budget**: ~50ms processing buffer on top of Bluetooth latency (~100–200ms). Acceptable for media playback.
- **EQ bands**: 8 per output (can be made configurable later).
- **Platform**: Windows 10+ only (WASAPI dependency).
- **Primary ingress**: Preferred system setup uses a virtual playback device as the Windows default output.
- **Loopback path**: WASAPI loopback remains supported as a fallback compatibility mode.
- **Surround input**: Advanced surround decode assumes PCM multi-channel input, not encoded passthrough formats.
- **v1 surround expectation**: Stereo upmix and manual speaker-role mapping are more realistic than guaranteed native 5.1 ingest.
- **Sync tolerance**: target ~10-20ms relative alignment after calibration; occasional spikes are possible with RF congestion.
