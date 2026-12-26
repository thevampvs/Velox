using FFMediaToolkit;
using FFMediaToolkit.Audio;
using FFMediaToolkit.Decoding;
using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using VkNet.Model.Attachments;
using Windows.Foundation.Collections;
using Windows.Media.Core;
using Windows.Media.MediaProperties;
using Windows.Media.Playback;
using WinRT;
using VK_UI3.Services;

namespace MusicX.Services.Player.Sources;

using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

public class AudioEqualizer
{
    public class EqualizerBand
    {
        public string Name { get; }
        public float Frequency { get; }
        public float Width { get; }
        public float DefaultGain { get; }
        public float Gain { get; set; }
        public string WidthType { get; }

        public EqualizerBand(string name, float frequency, float width, float defaultGain, string widthType = "h")
        {
            Name = name;
            Frequency = frequency;
            Width = width;
            DefaultGain = defaultGain;
            Gain = defaultGain;
            WidthType = widthType;
        }

        public override string ToString()
        {
            return $"f={Frequency}:width_type={WidthType}:width={Width}:g={Gain}";
        }
    }

    public List<EqualizerBand> Bands { get; } = new List<EqualizerBand>();
    public bool IsEnabled { get; set; } = true;
    public float Preamp { get; set; } = 0f;

    // Скорость и тон
    public float PlaybackSpeed { get; set; } = 1.0f;
    public float PitchSemitones { get; set; } = 0f;
    public bool LinkSpeedAndPitch { get; set; } = false;

    // Компрессор
    public bool CompressorEnabled { get; set; } = false;
    public bool CompressorAdvancedMode { get; set; } = false;
    // Дефолтный режим
    public float BassBoostGain { get; set; } = 0f;
    public float TrebleBoostGain { get; set; } = 0f;
    public float PunchAmount { get; set; } = 0f;
    // Расширенный режим
    public float CompThreshold { get; set; } = -12f;
    public float CompRatio { get; set; } = 4f;
    public float CompAttack { get; set; } = 20f;
    public float CompRelease { get; set; } = 250f;
    public float CompMakeup { get; set; } = 0f;

    // Лимитер
    public bool LimiterEnabled { get; set; } = false;
    public float LimiterCeiling { get; set; } = -0.5f;
    public float LimiterRelease { get; set; } = 50f;

    // Реверберация
    public bool ReverbEnabled { get; set; } = false;
    public float ReverbRoomSize { get; set; } = 0.5f;
    public float ReverbDamping { get; set; } = 0.5f;
    public float ReverbWet { get; set; } = 0.25f;
    public float ReverbDry { get; set; } = 0.75f;

    // 8D Audio
    public bool EightDEnabled { get; set; } = false;
    public float EightDSpeedHz { get; set; } = 0.15f;
    public float EightDAmount { get; set; } = 0.85f;

    // Выравнивание громкости (Loudness Normalization)
    public bool LoudnessNormEnabled { get; set; } = false;

    public AudioEqualizer()
    {
        InitializeDefaultBands();
    }

    private void InitializeDefaultBands()
    {
        Bands.Add(new EqualizerBand("32Hz", 32f, 22f, 0f));
        Bands.Add(new EqualizerBand("64Hz", 64f, 44f, 0f));
        Bands.Add(new EqualizerBand("125Hz", 125f, 88f, 0f));
        Bands.Add(new EqualizerBand("250Hz", 250f, 175f, 0f));
        Bands.Add(new EqualizerBand("500Hz", 500f, 350f, 0f));
        Bands.Add(new EqualizerBand("1kHz", 1000f, 700f, 0f));
        Bands.Add(new EqualizerBand("2kHz", 2000f, 1400f, 0f));
        Bands.Add(new EqualizerBand("4kHz", 4000f, 2800f, 0f));
        Bands.Add(new EqualizerBand("8kHz", 8000f, 5600f, 0f));
        Bands.Add(new EqualizerBand("16kHz", 16000f, 10000f, 0f));
    }

    public void SetBandGain(string name, float gain)
    {
        var band = Bands.Find(b => b.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (band != null)
        {
            band.Gain = Math.Clamp(gain, -15f, 15f);
        }
    }

    public void ResetAllBands()
    {
        Preamp = 0f;
        foreach (var band in Bands)
        {
            band.Gain = band.DefaultGain;
        }
    }

    public string GetFFmpegFilterString()
    {
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        List<string> activeFilters = new List<string>();

        // 1. Эквалайзер и преамп
        if (IsEnabled)
        {
            if (Math.Abs(Preamp) > 0.05f)
            {
                activeFilters.Add($"volume={Preamp.ToString("0.0", ci)}dB");
            }

            foreach (var band in Bands)
            {
                if (Math.Abs(band.Gain) > 0.01f)
                {
                    activeFilters.Add($"equalizer={band.ToString()}");
                }
            }
        }

        // 2. Тональность (Pitch) и скорость (Speed) через FFmpeg
        if (LinkSpeedAndPitch)
        {
            // Режим винила/ленты: изменение скорости меняет и тональность
            if (Math.Abs(PlaybackSpeed - 1.0f) > 0.005f)
            {
                double speedRatio = PlaybackSpeed;
                activeFilters.Add($"asetrate=44100*{speedRatio.ToString("0.####", ci)}");
                activeFilters.Add("aresample=44100");
            }
        }
        else
        {
            // Независимые скорость и тон
            double speedRatio = PlaybackSpeed;
            double pitchRatio = Math.Pow(2.0, PitchSemitones / 12.0);

            bool hasPitchChange = Math.Abs(PitchSemitones) > 0.05f;
            bool hasSpeedChange = Math.Abs(speedRatio - 1.0) > 0.005;

            if (hasPitchChange)
            {
                // Сдвиг тональности: asetrate меняет частоту сэмплов, aresample восстанавливает до 44100
                activeFilters.Add($"asetrate=44100*{pitchRatio.ToString("0.####", ci)}");
                activeFilters.Add("aresample=44100");

                // Для сохранения независимой скорости tempo = speedRatio / pitchRatio
                double tempoRatio = speedRatio / pitchRatio;
                if (Math.Abs(tempoRatio - 1.0) > 0.005)
                {
                    if (tempoRatio < 0.5)
                    {
                        activeFilters.Add("atempo=0.5");
                        double rem = tempoRatio / 0.5;
                        activeFilters.Add($"atempo={rem.ToString("0.####", ci)}");
                    }
                    else if (tempoRatio > 2.0)
                    {
                        activeFilters.Add("atempo=2.0");
                        double rem = tempoRatio / 2.0;
                        activeFilters.Add($"atempo={rem.ToString("0.####", ci)}");
                    }
                    else
                    {
                        activeFilters.Add($"atempo={tempoRatio.ToString("0.####", ci)}");
                    }
                }
            }
            else if (hasSpeedChange)
            {
                // Только изменение скорости без изменения тональности (atempo)
                if (speedRatio < 0.5)
                {
                    activeFilters.Add("atempo=0.5");
                    double rem = speedRatio / 0.5;
                    activeFilters.Add($"atempo={rem.ToString("0.####", ci)}");
                }
                else if (speedRatio > 2.0)
                {
                    activeFilters.Add("atempo=2.0");
                    double rem = speedRatio / 2.0;
                    activeFilters.Add($"atempo={rem.ToString("0.####", ci)}");
                }
                else
                {
                    activeFilters.Add($"atempo={speedRatio.ToString("0.####", ci)}");
                }
            }
        }

        // 3. Компрессор
        if (CompressorEnabled)
        {
            if (CompressorAdvancedMode)
            {
                activeFilters.Add($"acompressor=threshold={CompThreshold.ToString("0.0", ci)}dB:ratio={CompRatio.ToString("0.0", ci)}:attack={CompAttack.ToString("0", ci)}:release={CompRelease.ToString("0", ci)}:makeup={CompMakeup.ToString("0.0", ci)}dB");
            }
            else
            {
                if (BassBoostGain > 0.05f)
                {
                    activeFilters.Add($"bass=g={BassBoostGain.ToString("0.0", ci)}:f=100");
                }
                if (TrebleBoostGain > 0.05f)
                {
                    activeFilters.Add($"treble=g={TrebleBoostGain.ToString("0.0", ci)}:f=8000");
                }
                if (PunchAmount > 0.5f)
                {
                    float punchRatio = 1.5f + (PunchAmount / 100f) * 3.5f;
                    float punchMakeup = (PunchAmount / 100f) * 3.5f;
                    activeFilters.Add($"acompressor=threshold=-16dB:ratio={punchRatio.ToString("0.0", ci)}:attack=15:release=120:makeup={punchMakeup.ToString("0.0", ci)}dB");
                }
            }
        }

        // 4. Реверберация (Reverb на базе встроенного FFmpeg aecho с многоточечными отражениями)
        if (ReverbEnabled)
        {
            double roomSize = Math.Clamp((double)ReverbRoomSize, 0.05, 1.0);
            double damping = Math.Clamp((double)ReverbDamping, 0.0, 1.0);
            double wet = Math.Clamp((double)ReverbWet, 0.05, 1.0);

            // Базовые интервалы задержек (размер помещения): от 30мс (маленькая комната) до 90мс (большой зал)
            double baseDelay = 30.0 + roomSize * 60.0;
            int d1 = (int)Math.Round(baseDelay);
            int d2 = (int)Math.Round(baseDelay * 1.8);
            int d3 = (int)Math.Round(baseDelay * 2.8);
            int d4 = (int)Math.Round(baseDelay * 4.2);
            int d5 = (int)Math.Round(baseDelay * 6.0);

            // Damping регулирует скорость затухания хвоста (decay): чем выше демпфирование, тем быстрее затухает звук
            double decayBase = Math.Clamp(0.70 - damping * 0.40, 0.20, 0.70);
            double c1 = decayBase;
            double c2 = decayBase * 0.78;
            double c3 = decayBase * 0.58;
            double c4 = decayBase * 0.40;
            double c5 = decayBase * 0.25;

            // in_gain (сухой сигнал) и out_gain (обработанный сигнал)
            double inGain = Math.Clamp(1.0 - (wet * 0.35), 0.60, 1.0);
            double outGain = Math.Clamp(0.25 + (wet * 0.65), 0.20, 0.95);

            string delays = $"{d1}|{d2}|{d3}|{d4}|{d5}";
            string decays = $"{c1.ToString("0.##", ci)}|{c2.ToString("0.##", ci)}|{c3.ToString("0.##", ci)}|{c4.ToString("0.##", ci)}|{c5.ToString("0.##", ci)}";

            activeFilters.Add($"aecho={inGain.ToString("0.##", ci)}:{outGain.ToString("0.##", ci)}:{delays}:{decays}");
        }

        // 4.5. 8D Audio (пространственное вращение панорамы)
        if (EightDEnabled)
        {
            double hz = Math.Clamp((double)EightDSpeedHz, 0.05, 0.60);
            double amount = Math.Clamp((double)EightDAmount, 0.10, 1.0);
            activeFilters.Add($"apulsator=mode=sine:hz={hz.ToString("0.###", ci)}:amount={amount.ToString("0.##", ci)}");
        }

        // 4.8. Выравнивание громкости (Loudness Normalization)
        if (LoudnessNormEnabled)
        {
            activeFilters.Add("dynaudnorm=f=150:g=15:p=0.92:m=10.0:s=5.0");
        }

        // 5. Лимитер (в конце цепи для защиты от перегрузки)
        if (LimiterEnabled)
        {
            activeFilters.Add($"alimiter=limit={LimiterCeiling.ToString("0.0", ci)}dB:release={LimiterRelease.ToString("0", ci)}");
        }

        return activeFilters.Count > 0
            ? string.Join(",", activeFilters)
            : string.Empty;
    }

    public void ApplyPreset(string presetName)
    {
        ResetAllBands();
    }
}

public abstract class MediaSourceBase : ITrackMediaSource
{
    private static readonly Semaphore FFmpegSemaphore = new(1, 1, "MusicX_FFmpegSemaphore");

    protected static MediaOptions GetMediaOptions()
    {
        var settings = FfmpegSettingsManager.GetSettingsDictionary();
        
        var mediaOptions = new MediaOptions
        {
            StreamsToLoad = MediaMode.Audio,
            AudioSampleFormat = SampleFormat.SignedWord,
            DemuxerOptions =
            {
                FlagDiscardCorrupt = false,
                FlagEnableFastSeek = true,
                FlagNoBuffer = true,
                SeekToAny = true,
                PrivateOptions = new System.Collections.Generic.Dictionary<string, string>()
            }
        };

        // Применяем настройки из базы данных (только приватные опции демуксера)
        foreach (var setting in settings)
        {
            mediaOptions.DemuxerOptions.PrivateOptions[setting.Key] = setting.Value;
        }

        // Убеждаемся, что все стандартные настройки присутствуют
        EnsureDefaultSettings(mediaOptions.DemuxerOptions.PrivateOptions);

        return mediaOptions;
    }

    private static void EnsureDefaultSettings(System.Collections.Generic.Dictionary<string, string> privateOptions)
    {
        // Добавляем стандартные значения, если они отсутствуют
        var defaultSettings = FfmpegSettingsManager.DefaultSettings;
        foreach (var defaultSetting in defaultSettings)
        {
            if (!privateOptions.ContainsKey(defaultSetting.Key))
            {
                privateOptions[defaultSetting.Key] = defaultSetting.Value;
            }
        }
    }

    public abstract Task<bool> OpenWithMediaPlayerAsync(MediaPlayer player, Audio track, CancellationToken cancellationToken = default, AudioEqualizer equalizer = null);

    protected static MediaPlaybackItem CreateMediaPlaybackItem(MediaFile file)
    {
        System.Diagnostics.Debug.WriteLine("[FFMedia] CreateMediaPlaybackItem started");
        var streamingSource = CreateFFMediaStreamSource(file);
        var mediaPlaybackItem = new MediaPlaybackItem(MediaSource.CreateFromMediaStreamSource(streamingSource));
        System.Diagnostics.Debug.WriteLine("[FFMedia] CreateMediaPlaybackItem completed");
        return mediaPlaybackItem;
    }

    public static MediaStreamSource CreateFFMediaStreamSource(string url)
    {
        return CreateFFMediaStreamSource(MediaFile.Open(url));
    }

    public static MediaStreamSource CreateFFMediaStreamSource(MediaFile file, MediaPlayer? player = null)
    {
        if (file == null)
        {
            Debug.WriteLine("[FFMedia] MediaFile.Open вернул null.");
            throw new ArgumentNullException(nameof(file), "MediaFile.Open вернул null.");
        }

        var properties =
            AudioEncodingProperties.CreatePcm((uint)file.Audio.Info.SampleRate, (uint)file.Audio.Info.NumChannels, 16);

        var streamingSource = new MediaStreamSource(new AudioStreamDescriptor(properties))
        {
            CanSeek = true,
            IsLive = false,
            Duration = file.Audio.Info.Duration
            // BufferTime свойство не поддерживается в этой версии MediaStreamSource
        };

        var position = TimeSpan.Zero;
        var isBuffering = false;
        var lastSampleTime = DateTime.Now;
        var bufferThreshold = TimeSpan.FromSeconds(0.5);
        var consecutiveErrors = 0;
        var maxConsecutiveErrors = 3;

        streamingSource.Starting += (_, args) =>
        {
            try
            {
                position = args.Request.StartPosition == TimeSpan.Zero
                    ? file.Info.StartTime
                    : args.Request.StartPosition.GetValueOrDefault();

                Debug.WriteLine($"[FFMedia] Starting playback at position: {position}");

                args.Request.SetActualStartPosition(position);
                consecutiveErrors = 0;

                FFmpegSemaphore.WaitOne(TimeSpan.FromSeconds(10));
                try
                {
                    file.Audio.GetFrame(position);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[FFMedia] Error in Starting event: {ex.Message}");
                }
                finally
                {
                    FFmpegSemaphore.Release();
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[FFMedia] Starting event error: {ex.Message}");
            }
        };

        streamingSource.Closed += (_, _) =>
        {
            Debug.WriteLine("[FFMedia] MediaStreamSource closed, disposing file");
            FFmpegSemaphore.WaitOne(TimeSpan.FromSeconds(10));
            try
            {
                if (!file.IsDisposed)
                {
                    file.Dispose();
                    Debug.WriteLine("[FFMedia] File disposed successfully");
                }
                else
                {
                    Debug.WriteLine("[FFMedia] File was already disposed");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[FFMedia] Error disposing file: {ex.Message}");
            }
            finally
            {
                FFmpegSemaphore.Release();
            }
        };

        streamingSource.SampleRequested += (_, args) =>
        {
            if (!FFmpegSemaphore.WaitOne(TimeSpan.FromSeconds(5)))
            {
                Debug.WriteLine("[FFMedia] Timeout waiting for FFmpeg semaphore");
                args.Request.Sample = null;
                return;
            }

            try
            {
                if (file.IsDisposed)
                {
                    Debug.WriteLine("[FFMedia] File is disposed, cannot get sample");
                    args.Request.Sample = null;
                    return;
                }

                var array = ProcessSample();
                if (array != null && array.Length > 0)
                {
                    var sample = MediaStreamSample.CreateFromBuffer(array.AsBuffer(), position);
                    var sampleDuration = CalculateSampleDuration(array.Length, properties);
                    sample.Duration = sampleDuration;

                    args.Request.Sample = sample;

                    lastSampleTime = DateTime.Now;
                    isBuffering = false;
                    consecutiveErrors = 0;

                    // Если был на паузе из-за буферизации — продолжаем воспроизведение
                    if (player?.PlaybackSession?.PlaybackState == MediaPlaybackState.Paused)
                    {
                        Debug.WriteLine("[FFMedia] Resuming playback after buffering");
                        player.Play();
                    }
                }
                else
                {
                    // Нет данных
                    args.Request.Sample = null;
                    consecutiveErrors++;

                    // Проверяем, не зависли ли мы в буферизации
                    if (DateTime.Now - lastSampleTime > bufferThreshold && !isBuffering)
                    {
                        isBuffering = true;
                        Debug.WriteLine($"[FFMedia] Buffering detected at position: {position}, consecutive errors: {consecutiveErrors}");

                        // Если слишком много ошибок подряд, пытаемся восстановиться
                        if (consecutiveErrors >= maxConsecutiveErrors)
                        {
                            Debug.WriteLine($"[FFMedia] Attempting recovery after {consecutiveErrors} consecutive errors");
                            TryRecoverFromBuffering(player, file, ref position);
                            consecutiveErrors = 0;
                        }
                    }

                    // Ставим на паузу, если проигрыватель все еще играет
                    if (player?.PlaybackSession?.PlaybackState == MediaPlaybackState.Playing)
                    {
                        Debug.WriteLine("[FFMedia] Pausing playback due to buffering");
                        player.Pause();
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[FFMedia] Error in SampleRequested: {ex.Message}");
                args.Request.Sample = null;
                consecutiveErrors++;
            }
            finally
            {
                FFmpegSemaphore.Release();
            }
        };

        byte[]? ProcessSample()
        {
            AudioData frame;
            int retryCount = 0;
            const int maxRetries = 8;

            while (retryCount < maxRetries)
            {
                try
                {
                    if (!file.Audio.TryGetNextFrame(out frame))
                    {
                        // Проверяем, не достигли ли мы конца потока
                        if (file.Audio.Position >= file.Audio.Info.Duration - TimeSpan.FromMilliseconds(500))
                        {
                            Debug.WriteLine("[FFMedia] End of stream reached");
                            return null;
                        }

                        // Пробуем снова с небольшой задержкой
                        retryCount++;
                        if (retryCount < maxRetries)
                        {
                            Debug.WriteLine($"[FFMedia] No frame available, retry {retryCount}/{maxRetries}");
                            Thread.Sleep(50 * retryCount);
                            continue;
                        }

                        Debug.WriteLine("[FFMedia] Could not get frame after retries");
                        return null;
                    }

                    position = file.Audio.Position;

                    // Успешно получили кадр
                    var blockSize = frame.NumSamples * Unsafe.SizeOf<short>();
                    var array = new byte[frame.NumChannels * blockSize];

                    frame.GetChannelData<short>(0).CopyTo(MemoryMarshal.Cast<byte, short>(array));

                    frame.Dispose();

                    return array;
                }
                catch (EndOfStreamException)
                {
                    Debug.WriteLine("[FFMedia] End of stream exception");
                    return null;
                }
                catch (FFmpegException ex) when (ex.ErrorCode == -541478725) // AVERROR_EOF
                {
                    Debug.WriteLine("[FFMedia] FFmpeg EOF error");
                    return null;
                }
                catch (FFmpegException ex) when (ex.ErrorCode == -1094995529) // AVERROR(EAGAIN)
                {
                    retryCount++;
                    Debug.WriteLine($"[FFMedia] Resource temporarily unavailable, retry {retryCount}/{maxRetries}");
                    if (retryCount >= maxRetries)
                    {
                        Debug.WriteLine("[FFMedia] Max retries reached for EAGAIN");
                        return null;
                    }
                    Thread.Sleep(100 * retryCount);
                    continue;
                }
                catch (Exception ex)
                {
                    retryCount++;
                    Debug.WriteLine($"[FFMedia] Error getting frame (retry {retryCount}/{maxRetries}): {ex.Message}");
                    if (retryCount >= maxRetries)
                    {
                        Debug.WriteLine("[FFMedia] Max retries reached");
                        return null;
                    }

                    Thread.Sleep(Math.Min(1000, 150 * retryCount));
                }
            }

            return null;
        }

        return streamingSource;
    }

    private static TimeSpan CalculateSampleDuration(int bufferSize, AudioEncodingProperties properties)
    {
        try
        {
            var bytesPerSecond = properties.Bitrate / 8;
            if (bytesPerSecond > 0)
            {
                var durationSeconds = bufferSize / (double)bytesPerSecond;
                return TimeSpan.FromSeconds(durationSeconds);
            }
        }
        catch
        {
        }

        return TimeSpan.FromSeconds(0.1);
    }

    private static void TryRecoverFromBuffering(MediaPlayer? player, MediaFile file, ref TimeSpan position)
    {
        if (player == null || file == null || file.IsDisposed)
            return;

        Debug.WriteLine($"[FFMedia] Attempting recovery at position: {position}");

        try
        {
            // Пытаемся сделать seek для сброса состояния декодера
            FFmpegSemaphore.WaitOne(TimeSpan.FromSeconds(5));

            try
            {
                // Сохраняем текущую позицию
                var currentPosition = position;

                // Пытаемся получить кадр с текущей позиции
                var testFrame = file.Audio.GetFrame(currentPosition);
                testFrame.Dispose();

                Debug.WriteLine($"[FFMedia] Recovery successful with direct frame get");

                Thread.Sleep(100);
            }
            catch (Exception seekEx)
            {
                Debug.WriteLine($"[FFMedia] Direct frame get failed: {seekEx.Message}");

                // Если прямой seek не сработал, попробуем получить следующий кадр
                if (file.Audio.TryGetNextFrame(out var nextFrame))
                {
                    nextFrame.Dispose();
                    Debug.WriteLine("[FFMedia] Recovery with TryGetNextFrame successful");
                }
                else
                {
                    Debug.WriteLine("[FFMedia] Could not get next frame for recovery");
                }
            }
            finally
            {
                FFmpegSemaphore.Release();
            }

            // Даем время на восстановление сети
            Thread.Sleep(200);

            // Возобновляем воспроизведение если возможно
            if (player.PlaybackSession.PlaybackState != MediaPlaybackState.Playing)
            {
                player.Play();
                Debug.WriteLine("[FFMedia] Playback resumed after recovery attempt");
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[FFMedia] Recovery error: {ex.Message}");
        }
    }

    public static Task<FFmpegInteropX.FFmpegMediaSource> CreateWinRtMediaSource(Audio data, IReadOnlyDictionary<string, string>? customOptions = null, CancellationToken cancellationToken = default)
    {
        return CreateWinRtMediaSource(data.Url.ToString(), customOptions, cancellationToken);
    }

    public static Task<FFmpegInteropX.FFmpegMediaSource> CreateWinRtMediaSource(string uriString, IReadOnlyDictionary<string, string>? customOptions = null, CancellationToken cancellationToken = default)
    {
        var mediaOptions = GetMediaOptions();
        var options = new PropertySet();

        foreach (var option in mediaOptions.DemuxerOptions.PrivateOptions)
        {
            if (option.Key != null && option.Value != null)
                options.Add(option.Key, option.Value);
        }

        if (!mediaOptions.DemuxerOptions.FlagDiscardCorrupt)
            options.Add("err_detect", "ignore_err");


        if (customOptions != null)
            foreach (var (key, value) in customOptions)
                if (key != null && value != null)
                    options[key] = value;


        return FFmpegInteropX.FFmpegMediaSource.CreateFromUriAsync(uriString, new()
        {
            FFmpegOptions = options,
            General =
            {
                ReadAheadBufferEnabled = true,
                SkipErrors = uint.MaxValue,
                KeepMetadataOnMediaSourceClosed = false
                // BufferTime не поддерживается в GeneralConfig
            }
        }).AsTask(cancellationToken);
    }

    protected static void RegisterSourceObjectReference(MediaPlayer player, IWinRTObject rtObject)
    {
        Debug.WriteLine("[FFMedia] Registering source object reference");
        GC.SuppressFinalize(rtObject.NativeObject);

        player.SourceChanged += PlayerOnSourceChanged;

        void PlayerOnSourceChanged(MediaPlayer sender, object args)
        {
            Debug.WriteLine("[FFMedia] Player source changed, disposing rtObject");
            player.SourceChanged -= PlayerOnSourceChanged;

            if (rtObject is IDisposable disposable)
            {
                disposable.Dispose();
                Debug.WriteLine("[FFMedia] rtObject disposed successfully");
            }
            else
            {
                GC.ReRegisterForFinalize(rtObject);
                Debug.WriteLine("[FFMedia] rtObject re-registered for finalization");
            }
        }
    }
}