# Audio Router

`Audio Router` is a Windows desktop application that captures system audio from a preferred virtual playback path or a WASAPI loopback fallback, then fans that signal out to multiple output devices with a per-output mix matrix, 8-band parametric EQ, drift correction, and surround-role presets.

## What's Included

- `AudioRouter.Core`
  - WASAPI capture and render orchestration using NAudio
  - Shared circular source buffer for multi-device fan-out
  - Per-output matrix mixing, EQ, delay trim, and drift correction
  - Surround presets for stereo, stereo-upmix, and advanced 5.1 routing
  - JSON configuration persistence
- `AudioRouter.App`
  - WPF MVVM shell for device selection, matrix editing, EQ editing, and surround mapping
  - Runtime status display for per-output buffer health and resample ratio
- `AudioRouter.Tests`
  - Focused tests around the ring buffer, matrix mixer, and biquad filter

## Prerequisites

- Windows 10 or later
- .NET 10 SDK
- A virtual audio device such as [VB-Cable](https://vb-audio.com/Cable/)
- Bluetooth hardware and drivers that support your desired number of simultaneous A2DP sinks

## Build And Run

```powershell
dotnet restore
dotnet build AudioRouter.sln
dotnet test AudioRouter.Tests/AudioRouter.Tests.csproj
dotnet run --project AudioRouter.App/AudioRouter.App.csproj
```

## Typical Setup

1. Install a virtual playback/cable driver.
2. Set that virtual playback endpoint as the Windows default output.
3. In `Audio Router`, choose `VirtualPlayback` mode and select the cable's capture side.
4. Add your render devices, assign roles, then apply the recommended surround preset if needed.
5. Fine-tune the matrix, EQ, and per-output delay.
6. If the router is already running, click `Apply Changes` to push non-structural edits into the active session.
7. Save the configuration for reuse.

## Loopback Reliability Notes

- The current hardened build is focused on `Loopback` reliability first.
- In `Loopback` mode, start playback on the selected source device before clicking `Start Router`, so the app can warm up on real captured frames.
- The selected loopback source cannot also be one of the routed outputs.
- Automatic cross-output drift sync is disabled by default for stability while the baseline routing path is hardened.

## Important Limitations

- Multi-Bluetooth playback on Windows is hardware- and driver-dependent. The app exposes the routing logic, but the final device count still depends on the machine.
- The sync controller uses gentle resample-ratio corrections to keep buffer fill levels aligned, but it cannot remove all RF jitter or codec latency spikes.
- Advanced 5.1 routing assumes PCM multichannel ingress. Encoded Dolby/DTS passthrough is not implemented.
- The current UI applies recommended surround matrices explicitly with the toolbar action rather than silently rewriting a hand-edited matrix.

## Configuration File

The app stores its configuration at:

```text
%AppData%\AudioRouter\router-config.json
```

## Repo Layout

```text
AudioRouter.sln
AudioRouter.Core/
AudioRouter.App/
AudioRouter.Tests/
docs/project_plan.md
```
