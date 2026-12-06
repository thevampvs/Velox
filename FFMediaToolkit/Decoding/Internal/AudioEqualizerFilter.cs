using System;
using FFMediaToolkit.Helpers;
using FFmpeg.AutoGen;
using System.Runtime.InteropServices;

namespace FFMediaToolkit.Decoding.Internal
{
    internal unsafe class AudioEqualizerFilter : IDisposable
    {
        private AVFilterGraph* filterGraph;
        private AVFilterContext* buffersrcCtx;
        private AVFilterContext* buffersinkCtx;

        public AudioEqualizerFilter(AVCodecContext* codecCtx, string eqArgs)
        {
            filterGraph = ffmpeg.avfilter_graph_alloc();

            string sampleFmtName = ffmpeg.av_get_sample_fmt_name(codecCtx->sample_fmt) ?? "fltp";

            byte[] layoutBuffer = new byte[64];
            string channelLayoutStr;
            fixed (byte* layoutPtr = layoutBuffer)
            {
                ffmpeg.av_channel_layout_describe(&codecCtx->ch_layout, layoutPtr, (ulong)layoutBuffer.Length);
                channelLayoutStr = Marshal.PtrToStringAnsi((IntPtr)layoutPtr);
            }

            string abufferArgs = $"sample_rate={codecCtx->sample_rate}:sample_fmt={sampleFmtName}:channels={codecCtx->ch_layout.nb_channels}:channel_layout={channelLayoutStr}";
            AVFilter* abuffer = ffmpeg.avfilter_get_by_name("abuffer");
            if (abuffer == null)
                throw new Exception("FFmpeg: Фильтр 'abuffer' не найден!");
            fixed (AVFilterContext** pBuffersrcCtx = &buffersrcCtx)
            {
                int abufRes = ffmpeg.avfilter_graph_create_filter(pBuffersrcCtx, abuffer, "in", abufferArgs, null, filterGraph);
                System.Diagnostics.Debug.WriteLine($"[FFMedia] abufferArgs: {abufferArgs}, abufRes={abufRes}, ctx==null? {(*pBuffersrcCtx == null)}");
                if (abufRes < 0 || *pBuffersrcCtx == null)
                    throw new Exception($"Не удалось создать фильтр abuffer. Код ошибки: {abufRes}, строка: {abufferArgs}");
            }

            AVFilter* abuffersink = ffmpeg.avfilter_get_by_name("abuffersink");
            if (abuffersink == null)
                throw new Exception("FFmpeg: Фильтр 'abuffersink' не найден!");
            fixed (AVFilterContext** pBuffersinkCtx = &buffersinkCtx)
            {
                int absinkRes = ffmpeg.avfilter_graph_create_filter(pBuffersinkCtx, abuffersink, "out", null, null, filterGraph);
                System.Diagnostics.Debug.WriteLine($"[FFMedia] abuffersink, absinkRes={absinkRes}, ctx==null? {(*pBuffersinkCtx == null)}");
                if (absinkRes < 0 || *pBuffersinkCtx == null)
                    throw new Exception($"Не удалось создать фильтр abuffersink. Код ошибки: {absinkRes}");
            }

            // Разбиваем eqArgs на отдельные фильтры (поддерживаются любые валидные фильтры FFmpeg: volume, equalizer, bass, treble, acompressor, alimiter, freeverb и т.д.)
            var filterTokens = eqArgs.Split(',', StringSplitOptions.RemoveEmptyEntries);
            AVFilterContext* prevCtx = buffersrcCtx;
            int filterIdx = 0;

            foreach (var token in filterTokens)
            {
                var trimmed = token.Trim();
                if (string.IsNullOrEmpty(trimmed)) continue;

                int eqIndex = trimmed.IndexOf('=');
                string filterName = eqIndex > 0 ? trimmed.Substring(0, eqIndex).Trim() : trimmed;
                string filterArgs = eqIndex > 0 ? trimmed.Substring(eqIndex + 1).Trim() : null;

                AVFilter* filter = ffmpeg.avfilter_get_by_name(filterName);
                if (filter != null)
                {
                    AVFilterContext* ctx = null;
                    int res = ffmpeg.avfilter_graph_create_filter(&ctx, filter, $"{filterName}{filterIdx++}", filterArgs, null, filterGraph);
                    if (res >= 0 && ctx != null)
                    {
                        int link = ffmpeg.avfilter_link(prevCtx, 0, ctx, 0);
                        if (link >= 0)
                        {
                            prevCtx = ctx;
                        }
                    }
                    else
                    {
                        System.Diagnostics.Debug.WriteLine($"[FFMedia] Filter {filterName} creation failed with code {res}");
                    }
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine($"[FFMedia] Filter '{filterName}' not found in FFmpeg build");
                }
            }

            int finalLink = ffmpeg.avfilter_link(prevCtx, 0, buffersinkCtx, 0);
            if (finalLink < 0)
                throw new Exception($"Ошибка линковки фильтров к buffersink. Код: {finalLink}");

            int graphRes = ffmpeg.avfilter_graph_config(filterGraph, null);
            if (graphRes < 0)
                throw new Exception($"Ошибка конфигурации графа фильтров. Код: {graphRes}");
        }

        public void SendFrame(AVFrame* frame)
        {
            ffmpeg.av_buffersrc_add_frame_flags(buffersrcCtx, frame, 0).ThrowIfError("send frame to filter");
        }

        public int ReceiveFrame(AVFrame* frame)
        {
            return ffmpeg.av_buffersink_get_frame(buffersinkCtx, frame);
        }

        public void Dispose()
        {
            if (filterGraph != null)
            {
                AVFilterGraph* graph = filterGraph;
                ffmpeg.avfilter_graph_free(&graph);
                filterGraph = null;
            }
        }
    }
} 