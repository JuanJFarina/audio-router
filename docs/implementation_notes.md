# Implementation Notes

## Decisions Made During Development

### Source Modes

- `VirtualPlayback` is implemented as WASAPI capture against a selected capture endpoint. This is intended for virtual cable drivers that expose a recording side.
- `Loopback` is implemented with `WasapiLoopbackCapture` against a render endpoint and acts as the compatibility fallback path.

### Shared Source Buffer

- The shared ingress buffer is a bounded circular buffer of interleaved float samples.
- Output pipelines read from independent floating-point positions so drift correction can apply fractional stepping without rewriting the source buffer.

### Output Synchronization

- Each output stream keeps a buffered float render queue.
- A background sync controller compares per-output buffered-frame levels and nudges each pipeline's resample ratio inside a conservative `0.999x-1.001x` window.
- Manual delay trim is applied independently per output as a fixed read offset.

### Surround Handling

- The matrix mixer remains the primary routing primitive.
- `StereoUpmix` uses matrix presets plus a lightweight rear delay/high-frequency rolloff stage.
- `Advanced51` currently applies 5.1 role-based matrix presets. It does not yet separate LFE low-pass processing from the rest of the branch signal.

### UI Behavior

- The four tabs share the same output route collection, so device selection, role mapping, matrix gains, and EQ bands stay consistent.
- Surround role changes do not automatically overwrite a hand-tuned matrix. Use `Apply Surround Presets` from the toolbar when you want the recommended routing layout.

## Hardware Validation Still Required

The code now implements the planned application architecture, but these machine-specific checks still need to be run on the target PC:

1. Validate whether the Bluetooth adapter can sustain 2 or more simultaneous A2DP sinks.
2. Measure real-world latency skew and long-run drift for the selected speakers.
3. Confirm the exact virtual audio driver pair that works best as the default Windows ingress path.
4. Tune default buffer sizes if the target machine needs more stability than the current low-latency defaults provide.
