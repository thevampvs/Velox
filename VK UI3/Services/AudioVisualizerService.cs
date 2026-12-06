using System;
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
        public const int FFT_SIZE = 2048;

        private static readonly float[] _ringBuffer = new float[FFT_SIZE];
        private static int _ringIndex = 0;
        private static readonly object _ringLock = new object();

        private static readonly float[] _hann = new float[FFT_SIZE];
        private static readonly float[] _fftReal = new float[FFT_SIZE];
        private static readonly float[] _fftImag = new float[FFT_SIZE];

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
                            Thread.Sleep(5);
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

        /// <summary>
        /// Reads real frequency bands (0.0 to 1.0) into the destination array.
        /// Bars 0..8 correspond directly to real-time BASS frequencies.
        /// </summary>
        public static void GetSpectrum(float[] destination)
        {
            if (destination == null || destination.Length < BANDS) return;

            // Copy the most recent FFT_SIZE samples from circular buffer
            lock (_ringLock)
            {
                int start = _ringIndex - FFT_SIZE;
                for (int i = 0; i < FFT_SIZE; i++)
                {
                    _fftReal[i] = _ringBuffer[(start + i) & (FFT_SIZE - 1)] * _hann[i];
                    _fftImag[i] = 0f;
                }
            }

            // Compute Fast Fourier Transform
            ComputeFft(_fftReal, _fftImag);

            // Group into 36 logarithmic bands from 32 Hz to 15000 Hz
            double minFreq = 32.0;
            double maxFreq = 15000.0;
            double rate = _sampleRate > 0 ? _sampleRate : 48000.0;
            double binWidth = rate / FFT_SIZE;

            for (int b = 0; b < BANDS; b++)
            {
                double t0 = (double)b / BANDS;
                double t1 = (double)(b + 1) / BANDS;

                double f0 = minFreq * Math.Pow(maxFreq / minFreq, t0);
                double f1 = minFreq * Math.Pow(maxFreq / minFreq, t1);

                int bin0 = (int)Math.Floor(f0 / binWidth);
                int bin1 = (int)Math.Ceiling(f1 / binWidth);
                if (bin0 < 1) bin0 = 1;
                if (bin1 <= bin0) bin1 = bin0 + 1;
                if (bin1 > FFT_SIZE / 2) bin1 = FFT_SIZE / 2;

                float maxMag = 0f;
                float sumMag = 0f;
                int count = 0;

                for (int bin = bin0; bin < bin1; bin++)
                {
                    float r = _fftReal[bin];
                    float im = _fftImag[bin];
                    float mag = (float)Math.Sqrt(r * r + im * im);
                    if (mag > maxMag) maxMag = mag;
                    sumMag += mag;
                    count++;
                }

                float bandVal = count > 0 ? (maxMag * 0.7f + (sumMag / count) * 0.3f) : 0f;

                // Perceptual frequency weighting
                // Bass (low bins) has high acoustic energy; treble needs boost to be visible
                float boost;
                if (b < 8)
                {
                    // Real Bass (32 Hz - 200 Hz): punchy kick & 808
                    boost = 1.35f + (8 - b) * 0.08f;
                }
                else if (b < 20)
                {
                    // Mids (200 Hz - 2 kHz)
                    boost = 1.6f;
                }
                else
                {
                    // Highs (2 kHz - 15 kHz)
                    boost = 2.0f + (b - 20) * 0.05f;
                }

                float rawHeight = bandVal * boost * 0.12f;
                float clamped = Math.Clamp(rawHeight, 0.0f, 1.0f);

                destination[b] = clamped;
            }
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
