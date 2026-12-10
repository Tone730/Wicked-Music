using System;
using NAudio.CoreAudioApi;
using NAudio.Dsp;
using NAudio.Wave;

namespace Vesper
{
    // Captures the Windows default output mix. This reacts to all audio on that output,
    // not exclusively Wicked Music playback.
    public sealed class AudioReactiveCapture : IDisposable
    {
        private WasapiLoopbackCapture _capture;
        private readonly object _sync = new object();
        private float[] _bands = new float[32];
        private bool _disposed;

        public bool IsRunning { get { return _capture != null; } }

        public bool Start()
        {
            if (_disposed || _capture != null) return _capture != null;
            try
            {
                var capture = new WasapiLoopbackCapture();
                capture.DataAvailable += OnDataAvailable;
                capture.RecordingStopped += OnRecordingStopped;
                _capture = capture;
                capture.StartRecording();
                return true;
            }
            catch
            {
                Stop();
                return false;
            }
        }

        public float[] GetBands()
        {
            lock (_sync) return (float[])_bands.Clone();
        }

        private void OnDataAvailable(object sender, WaveInEventArgs e)
        {
            try
            {
                var capture = _capture;
                if (capture == null || e.BytesRecorded <= 0) return;
                WaveFormat format = capture.WaveFormat;
                int bytesPerSample = Math.Max(1, format.BitsPerSample / 8);
                int channels = Math.Max(1, format.Channels);
                int frames = Math.Min(1024, e.BytesRecorded / (bytesPerSample * channels));
                if (frames < 64) return;

                var fft = new Complex[1024];
                for (int i = 0; i < frames; i++)
                {
                    double mono = 0;
                    for (int channel = 0; channel < channels; channel++)
                    {
                        int offset = (i * channels + channel) * bytesPerSample;
                        mono += ReadSample(e.Buffer, offset, format.BitsPerSample, format.Encoding);
                    }
                    mono /= channels;
                    double window = 0.54 - 0.46 * Math.Cos(2.0 * Math.PI * i / 1023.0);
                    fft[i].X = (float)(mono * window);
                    fft[i].Y = 0;
                }

                FastFourierTransform.FFT(true, 10, fft);
                var next = new float[32];
                int maxBin = 512;
                double nyquist = format.SampleRate / 2.0;
                for (int band = 0; band < next.Length; band++)
                {
                    double lowHz = 25.0 * Math.Pow(nyquist / 25.0, band / 32.0);
                    double highHz = 25.0 * Math.Pow(nyquist / 25.0, (band + 1) / 32.0);
                    int low = Math.Max(1, Math.Min(maxBin - 1, (int)(lowHz * 1024 / format.SampleRate)));
                    int high = Math.Max(low + 1, Math.Min(maxBin, (int)(highHz * 1024 / format.SampleRate)));
                    double sum = 0;
                    for (int bin = low; bin < high; bin++)
                    {
                        double magnitude = Math.Sqrt(fft[bin].X * fft[bin].X + fft[bin].Y * fft[bin].Y);
                        sum += magnitude;
                    }
                    double average = sum / Math.Max(1, high - low);
                    next[band] = (float)Math.Max(0, Math.Min(1, average * 7.5));
                }
                lock (_sync)
                {
                    for (int i = 0; i < _bands.Length; i++)
                        _bands[i] = Math.Max(next[i], _bands[i] * 0.72f);
                }
            }
            catch { }
        }

        private static double ReadSample(byte[] buffer, int offset, int bits, WaveFormatEncoding encoding)
        {
            if (encoding == WaveFormatEncoding.IeeeFloat && bits == 32)
                return BitConverter.ToSingle(buffer, offset);
            if (bits == 16)
                return BitConverter.ToInt16(buffer, offset) / 32768.0;
            if (bits == 24)
            {
                int value = buffer[offset] | (buffer[offset + 1] << 8) | (buffer[offset + 2] << 16);
                if ((value & 0x800000) != 0) value |= unchecked((int)0xFF000000);
                return value / 8388608.0;
            }
            if (bits == 32)
                return BitConverter.ToInt32(buffer, offset) / 2147483648.0;
            return 0;
        }

        private void OnRecordingStopped(object sender, StoppedEventArgs e)
        {
            var capture = _capture;
            _capture = null;
            if (capture != null)
            {
                capture.DataAvailable -= OnDataAvailable;
                capture.RecordingStopped -= OnRecordingStopped;
                capture.Dispose();
            }
        }

        public void Stop()
        {
            var capture = _capture;
            _capture = null;
            if (capture == null) return;
            try { capture.StopRecording(); } catch { }
            try { capture.Dispose(); } catch { }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Stop();
        }
    }
}
