using System;
using System.Collections.Generic;
using System.IO;
using NAudio.Wave;

namespace Vesper
{
    public sealed class AudioAnalysisResult
    {
        public string FileName { get; set; }
        public long FileSizeBytes { get; set; }
        public TimeSpan Duration { get; set; }
        public int SampleRate { get; set; }
        public int Channels { get; set; }
        public double PeakDbfs { get; set; }
        public double RmsDbfs { get; set; }
        public double CrestFactorDb { get; set; }
        public double EstimatedBitrateKbps { get; set; }
        public List<double> WaveformPeaks { get; set; }

        public AudioAnalysisResult()
        {
            WaveformPeaks = new List<double>();
        }
    }

    public static class AudioAnalysisService
    {
        public static AudioAnalysisResult Analyze(string filePath, int waveformBuckets = 1200)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                throw new FileNotFoundException("The selected audio file could not be found.", filePath);

            waveformBuckets = Math.Max(100, Math.Min(5000, waveformBuckets));
            var info = new FileInfo(filePath);
            using (var reader = new AudioFileReader(filePath))
            {
                int channels = Math.Max(1, reader.WaveFormat.Channels);
                int sampleRate = reader.WaveFormat.SampleRate;
                double durationSeconds = Math.Max(0.001, reader.TotalTime.TotalSeconds);
                long totalFrames = Math.Max(1L, (long)(durationSeconds * sampleRate));
                long totalSamplesExpected = Math.Max(1L, totalFrames * channels);
                var result = new AudioAnalysisResult
                {
                    FileName = info.Name,
                    FileSizeBytes = info.Length,
                    Duration = reader.TotalTime,
                    SampleRate = sampleRate,
                    Channels = channels,
                    EstimatedBitrateKbps = info.Length * 8.0 / durationSeconds / 1000.0
                };

                float[] buffer = new float[32768];
                double sumSquares = 0.0;
                double peak = 0.0;
                long samplesRead = 0;
                int read;
                while ((read = reader.Read(buffer, 0, buffer.Length)) > 0)
                {
                    for (int i = 0; i < read; i++)
                    {
                        double value = Math.Abs(buffer[i]);
                        if (value > peak) peak = value;
                        sumSquares += value * value;
                        long bucket = Math.Min(waveformBuckets - 1,
                            samplesRead * waveformBuckets / totalSamplesExpected);
                        while (result.WaveformPeaks.Count <= bucket) result.WaveformPeaks.Add(0.0);
                        if (value > result.WaveformPeaks[(int)bucket])
                            result.WaveformPeaks[(int)bucket] = value;
                        samplesRead++;
                    }
                }

                while (result.WaveformPeaks.Count < waveformBuckets) result.WaveformPeaks.Add(0.0);
                double rms = samplesRead > 0 ? Math.Sqrt(sumSquares / samplesRead) : 0.0;
                result.PeakDbfs = ToDbfs(peak);
                result.RmsDbfs = ToDbfs(rms);
                result.CrestFactorDb = peak > 0.0 && rms > 0.0
                    ? result.PeakDbfs - result.RmsDbfs
                    : 0.0;
                return result;
            }
        }

        private static double ToDbfs(double amplitude)
        {
            if (amplitude <= 0.000001) return -120.0;
            return Math.Max(-120.0, 20.0 * Math.Log10(amplitude));
        }
    }
}
