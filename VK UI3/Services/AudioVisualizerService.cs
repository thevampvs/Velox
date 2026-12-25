using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Windows.Win32;
using Windows.Win32.Media.Audio;
using Windows.Win32.System.Com;

namespace VK_UI3.Services
{
    public static class AudioVisualizerService
    {
        public const int BANDS = 36;
        public const int EQ_BANDS = 10;
        public const int FFT_SIZE = 2048;

        private static readonly float[] _ringBuffer = new float[FFT_SIZE];
        private static int _ringIndex = 0;
        private static readonly object _ringLock = new object();

        private static readonly float[] _hann = new float[FFT_SIZE];
        private static readonly float[] _fftReal = new float[FFT_SIZE];
        private static readonly float[] _fftImag = new float[FFT_SIZE];

        // Кэш FFT и адаптивного детектора битов (экономит ЦП: один расчёт на 16 мс)
        private static readonly object _fftLock = new object();
        private static long _lastFftTimestamp = 0;
        private static readonly long _fftCacheTicks = (long)(Stopwatch.Frequency * 0.016);
        private static readonly float[] _cachedSpectrum = new float[BANDS];
        private static readonly float[] _tenBandFlux = new float[EQ_BANDS];
        private static readonly float[] _eqBaseline = new float[EQ_BANDS];
        private static readonly float[] _eqPrev = new float[EQ_BANDS];
        private static float _currentBeatKick = 0f;
        private static float _agcPeak = 1.4f;

        // Предвычисленные таблицы частотных бинов (убирает Math.Pow из каждого кадра)
        private static int _cachedTableSampleRate = 0;
        private static readonly int[] _bandBinStart = new int[BANDS];
        private static readonly int[] _bandBinEnd = new int[BANDS];
        private static readonly float[] _bandBoost = new float[BANDS];
        private static readonly int[] _eqBinStart = new int[EQ_BANDS];
        private static readonly int[] _eqBinEnd = new int[EQ_BANDS];
        private static readonly double[] _eqCentersHz = { 32, 64, 125, 250, 500, 1000, 2000, 4000, 8000, 16000 };

        private static CancellationTokenSource _cts;
        private static bool _isRunning = false;
        private static int _startRefCount = 0;
        private static readonly object _syncLock = new object();
        private static int _sampleRate = 48000;

        static AudioVisualizerService()
        {
            for (int i = 0; i < FFT_SIZE; i++)
            {
                _hann[i] = 0.5f * (1.0f - (float)Math.Cos(2.0 * Math.PI * i / (FFT_SIZE - 1)));
            }
        }

        public static void Start()
        {
            lock (_syncLock)
            {
                _startRefCount++;
                if (_isRunning) return;
                _isRunning = true;
                _cts = new CancellationTokenSource();
                var token = _cts.Token;

                Task.Factory.StartNew(() => CaptureLoop(token), token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            }
        }

        public static void Stop()
        {
            lock (_syncLock)
            {
                if (_startRefCount > 0)
                    _startRefCount--;
                if (_startRefCount > 0 || !_isRunning) return;
                _isRunning = false;
                try
                {
                    _cts?.Cancel();
                    _cts?.Dispose();
                }
                catch { }
                _cts = null;

                lock (_ringLock)
                {
                    Array.Clear(_ringBuffer, 0, _ringBuffer.Length);
                }
            }
        }

        private static unsafe void CaptureLoop(CancellationToken token)
        {
            while (!token.IsCancellationRequested && _isRunning)
            {
                IMMDevice device = null;
                IAudioClient client = null;
                IAudioCaptureClient capture = null;
                Windows.Win32.Media.Audio.WAVEFORMATEX* pFormat = null;

                try
                {
                    PInvoke.CoCreateInstance<IMMDeviceEnumerator>(typeof(MMDeviceEnumerator).GUID, null, CLSCTX.CLSCTX_ALL, out var enumerator);
                    if (enumerator == null)
                    {
                        Thread.Sleep(500);
                        continue;
                    }

                    enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eConsole, out device);
                    if (device == null)
                    {
                        Thread.Sleep(500);
                        continue;
                    }

                    var iidClient = typeof(IAudioClient).GUID;
                    device.Activate(iidClient, CLSCTX.CLSCTX_ALL, null, out var clientObj);
                    if (clientObj == null)
                    {
                        Thread.Sleep(500);
                        continue;
                    }

                    client = (IAudioClient)clientObj;
                    client.GetMixFormat(out pFormat);
                    if (pFormat == null)
                    {
                        Thread.Sleep(500);
                        continue;
                    }

                    short channels = (short)pFormat->nChannels;
                    int sampleRate = (int)pFormat->nSamplesPerSec;
                    short bitsPerSample = (short)pFormat->wBitsPerSample;
                    if (sampleRate > 8000 && sampleRate < 384000)
                    {
                        _sampleRate = sampleRate;
                    }

                    // 0x00020000 = AUDCLNT_STREAMFLAGS_LOOPBACK
                    client.Initialize(AUDCLNT_SHAREMODE.AUDCLNT_SHAREMODE_SHARED, 0x00020000, 10000000, 0, pFormat, null);

                    var iidCapture = typeof(IAudioCaptureClient).GUID;
                    client.GetService(iidCapture, out var captureObj);
                    if (captureObj == null)
                    {
                        Thread.Sleep(500);
                        continue;
                    }

                    capture = (IAudioCaptureClient)captureObj;
                    client.Start();

                    while (!token.IsCancellationRequested && _isRunning)
                    {
                        capture.GetNextPacketSize(out var packetSize);

                        if (packetSize == 0)
                        {
                            Thread.Sleep(15);
                            continue;
                        }

                        byte* pData = null;
                        uint numFramesRead = 0;
                        uint flags = 0;
                        ulong devPos = 0;
                        ulong qpcPos = 0;

                        capture.GetBuffer(&pData, out numFramesRead, out flags, &devPos, &qpcPos);

                        if (numFramesRead > 0 && pData != null)
                        {
                            bool isSilent = (flags & 0x02) != 0; // AUDCLNT_BUFFERFLAGS_SILENT

                            lock (_ringLock)
                            {
                                if (isSilent)
                                {
                                    for (uint f = 0; f < numFramesRead; f++)
                                    {
                                        _ringBuffer[_ringIndex++ & (FFT_SIZE - 1)] = 0f;
                                    }
                                }
                                else if (bitsPerSample == 32)
                                {
                                    float* pFloats = (float*)pData;
                                    for (uint f = 0; f < numFramesRead; f++)
                                    {
                                        float sum = 0f;
                                        for (int ch = 0; ch < channels; ch++)
                                        {
                                            sum += pFloats[f * channels + ch];
                                        }
                                        _ringBuffer[_ringIndex++ & (FFT_SIZE - 1)] = sum / channels;
                                    }
                                }
                                else if (bitsPerSample == 16)
                                {
                                    short* pShorts = (short*)pData;
                                    for (uint f = 0; f < numFramesRead; f++)
                                    {
                                        float sum = 0f;
                                        for (int ch = 0; ch < channels; ch++)
                                        {
                                            sum += pShorts[f * channels + ch] / 32768.0f;
                                        }
                                        _ringBuffer[_ringIndex++ & (FFT_SIZE - 1)] = sum / channels;
                                    }
                                }
                            }

                            capture.ReleaseBuffer(numFramesRead);
                        }
                    }

                    client.Stop();
                }
                catch
                {
                    // Catch device invalidation or transient errors and safely retry
                }
                finally
                {
                    if (capture != null)
                    {
                        try { Marshal.ReleaseComObject(capture); } catch { }
                    }
                    if (client != null)
                    {
                        try { Marshal.ReleaseComObject(client); } catch { }
                    }
                    if (device != null)
                    {
                        try { Marshal.ReleaseComObject(device); } catch { }
                    }
                    if (pFormat != null)
                    {
                        try { Marshal.FreeCoTaskMem((IntPtr)pFormat); } catch { }
                    }
                }

                if (!token.IsCancellationRequested && _isRunning)
                {
                    Thread.Sleep(500);
                }
            }
        }

        private static void EnsureBinTables(int sampleRate)
        {
            if (_cachedTableSampleRate == sampleRate && sampleRate > 0) return;
            _cachedTableSampleRate = sampleRate;

            double rate = sampleRate > 0 ? sampleRate : 48000.0;
            double binWidth = rate / FFT_SIZE;
            int maxBin = FFT_SIZE / 2;

            const double minFreq = 32.0;
            const double maxFreq = 15000.0;
            for (int b = 0; b < BANDS; b++)
            {
                double t0 = (double)b / BANDS;
                double t1 = (double)(b + 1) / BANDS;
                double f0 = minFreq * Math.Pow(maxFreq / minFreq, t0);
                double f1 = minFreq * Math.Pow(maxFreq / minFreq, t1);

                int bin0 = Math.Max(1, (int)Math.Floor(f0 / binWidth));
                int bin1 = Math.Min(maxBin, Math.Max(bin0 + 1, (int)Math.Ceiling(f1 / binWidth)));
                _bandBinStart[b] = bin0;
                _bandBinEnd[b] = bin1;

                if (b < 8)
                    _bandBoost[b] = 1.35f + (8 - b) * 0.08f;
                else if (b < 20)
                    _bandBoost[b] = 1.6f;
                else
                    _bandBoost[b] = 2.0f + (b - 20) * 0.05f;
            }

            for (int i = 0; i < EQ_BANDS; i++)
            {
                double center = _eqCentersHz[i];
                double f0 = center * 0.72;
                double f1 = Math.Min(rate * 0.48, center * 1.40);
                int bin0 = Math.Max(1, (int)Math.Floor(f0 / binWidth));
                int bin1 = Math.Min(maxBin, Math.Max(bin0 + 1, (int)Math.Ceiling(f1 / binWidth)));
                _eqBinStart[i] = bin0;
                _eqBinEnd[i] = bin1;
            }
        }

        private static void EnsureFftUpdated()
        {
            long now = Stopwatch.GetTimestamp();
            if (now - _lastFftTimestamp < _fftCacheTicks)
                return;

            lock (_fftLock)
            {
                now = Stopwatch.GetTimestamp();
                if (now - _lastFftTimestamp < _fftCacheTicks)
                    return;
                _lastFftTimestamp = now;

                lock (_ringLock)
                {
                    int start = _ringIndex - FFT_SIZE;
                    for (int i = 0; i < FFT_SIZE; i++)
                    {
                        _fftReal[i] = _ringBuffer[(start + i) & (FFT_SIZE - 1)] * _hann[i];
                        _fftImag[i] = 0f;
                    }
                }

                ComputeFft(_fftReal, _fftImag);

                int rate = _sampleRate > 0 ? _sampleRate : 48000;
                EnsureBinTables(rate);

                // 1. Сырые значения 36 полос и адаптивная авторегулировка усиления (AGC против перегруза)
                float frameMax = 0f;
                Span<float> rawBands = stackalloc float[BANDS];
                for (int b = 0; b < BANDS; b++)
                {
                    int bin0 = _bandBinStart[b];
                    int bin1 = _bandBinEnd[b];
                    float maxMag = 0f;
                    float sumMag = 0f;
                    int count = 0;

                    for (int bin = bin0; bin < bin1; bin++)
                    {
                        float r = _fftReal[bin];
                        float im = _fftImag[bin];
                        float mag = MathF.Sqrt(r * r + im * im);
                        if (mag > maxMag) maxMag = mag;
                        sumMag += mag;
                        count++;
                    }

                    float bandVal = count > 0 ? (maxMag * 0.7f + (sumMag / count) * 0.3f) : 0f;
                    float raw = bandVal * _bandBoost[b] * 0.12f;
                    rawBands[b] = raw;
                    if (raw > frameMax) frameMax = raw;
                }

                if (frameMax > _agcPeak)
                    _agcPeak += (frameMax - _agcPeak) * 0.22f;
                else
                    _agcPeak = Math.Max(1.4f, _agcPeak * 0.992f);

                float normDivisor = Math.Max(1.0f, _agcPeak * 0.72f);
                for (int b = 0; b < BANDS; b++)
                {
                    _cachedSpectrum[b] = Math.Clamp(rawBands[b] / normDivisor, 0.0f, 1.0f);
                }

                // 2. 10-полосный спектральный поток (relative flux) — ловит биты даже при перегрузе и бас-бусте
                for (int i = 0; i < EQ_BANDS; i++)
                {
                    int bin0 = _eqBinStart[i];
                    int bin1 = _eqBinEnd[i];
                    float maxMag = 0f;
                    float sumMag = 0f;
                    int count = 0;

                    for (int bin = bin0; bin < bin1; bin++)
                    {
                        float r = _fftReal[bin];
                        float im = _fftImag[bin];
                        float mag = MathF.Sqrt(r * r + im * im);
                        if (mag > maxMag) maxMag = mag;
                        sumMag += mag;
                        count++;
                    }

                    float rawEq = count > 0 ? (maxMag * 0.65f + (sumMag / count) * 0.35f) * 0.12f : 0f;
                    float prevBase = _eqBaseline[i];
                    float alpha = rawEq > prevBase ? 0.10f : 0.06f;
                    float nextBase = prevBase + (rawEq - prevBase) * alpha;
                    _eqBaseline[i] = nextBase;

                    float delta = Math.Max(0f, rawEq - _eqPrev[i]);
                    float excess = Math.Max(0f, rawEq - prevBase * 1.06f);
                    float denom = Math.Max(0.22f, prevBase);
                    _tenBandFlux[i] = Math.Clamp((delta * 1.45f + excess * 0.90f) / denom, 0f, 1.0f);
                    _eqPrev[i] = rawEq;
                }

                float kick = Math.Clamp(_tenBandFlux[0] * 0.45f + _tenBandFlux[1] * 0.35f + _tenBandFlux[2] * 0.20f, 0f, 1.0f);
                _currentBeatKick = kick > 0f ? MathF.Pow(kick, 0.85f) : 0f;
            }
        }

        /// <summary>
        /// Возвращает невосприимчивый к перегрузу импульс бита (0..1) и, опционально,
        /// относительную энергию/удар по 10 полосам эквалайзера (32 Гц – 16 кГц).
        /// </summary>
        public static float GetBeatMetrics(float[] tenBandFlux = null)
        {
            EnsureFftUpdated();
            if (tenBandFlux != null && tenBandFlux.Length >= EQ_BANDS)
            {
                Array.Copy(_tenBandFlux, tenBandFlux, EQ_BANDS);
            }
            return _currentBeatKick;
        }

        /// <summary>
        /// Reads real frequency bands (0.0 to 1.0) into the destination array.
        /// Bars 0..8 correspond directly to real-time BASS frequencies.
        /// </summary>
        public static void GetSpectrum(float[] destination)
        {
            if (destination == null || destination.Length == 0) return;
            EnsureFftUpdated();
            Array.Copy(_cachedSpectrum, destination, Math.Min(destination.Length, BANDS));
        }

        private static void ComputeFft(float[] real, float[] imag)
        {
            int n = FFT_SIZE;
            int j = 0;
            for (int i = 0; i < n - 1; i++)
            {
                if (i < j)
                {
                    float tr = real[i]; real[i] = real[j]; real[j] = tr;
                    float ti = imag[i]; imag[i] = imag[j]; imag[j] = ti;
                }
                int k = n >> 1;
                while (k <= j)
                {
                    j -= k;
                    k >>= 1;
                }
                j += k;
            }

            for (int len = 2; len <= n; len <<= 1)
            {
                double angle = -2.0 * Math.PI / len;
                float wlen_r = (float)Math.Cos(angle);
                float wlen_i = (float)Math.Sin(angle);

                int half = len >> 1;
                for (int i = 0; i < n; i += len)
                {
                    float w_r = 1.0f;
                    float w_i = 0.0f;
                    for (int k = 0; k < half; k++)
                    {
                        int u = i + k;
                        int v = u + half;
                        float vr = real[v] * w_r - imag[v] * w_i;
                        float vi = real[v] * w_i + imag[v] * w_r;

                        real[v] = real[u] - vr;
                        imag[v] = imag[u] - vi;
                        real[u] += vr;
                        imag[u] += vi;

                        float next_w_r = w_r * wlen_r - w_i * wlen_i;
                        w_i = w_r * wlen_i + w_i * wlen_r;
                        w_r = next_w_r;
                    }
                }
            }
        }
    }
}
