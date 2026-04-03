# Audio Router Reliability Hardening Plan

## Purpose

This document turns the current prototype review into a concrete implementation plan for making `Audio Router` reliable and usable in day-to-day use.

The immediate goal is not to add more features. The goal is to stabilize the existing app so that:

- `Loopback` mode works consistently
- `Start Router` and `Stop Router` are deterministic
- one and two outputs can run without random crackling
- the UI accurately reflects what is actually active
- configuration changes can be applied safely while routing

## Current User-Tested Problems

Based on real testing on the target machine:

1. `Loopback` is the only mode that mostly works right now.
2. `VirtualPlayback` produced no sound and should not be treated as the primary short-term path.
3. `Stop Router` freezes every time.
4. `Start Router` is inconsistent. Sometimes routing starts cleanly, sometimes it partially works or fails.
5. Crackling can happen randomly even with a single output.
6. It is unclear whether an output marked as enabled in the UI is always truly active in the runtime engine.
7. Configuration cannot be changed while routing, which makes the current UX too rigid for tuning.

## Short-Term Product Decision

The next implementation cycle should explicitly prioritize reliability over new capabilities.

### Scope To Prioritize

- Stable `Loopback` ingress
- Stable single-output routing
- Stable two-output routing
- Accurate runtime status in the UI
- Safe live updates for non-structural settings

### Scope To Defer Until Stability

- `VirtualPlayback` as the default recommended mode
- aggressive automatic drift correction
- advanced surround improvements
- 5.1 expansion work
- adding more output-device complexity beyond two reliable outputs

## Root-Cause Hypotheses To Address

The current code suggests several likely causes for the fragility:

- Start-up races between capture becoming active and output streams being primed
- Blocking shutdown on the UI thread
- Engine-wide locking during teardown
- Per-buffer allocations in the real-time render loop
- Per-frame locking in the shared circular buffer read path
- Drift correction reacting to buffered-queue depth instead of true device timing
- No runtime session model that distinguishes saved config from actually running outputs
- No live configuration apply path, despite `AudioPipeline.Update(...)` already existing

## Workstreams

## 1. Lifecycle And State Machine

### Goal

Make `Start Router` and `Stop Router` deterministic and non-freezing.

### Files Most Likely Involved

- `AudioRouter.App/ViewModels/MainViewModel.cs`
- `AudioRouter.Core/Engine/AudioEngine.cs`
- `AudioRouter.Core/Capture/CaptureSourceBase.cs`
- `AudioRouter.Core/Output/DeviceOutputStream.cs`
- `AudioRouter.Core/Output/SyncController.cs`

### Implementation Tasks

- Introduce an explicit router state machine:
  - `Stopped`
  - `Starting`
  - `Running`
  - `Stopping`
  - `Faulted`
- Prevent conflicting commands while a transition is in progress.
- Move start and stop operations fully off the UI thread.
- Remove blocking waits from UI-triggered shutdown paths.
- Ensure the engine does not hold the main lock while calling device start, stop, or dispose operations.
- Add timeouts and cancellation-aware shutdown so a bad device cannot freeze the whole app.
- Surface startup and shutdown failures into the UI status area instead of failing silently.

### Acceptance Criteria

- Clicking `Stop Router` never freezes the window.
- Repeated `Start -> Stop -> Start` cycles work at least 20 times in a row.
- If start fails, the app returns to a clean `Stopped` or `Faulted` state and can retry without restarting the app.

## 2. Startup Warm-Up And Routing Determinism

### Goal

Prevent “works or does not work depending on luck” startup behavior.

### Files Most Likely Involved

- `AudioRouter.Core/Engine/AudioEngine.cs`
- `AudioRouter.Core/Capture/CaptureSourceBase.cs`
- `AudioRouter.Core/Capture/CircularBuffer.cs`
- `AudioRouter.Core/Output/DeviceOutputStream.cs`
- `AudioRouter.Core/Engine/AudioPipeline.cs`

### Implementation Tasks

- Add a capture warm-up stage before any output begins playback.
- Require a minimum amount of real captured audio to be present before priming outputs.
- Detect “capture started but no frames arrived” and report that explicitly.
- Add a startup report:
  - source selected
  - capture active
  - frames received
  - outputs requested
  - outputs successfully started
- If any required output cannot initialize, either:
  - fail the entire start cleanly, or
  - allow partial start but clearly mark failed outputs in the UI

### Acceptance Criteria

- Startup behavior is repeatable.
- The app never silently starts outputs against an empty source buffer.
- The user can always tell whether the router is truly running and which outputs are active.

## 3. Real-Time Audio Path Hardening

### Goal

Remove avoidable sources of crackling, underruns, and timing instability.

### Files Most Likely Involved

- `AudioRouter.Core/Output/DeviceOutputStream.cs`
- `AudioRouter.Core/Capture/CircularBuffer.cs`
- `AudioRouter.Core/Engine/AudioPipeline.cs`
- `AudioRouter.Core/Engine/AudioFormat.cs`

### Implementation Tasks

- Eliminate per-cycle allocations in the output refill path.
- Reuse or pool float and byte buffers instead of allocating on every fill.
- Replace per-frame locked reads with bulk reads or a less contended ring-buffer strategy.
- Increase buffer targets to a more conservative “safe” default while stabilizing Bluetooth playback.
- Add configurable latency profiles:
  - `Safe`
  - `Balanced`
  - `Low Latency`
- Track underruns, refill delay, and average buffered milliseconds per output.
- Ensure single-output mode bypasses unnecessary multi-output synchronization logic.

### Acceptance Criteria

- Single-output `Loopback` playback runs for at least 15 minutes without audible crackling.
- Two-output routing is materially more stable than the current build.
- Runtime status clearly shows whether crackling correlates with underruns.

## 4. Output Activation And Runtime Truth

### Goal

Ensure the UI reflects what the engine actually activated.

### Files Most Likely Involved

- `AudioRouter.App/ViewModels/MainViewModel.cs`
- `AudioRouter.App/ViewModels/DeviceSelectionViewModel.cs`
- `AudioRouter.App/ViewModels/OutputDeviceViewModel.cs`
- `AudioRouter.Core/Engine/AudioEngine.cs`
- `AudioRouter.Core/Models/RouterModels.cs`

### Implementation Tasks

- Separate “saved configuration” from “running session state”.
- Add explicit runtime status per output:
  - `Requested`
  - `Starting`
  - `Running`
  - `Failed`
  - `Stopped`
- Show per-output errors directly in the UI.
- Mark outputs that were enabled in config but failed to initialize at runtime.
- Distinguish between:
  - checked in the editor
  - active in the running session

### Acceptance Criteria

- The user can always see whether a checked output is actually active.
- Partial startup failures are visible and diagnosable.
- Saved config can no longer be confused with runtime activation.

## 5. Live Configuration While Routing

### Goal

Allow tuning during playback without requiring a full stop/start cycle for every change.

### Files Most Likely Involved

- `AudioRouter.App/ViewModels/MainViewModel.cs`
- `AudioRouter.App/ViewModels/OutputDeviceViewModel.cs`
- `AudioRouter.Core/Engine/AudioEngine.cs`
- `AudioRouter.Core/Engine/AudioPipeline.cs`

### Implementation Tasks

- Introduce a running-session apply path that updates active pipelines.
- Allow live changes for non-structural settings:
  - output gain
  - delay trim
  - matrix gains
  - EQ bands
  - surround-role presets
- Treat structural changes as restart-required:
  - source mode change
  - source device change
  - add/remove output
  - output device reassignment
- Add UI affordances:
  - `Apply Changes`
  - `Revert`
  - `Restart Required`
- Reuse the existing `AudioPipeline.Update(...)` path instead of rebuilding everything for simple changes.

### Acceptance Criteria

- The user can tune matrix, EQ, and delay while routing.
- The app clearly indicates which edits apply instantly and which require restart.
- A live settings change never forces a freeze or accidental full session teardown.

## 6. Drift Correction Rework

### Goal

Avoid making Bluetooth playback worse while trying to auto-correct sync.

### Files Most Likely Involved

- `AudioRouter.Core/Output/SyncController.cs`
- `AudioRouter.Core/Output/DeviceOutputStream.cs`
- `AudioRouter.Core/Engine/AudioPipeline.cs`

### Implementation Tasks

- Disable auto drift correction by default during stabilization, especially for single-output mode.
- Keep manual per-output delay as the primary alignment tool.
- Rework sync logic so it is based on better timing signals than `BufferedWaveProvider` depth alone.
- Add a feature flag or user toggle for auto sync:
  - `Off`
  - `Conservative`
  - `Experimental`
- Log every correction applied so audible issues can be correlated with sync behavior.

### Acceptance Criteria

- Single-output routing never runs auto sync.
- Two-output routing is stable with auto sync disabled.
- Auto sync only becomes default again after it proves safer than manual-only alignment.

## 7. VirtualPlayback Recovery

### Goal

Repair the original preferred ingress path after `Loopback` mode is stable.

### Files Most Likely Involved

- `AudioRouter.Core/Capture/VirtualPlaybackSource.cs`
- `AudioRouter.App/ViewModels/DeviceSelectionViewModel.cs`
- `AudioRouter.App/ViewModels/MainViewModel.cs`

### Implementation Tasks

- Verify the expected VB-Cable style routing model:
  - render side is Windows default output
  - capture side is selected as app ingress
- Add startup diagnostics for virtual ingress:
  - selected capture endpoint
  - channel count
  - frames arriving or not arriving
- Detect “virtual device selected but silence persists” and show guided troubleshooting.
- Confirm whether the selected device list and labels are clear enough for users to choose the correct side of the virtual cable.
- Do not block stabilization on this work; ship it only after loopback is dependable.

### Acceptance Criteria

- Virtual ingress either works predictably or fails with an explicit actionable error.
- Users can tell exactly which endpoint should be chosen in the app.

## 8. Logging And Observability

### Goal

Make runtime failures debuggable without guessing.

### Files Most Likely Involved

- `AudioRouter.App/ViewModels/MainViewModel.cs`
- `AudioRouter.Core/Engine/AudioEngine.cs`
- `AudioRouter.Core/Output/DeviceOutputStream.cs`
- `AudioRouter.Core/Capture/CaptureSourceBase.cs`

### Implementation Tasks

- Add a structured in-memory event log visible in the UI.
- Add optional file logging under `%AppData%/AudioRouter/logs/`.
- Log key events:
  - source selected
  - capture started
  - first frame received
  - output start success/failure
  - underrun count spikes
  - sync adjustments
  - stop started/completed
  - exceptions
- Add a lightweight runtime health panel with:
  - capture frames received
  - per-output buffered ms
  - underruns
  - current router state

### Acceptance Criteria

- Every failed start or stop leaves enough evidence to diagnose what happened.
- Crackling reports can be correlated with actual underrun or sync events.

## 9. Test Strategy

### Unit And Component Tests

- Add tests for router state transitions.
- Add tests for startup warm-up logic.
- Add tests that verify `StopAsync` can complete after partial startup failure.
- Add tests for runtime pipeline updates via `AudioPipeline.Update(...)`.
- Add tests that ensure disabled outputs do not enter the running session.

### Manual Validation Matrix

#### Milestone A

- `Loopback`, one output, 20 start/stop cycles
- no freeze
- no silent starts

#### Milestone B

- `Loopback`, one Bluetooth output, 15-minute playback
- confirm no sustained crackling

#### Milestone C

- `Loopback`, two outputs, 20 start/stop cycles
- both outputs clearly show `Running` state
- no ambiguity between checked and active state

#### Milestone D

- `Loopback`, live tuning during routing
- gain, EQ, delay, and matrix changes apply without restart

#### Milestone E

- `VirtualPlayback` validation after the above passes

## Suggested Delivery Order

### Phase 1

- Lifecycle and state machine
- Startup warm-up
- Runtime status visibility

### Phase 2

- Real-time audio path hardening
- Disable or reduce automatic drift sync
- Stabilize one-output and two-output loopback playback

### Phase 3

- Live configuration apply
- Separate runtime session state from saved config

### Phase 4

- Virtual playback recovery
- Revisit sync controller sophistication

## Definition Of “Usable”

The app should only be considered reliably usable when all of the following are true:

1. `Stop Router` never freezes the app.
2. `Start Router` succeeds or fails deterministically with a clear reason.
3. Single-output `Loopback` is stable for long listening sessions.
4. Two-output `Loopback` is stable enough for repeated real use.
5. The UI always shows what is actually running.
6. Common tuning changes can be made while routing.

## Immediate Next Implementation Target

If implementation resumes now, the next development pass should focus only on this narrow slice:

1. Fix the lifecycle model so start and stop are deterministic.
2. Add a startup warm-up barrier before outputs begin playback.
3. Add runtime output-state reporting so the UI can distinguish enabled vs truly active outputs.
4. Disable or severely limit auto sync until the baseline path is stable.
5. Remove allocations and reduce locking in the render loop.

This is the shortest path from “promising prototype” to “actually usable tool.”
