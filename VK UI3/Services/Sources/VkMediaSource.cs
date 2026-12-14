using FFMediaToolkit.Audio;
using FFMediaToolkit.Decoding;
using MusicX.Shared.Player;
using NLog;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TagLib.Mpeg;
using VK_UI3;
using VkNet.Model.Attachments;
using Windows.Media;
using Windows.Media.Playback;
using Windows.Storage.Streams;

namespace MusicX.Services.Player.Sources;

public class VkMediaSource : MediaSourceBase
{
    private readonly Logger _logger;

    public VkMediaSource(Logger logger)
    {
        _logger = logger;
    }
    private List<string> GetCandidateUrls(Audio track)
    {
        var urls = new List<string>();

        try
        {
            if (VK_UI3.Services.TrackCacheManager.IsTrackCached(track.OwnerId, track.Id))
            {
                string cachedPath = VK_UI3.Services.TrackCacheManager.GetCachedTrackPathAsync(track.OwnerId, track.Id).GetAwaiter().GetResult();
                if (!string.IsNullOrEmpty(cachedPath) && System.IO.File.Exists(cachedPath))
                {
                    urls.Add(cachedPath);
                }
            }
        }
        catch { }

        if (VkNet.Model.Attachments.Audio.PreferFlac && track.HasFlac)
        {
            if (track.FlacStream?.Url != null)
                urls.Add(track.FlacStream.Url.ToString());
            if (track.FlacStream?.FallbackUrl != null)
                urls.Add(track.FlacStream.FallbackUrl.ToString());
        }

        if (track.Url != null)
            urls.Add(track.Url.ToString());

        if (track.Mp3Stream?.Url != null)
            urls.Add(track.Mp3Stream.Url.ToString());
        if (track.Mp3Stream?.FallbackUrl != null)
            urls.Add(track.Mp3Stream.FallbackUrl.ToString());

        if (track.RawUrl != null)
            urls.Add(track.RawUrl.ToString());

        if (track.AacStream?.Url != null)
            urls.Add(track.AacStream.Url.ToString());

        return urls
            .Where(u => !string.IsNullOrWhiteSpace(u) &&
                        !u.Contains("audio_api_unavailable", StringComparison.OrdinalIgnoreCase))
            .Distinct()
            .ToList();
    }

    private static void TryApplyThumbnail(Audio track, MediaPlaybackItem playbackItem)
    {
        if (playbackItem == null || track == null) return;

        try
        {
            MediaItemDisplayProperties props = playbackItem.GetDisplayProperties();
            props.Type = Windows.Media.MediaPlaybackType.Music;
            props.MusicProperties.Title = track.Title ?? "";
            props.MusicProperties.AlbumArtist = track.Artist ?? "";

            var thumb = track.Album?.Thumb ?? track.Thumb;
            string? thumbUrl = thumb?.Photo600
                ?? thumb?.Photo270
                ?? thumb?.Photo300
                ?? thumb?.Photo135
                ?? thumb?.Photo68
                ?? thumb?.Photo34;

            if (!string.IsNullOrWhiteSpace(thumbUrl) && Uri.TryCreate(thumbUrl, UriKind.Absolute, out var uri))
            {
                props.Thumbnail = RandomAccessStreamReference.CreateFromUri(uri);
            }
            else
            {
                props.Thumbnail = null;
            }

            playbackItem.ApplyDisplayProperties(props);
        }
        catch { }
    }

    public override async Task<bool> OpenWithMediaPlayerAsync(MediaPlayer player, Audio track,
        CancellationToken cancellationToken = default, AudioEqualizer equalizer = null)
    {
        var candidateUrls = GetCandidateUrls(track);
        if (candidateUrls.Count == 0) return false;

        foreach (var url in candidateUrls)
        {
            if (cancellationToken.IsCancellationRequested) return false;

            try
            {
                using var urlTimeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                urlTimeoutCts.CancelAfter(TimeSpan.FromSeconds(12));
                var urlToken = urlTimeoutCts.Token;

                System.Diagnostics.Debug.WriteLine($"[VkMediaSource] Trying playback url: {url}");
                var rtMediaSource = await CreateWinRtMediaSource(url, cancellationToken: urlToken);

                var eq = "";
                if (equalizer != null)
                {
                    string filterString = equalizer.GetFFmpegFilterString();
                    if (!string.IsNullOrEmpty(filterString))
                    {
                        eq = $"{filterString}";
                    }
                }

                await rtMediaSource.OpenWithMediaPlayerAsync(player).AsTask(urlToken);

                try
                {
                    int kbps = 0;
                    int hz = 0;
                    var playbackItemTmp = player.Source as MediaPlaybackItem;
                    var audioProps = playbackItemTmp?.AudioTracks?.FirstOrDefault()?.GetEncodingProperties();
                    if (audioProps != null)
                    {
                        if (audioProps.SampleRate > 0) hz = (int)audioProps.SampleRate;
                        int rawKbps = audioProps.Bitrate > 0 ? (int)Math.Round(audioProps.Bitrate / 1000.0) : 0;
                        bool isDecodedPcm = !track.HasFlac && !url.Contains("flac", StringComparison.OrdinalIgnoreCase) && rawKbps > 400;
                        if (!isDecodedPcm && rawKbps > 0)
                            kbps = rawKbps;
                    }
                    VK_UI3.Services.AudioTrackInfoService.RecordPlaybackStream(track, url, kbps, hz, "Playback");
                }
                catch { }

                TryApplyThumbnail(track, player.Source as MediaPlaybackItem);

                RegisterSourceObjectReference(player, rtMediaSource);

                if (equalizer == null)
                {
                    System.Diagnostics.Debug.WriteLine("[FFMedia] Equalizer is null, clearing audio filters");
                    rtMediaSource.ClearFFmpegAudioFilters();
                }
                else
                {
                    string filterString = equalizer.GetFFmpegFilterString();
                    System.Diagnostics.Debug.WriteLine($"[FFMedia] Equalizer filter string: '{filterString}'");
                    if (!string.IsNullOrEmpty(filterString))
                    {
                        System.Diagnostics.Debug.WriteLine($"[FFMedia] Setting audio filters: {filterString}");
                        try
                        {
                            rtMediaSource.SetFFmpegAudioFilters(filterString, rtMediaSource.AudioStreams.First());
                        }
                        catch (Exception fEx)
                        {
                            System.Diagnostics.Debug.WriteLine($"[FFMedia] SetFFmpegAudioFilters failed: {fEx}");
                        }
                    }
                    else
                    {
                        System.Diagnostics.Debug.WriteLine("[FFMedia] Filter string empty, clearing audio filters");
                        rtMediaSource.ClearFFmpegAudioFilters();
                    }
                }

                return true;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException tex)
            {
                _logger.Warn(tex, $"Timed out opening winrt decoder for url: {url}");
            }
            catch (Exception e)
            {
                _logger.Warn(e, $"Failed to use winrt decoder for url: {url}");

                try
                {
                    var baseMediaOptions = GetMediaOptions();
                    var mediaOptions = new MediaOptions
                    {
                        StreamsToLoad = baseMediaOptions.StreamsToLoad,
                        AudioSampleFormat = baseMediaOptions.AudioSampleFormat,
                    };

                    mediaOptions.DemuxerOptions.FlagDiscardCorrupt = baseMediaOptions.DemuxerOptions.FlagDiscardCorrupt;
                    mediaOptions.DemuxerOptions.FlagEnableFastSeek = baseMediaOptions.DemuxerOptions.FlagEnableFastSeek;
                    mediaOptions.DemuxerOptions.SeekToAny = baseMediaOptions.DemuxerOptions.SeekToAny;
                    mediaOptions.DemuxerOptions.PrivateOptions = new Dictionary<string, string>(baseMediaOptions.DemuxerOptions.PrivateOptions);

                    if (equalizer != null)
                    {
                        string filterString = equalizer.GetFFmpegFilterString();
                        if (!string.IsNullOrEmpty(filterString))
                        {
                            mediaOptions.EqualizerArgs = $"{filterString}";
                        }
                    }

                    var playbackItem = await Task.Run(() =>
                    {
                        using var file = MediaFile.Open(url, mediaOptions);
                        return CreateMediaPlaybackItem(file);
                    }, cancellationToken);

                    TryApplyThumbnail(track, playbackItem);

                    player.Source = playbackItem;
                    return true;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception fallbackEx)
                {
                    _logger.Warn(fallbackEx, $"Fallback FFmpeg decoder failed for url: {url}");
                    // Пробуем следующий URL из candidateUrls
                }
            }
        }

        _logger.Error("All candidate urls failed for vk media source");
        return false;
    }
}