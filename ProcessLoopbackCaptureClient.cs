using System;
using System.Diagnostics;
using System.ComponentModel;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Vesper
{
    /// <summary>
    /// .NET Framework-side client for the isolated .NET 9 process-loopback helper.
    /// The helper owns WASAPI/NAudio 3; this class only transports framed PCM.
    /// </summary>
    internal sealed class ProcessLoopbackCaptureClient : IDisposable
    {
        private const int MaximumFrameLength = 1024 * 1024;
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
        private static extern bool GetNamedPipeServerProcessId(
            Microsoft.Win32.SafeHandles.SafePipeHandle pipeHandle, out uint serverProcessId);

        private readonly object _sync = new object();
        private NamedPipeClientStream _pipe;
        private Process _host;
        private CancellationTokenSource _stop;
        private Task _reader;
        private bool _disposed;

        [DataContract]
        private sealed class CaptureStreamMetadata
        {
            [DataMember(Name = "protocol")] public int Protocol { get; set; }
            [DataMember(Name = "processId")] public int ProcessId { get; set; }
            [DataMember(Name = "processStartTimeUtcTicks")] public long ProcessStartTimeUtcTicks { get; set; }
            [DataMember(Name = "includeProcessTree")] public bool IncludeProcessTree { get; set; }
            [DataMember(Name = "sampleRate")] public int SampleRate { get; set; }
            [DataMember(Name = "channels")] public int Channels { get; set; }
            [DataMember(Name = "sampleFormat")] public string SampleFormat { get; set; }
        }

        [DataContract]
        private sealed class CaptureTerminalStatus
        {
            [DataMember(Name = "status")] public string Status { get; set; }
            [DataMember(Name = "message")] public string Message { get; set; }
            [DataMember(Name = "droppedPackets")] public long DroppedPackets { get; set; }
        }

        public event Action<byte[]> AudioPacket;
        public event Action<string> StatusChanged;

        public async Task StartAsync(string helperPath, int processId, long processStartTimeUtcTicks, bool includeTree, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(helperPath)) throw new ArgumentException("Capture helper path is required.", nameof(helperPath));
            if (!File.Exists(helperPath)) throw new FileNotFoundException("The optional process-capture helper was not found beside Wicked Music.", helperPath);
            if (processId <= 0) throw new ArgumentOutOfRangeException(nameof(processId));
            if (processStartTimeUtcTicks <= 0) throw new ArgumentOutOfRangeException(nameof(processStartTimeUtcTicks));
            if (!includeTree) throw new ArgumentException("Windows process loopback cannot capture only the parent process; this client captures the selected app and its child processes.", nameof(includeTree));

            CancellationTokenSource stop;
            CancellationToken stopToken;
            lock (_sync)
            {
                if (_disposed) throw new ObjectDisposedException(nameof(ProcessLoopbackCaptureClient));
                if (_host != null) throw new InvalidOperationException("Process capture is already running.");
                stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                stopToken = stop.Token;
                _stop = stop;
            }

            string pipeName = "WickedMusic.ProcessCapture." + Guid.NewGuid().ToString("N");
            var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.In,
                PipeOptions.Asynchronous);
            var start = new ProcessStartInfo
            {
                FileName = helperPath,
                Arguments = "--pipe " + pipeName + " --pid " + processId + " --start-time-ticks " + processStartTimeUtcTicks + " --include-tree " + (includeTree ? "true" : "false"),
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(helperPath)
            };

            Process host = new Process { StartInfo = start, EnableRaisingEvents = true };
            try
            {
                if (!host.Start()) throw new InvalidOperationException("Windows could not start the process-capture helper.");

                lock (_sync)
                {
                    if (_disposed || !ReferenceEquals(_stop, stop) || stopToken.IsCancellationRequested)
                        throw new OperationCanceledException("Process capture was stopped before the helper connection began.", stopToken);
                    _host = host;
                    _pipe = pipe;
                }

                // If the helper exits before creating its pipe server, cancel the
                // connection immediately instead of waiting for the full timeout.
                using (var connectStop = CancellationTokenSource.CreateLinkedTokenSource(stopToken))
                {
                    EventHandler hostExited = (sender, args) =>
                    {
                        try { connectStop.Cancel(); } catch (ObjectDisposedException) { }
                    };
                    host.Exited += hostExited;
                    try
                    {
                        // Close the race where the process exited just before
                        // the Exited handler was attached.
                        if (host.HasExited) connectStop.Cancel();
                        await pipe.ConnectAsync(5000, connectStop.Token).ConfigureAwait(false);

                        // Pin the connected pipe to the exact helper process we launched.
                        // A random pipe name is not, by itself, server authentication.
                        uint serverProcessId;
                        if (!GetNamedPipeServerProcessId(pipe.SafePipeHandle, out serverProcessId))
                            throw new Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error(), "Could not verify the process-capture pipe server.");
                        if (serverProcessId != (uint)host.Id)
                            throw new UnauthorizedAccessException("The process-capture pipe is not owned by the helper process Wicked Music launched.");
                    }
                    finally
                    {
                        host.Exited -= hostExited;
                    }
                }

                RaiseStatus("Connected to process-capture helper for PID " + processId + ".");
                lock (_sync)
                {
                    if (_disposed || !ReferenceEquals(_host, host) || !ReferenceEquals(_stop, stop) || stopToken.IsCancellationRequested)
                        throw new OperationCanceledException("Process capture was stopped while the helper was connecting.", stopToken);
                    _reader = Task.Run(() => ReadFramesAsync(pipe, stopToken, processId, processStartTimeUtcTicks, includeTree), stopToken);
                }
            }
            catch
            {
                try { pipe.Dispose(); } catch { }
                try { if (!host.HasExited) host.Kill(); } catch { }
                host.Dispose();
                bool ownsStop;
                lock (_sync)
                {
                    if (ReferenceEquals(_pipe, pipe)) _pipe = null;
                    if (ReferenceEquals(_host, host)) _host = null;
                    ownsStop = ReferenceEquals(_stop, stop);
                    if (ownsStop) _stop = null;
                }
                if (ownsStop)
                {
                    try { stop.Cancel(); } catch { }
                    stop.Dispose();
                }
                throw;
            }
        }

        private async Task ReadFramesAsync(NamedPipeClientStream pipe, CancellationToken cancellationToken, int expectedProcessId, long expectedProcessStartTimeUtcTicks, bool expectedIncludeTree)
        {
            bool terminalStatusReported = false;
            bool metadataReceived = false;
            bool audioReceived = false;
            var strictUtf8 = new UTF8Encoding(false, true);
            try
            {
                byte[] header = new byte[5];
                while (!cancellationToken.IsCancellationRequested)
                {
                    if (!await ReadExactlyAsync(pipe, header, 0, header.Length, cancellationToken).ConfigureAwait(false)) break;
                    int frameLength = header[0] | (header[1] << 8) | (header[2] << 16) | (header[3] << 24);
                    if (frameLength < 1 || frameLength > MaximumFrameLength)
                        throw new InvalidDataException("Process-capture helper sent an invalid frame length.");
                    int payloadLength = frameLength - 1;
                    byte[] payload = new byte[payloadLength];
                    if (payloadLength > 0 && !await ReadExactlyAsync(pipe, payload, 0, payloadLength, cancellationToken).ConfigureAwait(false))
                        throw new EndOfStreamException("Process-capture helper closed during a frame.");

                    byte frameType = header[4];
                    if (frameType == 1)
                    {
                        // The helper must identify its stream before sending audio.
                        if (metadataReceived || audioReceived || payload.Length == 0)
                            throw new InvalidDataException("Process-capture helper sent duplicate, late, or empty stream metadata.");
                        string metadata = strictUtf8.GetString(payload);
                        CaptureStreamMetadata streamMetadata;
                        try
                        {
                            var serializer = new DataContractJsonSerializer(typeof(CaptureStreamMetadata));
                            using (var metadataStream = new MemoryStream(payload))
                                streamMetadata = (CaptureStreamMetadata)serializer.ReadObject(metadataStream);
                        }
                        catch (Exception ex)
                        {
                            throw new InvalidDataException("Process-capture helper sent invalid stream metadata.", ex);
                        }
                        if (streamMetadata == null || streamMetadata.Protocol != 2 ||
                            streamMetadata.ProcessId != expectedProcessId || streamMetadata.ProcessStartTimeUtcTicks != expectedProcessStartTimeUtcTicks || streamMetadata.IncludeProcessTree != expectedIncludeTree ||
                            streamMetadata.SampleRate != 44100 || streamMetadata.Channels != 1 ||
                            !string.Equals(streamMetadata.SampleFormat, "pcm_s16le", StringComparison.Ordinal))
                            throw new InvalidDataException("Process-capture helper stream format or protocol version is unsupported.");
                        metadataReceived = true;
                        RaiseStatus("Connected to the selected app audio stream (44.1 kHz, mono PCM).");
                    }
                    else if (frameType == 2)
                    {
                        // The helper contract is mono signed 16-bit PCM:
                        // metadata must precede audio and every frame must contain complete samples.
                        if (!metadataReceived)
                            throw new InvalidDataException("Process-capture helper sent audio before stream metadata.");
                        if (payload.Length == 0 || (payload.Length & 1) != 0)
                            throw new InvalidDataException("Process-capture helper sent an empty or misaligned PCM audio frame.");
                        audioReceived = true;
                        var callback = AudioPacket;
                        if (callback != null) callback(payload);
                    }
                    else if (frameType == 3)
                    {
                        if (payload.Length == 0)
                            throw new InvalidDataException("Process-capture helper sent an empty terminal status frame.");

                        CaptureTerminalStatus terminal;
                        try
                        {
                            var serializer = new DataContractJsonSerializer(typeof(CaptureTerminalStatus));
                            using (var statusStream = new MemoryStream(payload))
                                terminal = (CaptureTerminalStatus)serializer.ReadObject(statusStream);
                        }
                        catch (Exception ex)
                        {
                            throw new InvalidDataException("Process-capture helper sent invalid terminal status.", ex);
                        }

                        if (terminal == null || string.IsNullOrWhiteSpace(terminal.Status) || terminal.DroppedPackets < 0)
                            throw new InvalidDataException("Process-capture helper sent incomplete terminal status.");

                        string dropped = terminal.DroppedPackets == 0
                            ? string.Empty
                            : terminal.DroppedPackets == 1
                                ? " 1 audio packet was dropped."
                                : " " + terminal.DroppedPackets + " audio packets were dropped.";
                        switch (terminal.Status)
                        {
                            case "target-exited":
                                RaiseStatus("Selected application exited." + dropped);
                                break;
                            case "stopped":
                                RaiseStatus("Capture stopped." + dropped);
                                break;
                            case "error":
                                if (string.IsNullOrWhiteSpace(terminal.Message))
                                    throw new InvalidDataException("Process-capture helper reported an error without a message.");
                                RaiseStatus("Capture error: " + terminal.Message + dropped);
                                break;
                            default:
                                throw new InvalidDataException("Process-capture helper sent an unknown terminal status.");
                        }

                        terminalStatusReported = true;
                        break;
                    }
                    else throw new InvalidDataException("Process-capture helper sent an unknown frame type.");
                }
            }
            catch (OperationCanceledException) { }
            catch (ObjectDisposedException) { }
            catch (IOException ex)
            {
                if (!cancellationToken.IsCancellationRequested)
                {
                    terminalStatusReported = true;
                    RaiseStatus("Process capture connection ended: " + ex.Message);
                }
            }
            catch (Exception ex)
            {
                if (!cancellationToken.IsCancellationRequested)
                {
                    terminalStatusReported = true;
                    RaiseStatus("Process capture failed: " + ex.Message);
                }
            }
            finally
            {
                if (!cancellationToken.IsCancellationRequested && !terminalStatusReported)
                    RaiseStatus("Process capture stopped.");

                // A reader can finish because of EOF, a malformed frame, or an I/O
                // failure. Release the helper and pipe instead of leaving capture
                // running with no consumer.
                CleanupCompletedReader(pipe);
            }
        }

        private void CleanupCompletedReader(NamedPipeClientStream completedPipe)
        {
            NamedPipeClientStream pipe = null;
            Process host = null;
            CancellationTokenSource stop = null;

            lock (_sync)
            {
                // Stop()/Dispose() may already own cleanup. Only the session that
                // still owns this exact pipe is allowed to detach and release it.
                if (!ReferenceEquals(_pipe, completedPipe)) return;

                pipe = _pipe;
                _pipe = null;
                host = _host;
                _host = null;
                stop = _stop;
                _stop = null;
                _reader = null;
            }

            if (stop != null)
            {
                try { stop.Cancel(); } catch (ObjectDisposedException) { }
            }
            if (pipe != null)
            {
                try { pipe.Dispose(); } catch { }
            }
            if (host != null)
            {
                try { if (!host.HasExited) host.Kill(); } catch { }
                try { host.WaitForExit(1500); } catch { }
                host.Dispose();
            }
            if (stop != null) stop.Dispose();
        }

        private static async Task<bool> ReadExactlyAsync(Stream stream, byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            int read = 0;
            while (read < count)
            {
                int amount = await stream.ReadAsync(buffer, offset + read, count - read, cancellationToken).ConfigureAwait(false);
                if (amount == 0)
                {
                    if (read == 0) return false;
                    throw new EndOfStreamException("Process-capture helper closed in the middle of a frame header or payload.");
                }
                read += amount;
            }
            return true;
        }

        private void RaiseStatus(string message)
        {
            var callback = StatusChanged;
            if (callback != null) callback(message);
        }

        public void Stop()
        {
            NamedPipeClientStream pipe;
            Process host;
            CancellationTokenSource stop;
            Task reader;
            lock (_sync)
            {
                pipe = _pipe; _pipe = null;
                host = _host; _host = null;
                stop = _stop; _stop = null;
                reader = _reader; _reader = null;
            }
            if (stop != null) { try { stop.Cancel(); } catch { } }
            if (pipe != null) { try { pipe.Dispose(); } catch { } }
            if (host != null)
            {
                try { if (!host.HasExited) host.Kill(); } catch { }
                try { host.WaitForExit(1500); } catch { }
                host.Dispose();
            }
            if (reader != null)
            {
                try { reader.Wait(500); }
                catch (AggregateException) { }
                catch (ObjectDisposedException) { }
            }
            if (stop != null) stop.Dispose();
        }

        public void Dispose()
        {
            lock (_sync) { if (_disposed) return; _disposed = true; }
            Stop();
        }
    }
}
