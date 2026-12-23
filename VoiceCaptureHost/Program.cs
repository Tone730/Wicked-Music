using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Channels;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace WickedMusic.VoiceCaptureHost;

internal static class Program
{
    private const int SampleRate = 44100;
    private const int Channels = 2;
    private const int MaxQueuedPackets = 12;
    private const int MaximumFrameLength = 1024 * 1024;

    private static async Task<int> Main(string[] args)
    {
        if (!TryReadArguments(args, out string pipeName, out int processId, out long processStartTimeUtcTicks, out bool includeTree))
        {
            Console.Error.WriteLine("Usage: WickedMusic.VoiceCaptureHost.exe --pipe <name> --pid <process-id> --start-time-ticks <utc-ticks> --include-tree true");
            return 2;
        }

        if (!OperatingSystem.IsWindows())
        {
            Console.Error.WriteLine("Process loopback capture is available only on Windows.");
            return 3;
        }

        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 20348))
        {
            Console.Error.WriteLine("This helper requires Windows 10 build 20348 or later for the documented process-loopback activation path.");
            return 4;
        }

        using Process target = GetTargetProcess(processId, processStartTimeUtcTicks);
        using var shutdown = new CancellationTokenSource();
        Console.CancelKeyPress += (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            shutdown.Cancel();
        };

        await using var pipe = new NamedPipeServerStream(
            pipeName, PipeDirection.Out, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

        try
        {
            await pipe.WaitForConnectionAsync(shutdown.Token);
            await WriteFrameAsync(pipe, 1, JsonSerializer.SerializeToUtf8Bytes(new
            {
                protocol = 2,
                processId,
                processStartTimeUtcTicks,
                includeProcessTree = includeTree,
                sampleRate = SampleRate,
                channels = 1,
                sampleFormat = "pcm_s16le",
                note = "Audio packets are emitted only while the target process renders audio."
            }), shutdown.Token);

            var queue = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(MaxQueuedPackets)
            {
                SingleReader = true,
                SingleWriter = false,
                FullMode = BoundedChannelFullMode.Wait
            });

            long droppedPackets = 0;
            WaveFormat captureFormat = WaveFormat.CreateIeeeFloatWaveFormat(SampleRate, Channels);
            // This helper captures the selected app. ExcludeTargetProcessTree would
            // capture every other app instead, so only include mode is valid here.
            ProcessLoopbackMode mode = ProcessLoopbackMode.IncludeTargetProcessTree;

            await using WasapiRecorder recorder = await new WasapiRecorderBuilder()
                .WithProcessLoopback((uint)processId, mode)
                .WithFormat(captureFormat)
                .WithMmcssThreadPriority("Audio")
                .BuildAsync();

            recorder.DataAvailable += (buffer, flags, devicePosition, qpcPosition) =>
            {
                try
                {
                    byte[] pcm = ConvertStereoFloatToMonoPcm16(buffer);
                    if (pcm.Length > 0 && !queue.Writer.TryWrite(pcm))
                        Interlocked.Increment(ref droppedPackets);
                }
                catch (Exception)
                {
                    // Keep the real-time WASAPI callback free of synchronous console I/O.
                    // Count conversion failures alongside queue-overflow drops so the
                    // terminal diagnostic reflects packets lost before they reached IPC.
                    Interlocked.Increment(ref droppedPackets);
                }
            };

            string captureError = null!;
            int stopping = 0;
            recorder.RecordingStopped += (_, stopped) =>
            {
                if (Volatile.Read(ref stopping) != 0) return;
                string message = stopped.Exception != null
                    ? stopped.Exception.Message
                    : "The process audio capture stopped unexpectedly.";
                Interlocked.CompareExchange(ref captureError, message, null);
                shutdown.Cancel();
            };

            recorder.StartRecording();
            Task writer = WriteAudioQueueAsync(pipe, queue.Reader, shutdown.Token);
            try
            {
                // A broken client pipe faults the writer. Observe that immediately so the
                // helper does not remain alive until the captured application exits.
                while (!shutdown.IsCancellationRequested && !target.HasExited && !writer.IsCompleted)
                    await Task.Delay(100, shutdown.Token);

                if (writer.IsFaulted)
                    await writer;
            }
            catch (OperationCanceledException) { }
            finally
            {
                Interlocked.Exchange(ref stopping, 1);
                recorder.StopRecording();
                queue.Writer.TryComplete();
                try { await writer; }
                catch (OperationCanceledException) { }
                catch (IOException ex) { Console.Error.WriteLine("Capture client disconnected: " + ex.Message); }
                catch (Exception ex) { Console.Error.WriteLine("Audio pipe writer stopped: " + ex.Message); }

                // Do not attempt a terminal frame after the client has disconnected.
                if (pipe.IsConnected)
                {
                    try
                    {
                        await WriteFrameAsync(pipe, 3, JsonSerializer.SerializeToUtf8Bytes(new
                        {
                            status = captureError != null ? "error" : (target.HasExited ? "target-exited" : "stopped"),
                            message = captureError,
                            droppedPackets = Interlocked.Read(ref droppedPackets)
                        }), CancellationToken.None);
                    }
                    catch (IOException ex) { Console.Error.WriteLine("Could not send final capture status: " + ex.Message); }
                }
            }
            return captureError == null ? 0 : 5;
        }
        catch (OperationCanceledException)
        {
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            try
            {
                if (pipe.IsConnected)
                    await WriteFrameAsync(pipe, 3, JsonSerializer.SerializeToUtf8Bytes(new { status = "error", message = ex.Message, droppedPackets = 0L }), CancellationToken.None);
            }
            catch { }
            return 1;
        }
    }

    private static Process GetTargetProcess(int processId, long expectedStartTimeUtcTicks)
    {
        try
        {
            Process process = Process.GetProcessById(processId);
            if (process.HasExited)
            {
                process.Dispose();
                throw new InvalidOperationException("The target process has already exited.");
            }
            long actualStartTimeUtcTicks = process.StartTime.ToUniversalTime().Ticks;
            if (actualStartTimeUtcTicks != expectedStartTimeUtcTicks)
            {
                process.Dispose();
                throw new InvalidOperationException("The selected process exited and its PID was reused; refresh the application list and select the process again.");
            }
            return process;
        }
        catch (ArgumentException)
        {
            throw new InvalidOperationException("The requested target process was not found.");
        }
    }

    private static bool TryReadArguments(string[] args, out string pipeName, out int processId, out long processStartTimeUtcTicks, out bool includeTree)
    {
        pipeName = string.Empty;
        processId = 0;
        processStartTimeUtcTicks = 0;
        includeTree = false;

        // The launcher always supplies four named arguments. Requiring the exact
        // shape prevents duplicate flags, ignored tokens, and implicit defaults.
        if (args == null || args.Length != 8) return false;

        bool hasPipe = false;
        bool hasPid = false;
        bool hasStartTime = false;
        bool hasIncludeTree = false;

        for (int i = 0; i < args.Length; i += 2)
        {
            string value = args[i + 1];
            switch (args[i])
            {
                case "--pipe":
                    if (hasPipe || string.IsNullOrWhiteSpace(value)) return false;
                    pipeName = value;
                    hasPipe = true;
                    break;
                case "--pid":
                    if (hasPid || !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out processId) || processId <= 0) return false;
                    hasPid = true;
                    break;
                case "--start-time-ticks":
                    if (hasStartTime || !long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out processStartTimeUtcTicks) || processStartTimeUtcTicks <= 0) return false;
                    hasStartTime = true;
                    break;
                case "--include-tree":
                    if (hasIncludeTree || !bool.TryParse(value, out includeTree)) return false;
                    hasIncludeTree = true;
                    break;
                default:
                    return false;
            }
        }

        const string pipePrefix = "WickedMusic.ProcessCapture.";
        return hasPipe && hasPid && hasStartTime && hasIncludeTree && includeTree &&
            pipeName.StartsWith(pipePrefix, StringComparison.Ordinal) &&
            Guid.TryParseExact(pipeName.Substring(pipePrefix.Length), "N", out _);
    }

    private static byte[] ConvertStereoFloatToMonoPcm16(ReadOnlySpan<byte> bytes)
    {
        // Each frame must contain one complete 32-bit float for both channels.
        // Reject partial frames instead of silently shifting or truncating samples.
        int bytesPerFrame = sizeof(float) * Channels;
        if (bytes.Length % bytesPerFrame != 0)
            throw new InvalidDataException("WASAPI supplied a partial stereo-float audio frame.");

        ReadOnlySpan<float> samples = MemoryMarshal.Cast<byte, float>(bytes);
        int frames = samples.Length / Channels;
        if (frames == 0) return Array.Empty<byte>();

        byte[] output = new byte[frames * 2];
        for (int frame = 0; frame < frames; frame++)
        {
            float left = float.IsFinite(samples[frame * 2]) ? samples[frame * 2] : 0f;
            float right = float.IsFinite(samples[frame * 2 + 1]) ? samples[frame * 2 + 1] : 0f;
            float mono = Math.Clamp((left + right) * 0.5f, -1f, 1f);
            short value = (short)Math.Round(mono * 32767f);
            BinaryPrimitives.WriteInt16LittleEndian(output.AsSpan(frame * 2, 2), value);
        }
        return output;
    }

    // Frame format: int32 little-endian payload length (including type byte), type byte, payload.
    // 1 = JSON metadata, 2 = raw PCM16 mono 44.1 kHz, 3 = JSON status/end message.
    private static async Task WriteFrameAsync(Stream stream, byte type, byte[] payload, CancellationToken cancellationToken)
    {
        if (payload == null) throw new ArgumentNullException(nameof(payload));
        if (payload.Length >= MaximumFrameLength)
            throw new InvalidDataException("Capture helper frame exceeds the protocol's 1 MiB limit.");

        byte[] header = new byte[5];
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(0, 4), checked(payload.Length + 1));
        header[4] = type;
        await stream.WriteAsync(header, cancellationToken);
        if (payload.Length > 0) await stream.WriteAsync(payload, cancellationToken);
        await stream.FlushAsync(cancellationToken);
    }

    private static async Task WriteAudioQueueAsync(Stream pipe, ChannelReader<byte[]> reader, CancellationToken cancellationToken)
    {
        await foreach (byte[] packet in reader.ReadAllAsync(cancellationToken))
            await WriteFrameAsync(pipe, 2, packet, cancellationToken);
    }
}
