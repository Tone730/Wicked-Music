# Per-application audio capture: implementation decision

## Current compatibility boundary

Wicked Music currently targets WPF on .NET Framework 4.7.2 and pins NAudio 2.3.0. That combination is intentional for the existing player and Voice Lab, but it does not expose NAudio's newer `WasapiRecorderBuilder.WithProcessLoopback(...)` API.

NAudio 3 adds the supported high-level process-loopback API, but NAudio 3 has a .NET 9 minimum target and drops .NET Framework support. Upgrading the existing application in place would therefore be a major framework migration, not a safe package-only update.

Microsoft's Application Loopback API uses `ActivateAudioInterfaceAsync` with the `VAD\\Process_Loopback` virtual device and an `AUDIOCLIENT_ACTIVATION_PARAMS` VT_BLOB. The activation is asynchronous. The returned process-loopback client requires an explicit capture format and event-driven loopback initialization; it must not be treated as a normal endpoint capture client or initialized by copying the existing `WaveInEvent` path.

## Integration architecture (implemented in code; validation pending)

Keep the current .NET Framework player stable and use a separate, optional Windows audio-capture helper process targeting .NET 9 and NAudio 3:

1. The WPF app selects a target process and starts the helper only when process capture is requested.
2. The helper owns all process-loopback activation, WASAPI capture, and NAudio 3 objects.
3. The helper sends framed PCM audio plus status metadata to the WPF app over a local named pipe. The current experimental protocol uses a 4-byte little-endian frame length and a 1-byte frame type, with a bounded maximum frame size. The receiver requires one metadata frame before audio, parses it as JSON, and verifies protocol version 2, the requested process ID, the selected process start-time identity, and the required include-process-tree mode, plus the expected 44.1 kHz mono signed-16-bit PCM format. It rejects duplicate/late metadata, malformed JSON/UTF-8, unsupported format declarations, unknown frame types, truncated frames, and empty or odd-length PCM packets. Protocol negotiation and sequence numbers remain future hardening work.
4. The WPF app converts the helper stream into its existing mixer format (44.1 kHz, mono PCM16) on a non-UI worker path, then routes it through the existing per-channel buffers and buses.
5. Stop, helper crash, target process exit, no-audio periods, and Windows versions below the documented minimum must produce clear status and deterministic cleanup.
6. Ship the helper self-contained if practical so users do not need to install a separate .NET runtime. Keep the helper optional and do not silently install drivers.

This isolates the framework boundary and avoids destabilizing the existing Vesper-derived player. The sidecar, IPC client, Voice Lab process selector/routing controls, and self-contained packaging are implemented. The main app and helper packaging have passed Windows CI on commit 9622526. Windows runtime validation remains outstanding.

## API behavior and constraints

- This app always uses include mode, which captures the selected process and its child-process tree. Exclude mode would capture everything except that tree, so it is deliberately rejected; Windows does not provide a process-loopback mode for capturing only the parent while excluding its children.
- Process-loopback activation is asynchronous; creation must await completion before starting capture.
- The process-loopback virtual device does not expose a normal mix format. The helper must request a known supported format explicitly and convert it before handing audio to the existing mixer.
- A target that is not currently rendering audio may produce no capture buffers. No buffers is not evidence that activation failed.
- The helper must handle target exit, activation failure, capture failure, cancellation, and shutdown without leaking COM interfaces or leaving a child process running.
- Do not use ordinary WASAPI endpoint loopback as a substitute: it captures the combined endpoint mix, not an individual process.
- The feature is integrated in code but is not runtime-verified. Do not describe it as reliable/complete until helper activation, audio delivery, process-exit handling, crash cleanup, and actual Windows runtime tests pass.

## References

- Microsoft Application Loopback sample: https://github.com/microsoft/Windows-classic-samples/tree/main/Samples/ApplicationLoopback
- Microsoft ActivateAudioInterfaceAsync: https://learn.microsoft.com/windows/win32/api/mmdeviceapi/nf-mmdeviceapi-activateaudiointerfaceasync
- Microsoft AUDIOCLIENT_PROCESS_LOOPBACK_PARAMS: https://learn.microsoft.com/windows/win32/api/audioclientactivationparams/ns-audioclientactivationparams-audioclient_process_loopback_params
- NAudio 2.3.0 release notes: https://github.com/naudio/NAudio/blob/main/RELEASE_NOTES.md
- NAudio 3 process-loopback API: https://naudio.github.io/NAudio/api/NAudio.Wave.WasapiRecorderBuilder.html


## Experimental helper implementation

An isolated `VoiceCaptureHost` project now exists under `VoiceCaptureHost/`. It targets .NET 9 / Windows x64, uses NAudio 3 process-loopback activation, requests 44.1 kHz stereo float capture, converts packets to 44.1 kHz mono PCM16, and serves them over a local named pipe whose server uses `PipeOptions.CurrentUserOnly` to accept clients only from the same Windows user. It accepts a pipe name, target PID, and an include-child-processes flag that must be true; exclude mode is rejected because it captures other processes rather than the selected app. The pipe framing is:

- 4-byte little-endian payload length (including the following type byte)
- 1-byte frame type: `1` metadata JSON, `2` PCM16 mono audio, `3` status JSON
- payload bytes

Audio packets are queued through a bounded channel; if the consumer cannot keep up, new packets are dropped rather than blocking the WASAPI callback. The converter rejects any callback payload that is not aligned to a complete stereo 32-bit-float frame before downmixing to mono PCM16. The helper reports a dropped-packet total in its terminal status frame.

**Integration status:** experimental end-to-end code path. The WPF application can launch the helper, connect over the named pipe, expose process selection, and route received audio into the existing Voice Lab buses. The Windows CI workflow builds the main app and publishes the helper as a self-contained x64 artifact; commit 9622526 passed both steps. Subsequent IPC hardening adds unexpected-capture-error reporting, truncated-frame rejection, cancellation-aware connection setup, helper-exit race handling, bounded reader shutdown, and strict metadata/audio-frame ordering checks. These are build-tested changes, not Windows runtime validation. Actual helper activation, audio delivery, process-exit behavior, crash recovery, disconnect handling, and device routing still require a real Windows runtime test before this can be called a verified feature.


## IPC validation hardening

The .NET Framework client now validates the stream handshake before routing samples: exactly one non-empty UTF-8 JSON metadata frame must precede audio, metadata cannot be repeated or arrive after audio begins, and audio packets must be non-empty and aligned to complete signed 16-bit samples. Terminal status may arrive before metadata so helper startup failures can still be reported. Both sender and receiver enforce the 1 MiB frame limit, and truncated headers/payloads are rejected. Startup also watches for helper exit while connecting, checks the process state after event subscription, and shutdown cancels the reader, closes the pipe, stops the child process, and briefly waits for reader completion.

These checks reduce malformed or out-of-order IPC reaching the audio mixer; they do not replace real Windows validation of activation, capture, timing, and device routing.


Protocol version 2 also binds the stream to the requested process ID, the selected process creation timestamp (UTC ticks), and the required include-child-processes setting (true). The helper rechecks that timestamp before activating capture, preventing a recycled PID from silently targeting a different application. A helper that reports a different target or a false include-child-processes setting is rejected before its audio packets can enter the mixer.


## Local IPC access control

The .NET 9 helper creates its named-pipe server with `PipeOptions.CurrentUserOnly`, so Windows restricts connecting clients to the same user and elevation level. The .NET Framework 4.7.2 client intentionally uses asynchronous I/O without that option because its target framework reference set does not expose the flag. After connecting, the client calls Windows `GetNamedPipeServerProcessId` and requires the server PID to equal the exact helper process it launched; failure to query or a PID mismatch aborts the connection. The client also uses a per-session random GUID pipe name and validates the stream handshake against the requested process ID and capture mode before accepting audio. These checks complement server-side access control and framed-protocol validation.


The client authenticates the named-pipe server process using the Windows `GetNamedPipeServerProcessId` API and compares it with the PID of the helper process started by the app. This avoids claiming that the .NET Framework client can use the newer `PipeOptions.CurrentUserOnly` flag, which is unavailable in its target reference assemblies. See [Microsoft's GetNamedPipeServerProcessId documentation](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-getnamedpipeserverprocessid).


## Helper command-line validation

The helper now requires the exact four-argument-pair launch shape used by the WPF client: `--pipe`, `--pid`, `--start-time-ticks`, and `--include-tree`. Each option must appear exactly once, numeric identity values are parsed with invariant culture and must be positive, and the pipe name must match the application's fixed prefix followed by a GUID in `N` format. Unknown, duplicate, missing, malformed, or extra arguments are rejected before the helper creates a pipe or starts capture. This is build-tested hardening; Windows runtime behavior remains unverified.


## Reader-completion cleanup

The .NET Framework client now treats reader completion as the end of the capture session. If the pipe reaches EOF or the reader exits after a malformed frame or I/O failure, the client atomically detaches that session's pipe, helper process, and cancellation source, then closes the pipe and terminates/reaps the helper. If the UI has already stopped or disposed the session, the reader's cleanup sees that ownership has moved and does not double-dispose resources. This prevents a helper from continuing to capture and fill its bounded queue after the client has stopped consuming. CI build validation is required; actual Windows disconnect and device behavior remains untested.


## Terminal status reporting

The WPF IPC client now parses terminal status frames as structured JSON instead of displaying raw JSON in the Voice Lab status line. It validates the status name and non-negative dropped-packet count, then translates normal stop, target-process exit, and capture error outcomes into readable messages. An error status without an error message and unknown terminal status values are rejected as malformed protocol data. The helper's terminal dropped-packet total is included in the user-facing message. This improves diagnostics but does not replace Windows runtime validation.


The Voice Lab status line now omits packet-loss text when the helper reports zero dropped packets. When packets were dropped, it reports the singular or plural count. This keeps normal stop/exit messages concise while preserving useful overload diagnostics.


Startup failures now use the same terminal-status shape as an established capture session, including an explicit droppedPackets value of zero. This keeps the receiver's status contract consistent even when helper activation fails before stream metadata is sent.


The WASAPI data callback does not write conversion exceptions to standard error. Callback failures increment the same dropped-packet counter reported in the terminal status, avoiding synchronous console I/O on the real-time audio callback thread.
