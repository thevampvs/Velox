using Microsoft.UI.Dispatching;
using MusicX.Core.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using VK_UI3.Controllers;
using VK_UI3.Helpers;
using VK_UI3.Services;
using VkNet.Abstractions;
using Windows.Media.Core;

namespace VK_UI3.VKs.IVK
{
    public interface IVKGetTracksMore
    {
        public abstract void GetTracks(int offset);
    }

    public class ErrorLoad : EventArgs
    {
        public Exception exception;

        public ErrorLoad(Exception exception)
        {
            this.exception = exception;
        }
    }

    public abstract class IVKGetAudio
    {
        #region Поля и свойства
        
        /// <summary>
        /// API для работы с ВКонтакте
        /// </summary>
        public IVkApi api;
        
        /// <summary>
        /// Идентификатор
        /// </summary>
        public string id;
        
        /// <summary>
        /// Флаг перемешивания треков
        /// </summary>
        public bool shuffle = false;
        
        /// <summary>
        /// Список выбранных аудиозаписей
        /// </summary>
        private List<ExtendedAudio> selectedAudio = new List<ExtendedAudio>();
        
        /// <summary>
        /// URI фотографии
        /// </summary>
        public Uri photoUri;
        
        /// <summary>
        /// Название
        /// </summary>
        public string name;
        
        /// <summary>
        /// Список индексов для перемешивания
        /// </summary>
        public List<int> shuffleList = new List<int>();

        /// <summary>
        /// Последний полученный напрямую трек (для режима Shuffle)
        /// </summary>
        protected ExtendedAudio _lastDirectTrack = null;
        
        /// <summary>
        /// Коллекция аудиозаписей
        /// </summary>
        public ObservableRangeCollection<ExtendedAudio> listAudio { get; set; } = new ObservableRangeCollection<ExtendedAudio>();
        
        /// <summary>
        /// Очередь диспетчера
        /// </summary>
        public DispatcherQueue DispatcherQueue;
        
        /// <summary>
        /// Событие обновления списка
        /// </summary>
        public EventHandler onListUpdate;
        
        /// <summary>
        /// Событие ошибки загрузки
        /// </summary>
        public EventHandler onErrorLoad;
        
        /// <summary>
        /// Менеджер событий обновления количества треков
        /// </summary>
        public WeakEventManager onCountUpDated = new WeakEventManager();
        
        /// <summary>
        /// Менеджер событий обновления информации
        /// </summary>
        public WeakEventManager onInfoUpdated = new WeakEventManager();
        
        /// <summary>
        /// Менеджер событий обновления названия
        /// </summary>
        public WeakEventManager onNameUpdated = new WeakEventManager();
        
        /// <summary>
        /// Менеджер событий обновления фотографии
        /// </summary>
        public WeakEventManager onPhotoUpdated = new WeakEventManager();
        
        /// <summary>
        /// Количество треков
        /// </summary>
        private long? _countTracks { get; set; } = null;
        public long? countTracks
        {
            get
            {
                if (_countTracks == null) return -1;
                if (_countTracks != -1) return _countTracks;
                else return listAudio.Count;
            }
            set { _countTracks = value; }
        }
        
        /// <summary>
        /// Индекс текущего трека
        /// </summary>
        private long? _currentTrack;
        public long? currentTrack
        {
            get { return _currentTrack; }
            set
            {
                if (!itsAll && value == listAudio.Count() - 1 && _currentTrack != value)
                {
                    Task.Run(() =>
                    {
                        if (countTracks == null)
                            countTracks = getCount();
                        GetTracks();
                    });
                }
                
                _currentTrack = value;
            }
        }
        
        /// <summary>
        /// Следующий идентификатор для загрузки
        /// </summary>
        public string Next;
        
        /// <summary>
        /// Флаг завершения загрузки всех треков
        /// </summary>
        private bool _itsAll = false;
        public bool itsAll
        {
            get
            {
                return _itsAll;
            }
            set { _itsAll = value; }
        }
        
        /// <summary>
        /// Список задач для ожидания завершения загрузки
        /// </summary>
        public List<TaskCompletionSource<bool>> tcs = new();
        
        /// <summary>
        /// Флаг загрузки треков
        /// </summary>
        public bool getLoadedTracks = false;
        
        /// <summary>
        /// Текущая задача загрузки
        /// </summary>
        public Task task = null;
        
        #endregion
        
        #region События
        
        /// <summary>
        /// Делегат события изменения воспроизводимого аудио
        /// </summary>
        public delegate void ChangedPlayAudio(object sender, EventArgs e);
        
        /// <summary>
        /// Событие изменения воспроизводимого аудио
        /// </summary>
        public event ChangedPlayAudio AudioPlayedChangeEvent;
        
        #endregion
        
        #region Конструкторы
        
        /// <summary>
        /// Конструктор с диспетчером
        /// </summary>
        /// <param name="dispatcher">Диспетчер</param>
        public IVKGetAudio(DispatcherQueue dispatcher)
        {
            DispatcherQueue = dispatcher;
        }
        
        /// <summary>
        /// Конструктор с идентификатором раздела
        /// </summary>
        /// <param name="sectionID">Идентификатор раздела</param>
        /// <param name="dispatcher">Диспетчер</param>
        /// <param name="photoLink">Ссылка на фото</param>
        /// <param name="name">Название</param>
        /// <param name="audios">Список аудиозаписей</param>
        /// <param name="next">Следующий идентификатор</param>
        public IVKGetAudio(string sectionID, DispatcherQueue dispatcher, Uri photoLink = null, string name = null, List<MusicX.Core.Models.Audio> audios = null, string next = null)
        {
            api = new VK().getVKAPI();
            id = sectionID;
            photoUri = photoLink ?? getPhoto();
            this.name = name ?? getName();
            Next = next;
            DispatcherQueue = dispatcher;
            
            if (audios != null)
            {
                foreach (var audio in audios)
                {
                    ExtendedAudio extendedAudio = new ExtendedAudio(audio, this);
                    listAudio.Add(extendedAudio);
                }
            }
            else
            {
                GetTracks();
            }
        }
        
        /// <summary>
        /// Конструктор с идентификатором пользователя
        /// </summary>
        /// <param name="id">Идентификатор пользователя</param>
        /// <param name="dispatcher">Диспетчер</param>
        public IVKGetAudio(long id, DispatcherQueue dispatcher)
        {
            api = new VK().getVKAPI();
            this.id = id.ToString();
            
            DispatcherQueue = dispatcher;
            Task.Run(() =>
            {
                try
                {
                    name = getName();
                    onNameUpdated?.RaiseEvent(this, EventArgs.Empty);
                    photoUri = getPhoto();
                    onPhotoUpdated?.RaiseEvent(this, EventArgs.Empty);
                }
                catch (Exception e)
                {
                    // Обработка исключения
                }
                
                try
                {
                    countTracks = getCount();
                    onCountUpDated?.RaiseEvent(this, EventArgs.Empty);
                    GetTracks();
                }
                catch (Exception e)
                {
                    onErrorLoad?.Invoke(this, new ErrorLoad(e));
                }
            });
        }
        
        /// <summary>
        /// Конструктор с блоком
        /// </summary>
        /// <param name="block">Блок</param>
        /// <param name="dispatcher">Диспетчер</param>
        public IVKGetAudio(Block block, DispatcherQueue dispatcher)
        {
            api = new VK().getVKAPI();
            id = block.Id;
            DispatcherQueue = dispatcher;
            photoUri = null;
            name = null;
            if (block.NextFrom == null) itsAll = true;
            Next = block.NextFrom;
            
            if (block.Audios != null)
            {
                foreach (var audio in block.Audios)
                {
                    ExtendedAudio extendedAudio = new ExtendedAudio(audio, this);
                    listAudio.Add(extendedAudio);
                    NotifyOnListUpdate();
                }
            }
            else
            {
                countTracks = getCount();
                GetTracks();
            }
        }
        
        #endregion
        
        #region Методы для работы с треками
        
        /// <summary>
        /// Получает количество треков
        /// </summary>
        /// <returns>Количество треков</returns>
        public abstract long? getCount();
        
        /// <summary>
        /// Получает треки
        /// </summary>
        public abstract void GetTracks();
        
        /// <summary>
        /// Получает один трек напрямую по смещению (для мгновенного воспроизведения при перемешивании)
        /// </summary>
        public virtual Task<ExtendedAudio> GetTrackAtOffsetAsync(long offset)
        {
            return Task.FromResult<ExtendedAudio>(null);
        }

        /// <summary>
        /// Получает трек для воспроизведения асинхронно
        /// </summary>
        /// <param name="tracI">Индекс трека</param>
        /// <param name="prinud">Флаг принудительного получения</param>
        /// <returns>Расширенная аудиозапись</returns>
        public async Task<ExtendedAudio> GetTrackPlayAsync(long tracI, bool prinud = false, bool allowFullLoad = true)
        {
            if (tracI < 0) return null;

            // 1. Если трек уже есть в локальном списке — отдаём моментально (0 мс)
            if (tracI < listAudio.Count)
            {
                return listAudio[(int)tracI];
            }

            // 2. Если этот трек уже был запрошен напрямую (или в кэше прямых запросов)
            if (_directTrackCache.TryGetValue(tracI, out var cachedDirect))
            {
                return cachedDirect;
            }
            if (_lastDirectTrack != null && _lastDirectTrack.NumberInList == tracI)
            {
                return _lastDirectTrack;
            }

            if (!prinud) return null;

            // 3. Быстрый прямой запрос трека по смещению с дедупликацией параллельных запросов
            var taskFetch = _inFlightDirectFetches.GetOrAdd(tracI, idx => FetchDirectTrackInternalAsync(idx));
            var directTrack = await taskFetch;
            if (directTrack != null)
            {
                return directTrack;
            }

            // 4. Fallback: если прямой запрос не поддерживается, догружаем пакетами
            if (!allowFullLoad) return null;

            while (tracI > listAudio.Count - 1)
            {
                int countBefore = listAudio.Count;

                if (task == null)
                {
                    if (this is IVKGetTracksMore ivl)
                    {
                        ivl.GetTracks(int.Min((int)tracI - listAudio.Count + 1, 1000));
                    }
                    else
                    {
                        GetTracks();
                    }
                }

                if (task != null)
                {
                    await task;
                    task = null; // Сбрасываем таску, чтобы следующая итерация смогла подгрузить следующий пак
                }

                // Если подгрузка завершилась, но список не увеличился — значит треков на сервере больше нет
                if (listAudio.Count <= countBefore)
                {
                    break;
                }
            }

            if (tracI >= 0 && tracI < listAudio.Count)
            {
                return listAudio[(int)tracI];
            }

            return null;
        }
        
        /// <summary>
        /// Получает трек для воспроизведения
        /// </summary>
        /// <param name="prinud">Флаг принудительного получения</param>
        /// <returns>Расширенная аудиозапись</returns>
        public async Task<ExtendedAudio> GetTrackPlay(bool prinud = false)
        {
            if (countTracks < currentTrack && countTracks != -1) return null;
            if (currentTrack == null)
                currentTrack = 0;
            
            if (shuffle)
            {
                if (shuffleList.Count == 0 || (countTracks != -1 && shuffleList.Count < countTracks))
                {
                    FillAndShuffleList();
                }

                if (shuffleList.Count == 0) return null;

                if (currentTrack >= shuffleList.Count)
                    currentTrack = 0;

                return await GetTrackPlayAsync(shuffleList[(int)currentTrack], prinud);
            }
            
            return await GetTrackPlayAsync((long)currentTrack, prinud);
        }
        
        /// <summary>
        /// Устанавливает следующий трек для воспроизведения
        /// </summary>
        public void setNextTrackForPlay()
        {
            int total = shuffle && shuffleList.Count > 0 ? shuffleList.Count : (int)(countTracks ?? -1);
            if (total != -1 && currentTrack >= total - 1)
                currentTrack = 0;
            else
            {
                currentTrack++;
            }
        }
        
        /// <summary>
        /// Устанавливает предыдущий трек для воспроизведения
        /// </summary>
        public void setPreviusTrackForPlay()
        {
            int total = shuffle && shuffleList.Count > 0 ? shuffleList.Count : (int)(countTracks ?? -1);
            if (currentTrack <= 0)
                currentTrack = total > 0 ? total - 1 : 0;
            else
            {
                currentTrack--;
            }
        }
        
        public const int ShuffleRollingWindowSize = 40;
        public const int ShuffleReplenishThreshold = 22;

        public sealed class QueueSlot
        {
            public long RealIndex { get; init; }
            public int RelativeOffset { get; init; }
            public ExtendedAudio Track { get; init; }
        }

        public event EventHandler<IReadOnlyDictionary<long, ExtendedAudio>> QueueTracksBatchResolved;
        public static event EventHandler<(IVKGetAudio Source, IReadOnlyDictionary<long, ExtendedAudio> Tracks)> AnyQueueTracksBatchResolved;

        private readonly System.Collections.Concurrent.ConcurrentDictionary<long, ExtendedAudio> _directTrackCache = new();
        private readonly System.Collections.Concurrent.ConcurrentDictionary<long, Task<ExtendedAudio>> _inFlightDirectFetches = new();
        private int _isReplenishingBuffer = 0;

        public void InvalidateDirectTrackCache(long realIndex)
        {
            _directTrackCache.TryRemove(realIndex, out _);
            if (_lastDirectTrack?.NumberInList == realIndex)
                _lastDirectTrack = null;
        }

        public long QueueAnchorLogicalIndex { get; private set; } = -1;
        private long _queueAnchorTargetLogicalIndex = -1;

        private long GetQueueDisplayStartIndex()
        {
            long cur = currentTrack ?? 0;
            if (QueueAnchorLogicalIndex >= 0 && cur == _queueAnchorTargetLogicalIndex && cur >= QueueAnchorLogicalIndex)
            {
                return QueueAnchorLogicalIndex;
            }
            if (_queueAnchorTargetLogicalIndex >= 0 && cur != _queueAnchorTargetLogicalIndex)
            {
                QueueAnchorLogicalIndex = -1;
                _queueAnchorTargetLogicalIndex = -1;
            }
            return cur;
        }

        public int GetQueueCurrentOffset()
        {
            long cur = currentTrack ?? 0;
            long start = GetQueueDisplayStartIndex();
            return (int)Math.Max(0, cur - start);
        }

        private async Task<ExtendedAudio> FetchDirectTrackInternalAsync(long tracI)
        {
            try
            {
                var directTrack = await GetTrackAtOffsetAsync(tracI);
                if (directTrack != null)
                {
                    _lastDirectTrack = directTrack;
                    _directTrackCache[tracI] = directTrack;
                }
                return directTrack;
            }
            catch
            {
                return null;
            }
            finally
            {
                _inFlightDirectFetches.TryRemove(tracI, out _);
            }
        }

        public virtual async Task<Dictionary<long, ExtendedAudio>> GetTracksAtOffsetsBatchAsync(IReadOnlyList<long> offsets)
        {
            var dict = new Dictionary<long, ExtendedAudio>();
            var distinct = offsets?.Where(o => o >= 0).Distinct().ToList();
            if (distinct == null || distinct.Count == 0) return dict;

            using var sem = new System.Threading.SemaphoreSlim(4);
            var tasks = distinct.Select(async off =>
            {
                await sem.WaitAsync();
                try
                {
                    var t = await GetTrackPlayAsync(off, prinud: true, allowFullLoad: false);
                    if (t != null)
                    {
                        lock (dict) dict[off] = t;
                    }
                }
                catch { }
                finally
                {
                    sem.Release();
                }
            }).ToArray();

            await Task.WhenAny(Task.WhenAll(tasks), Task.Delay(3000));
            return dict;
        }

        /// <summary>
        /// Синхронно возвращает окно очереди (до maxCount слотов), включая ещё не подгруженные слоты-заглушки.
        /// </summary>
        public List<QueueSlot> GetQueueWindowSlots(int maxCount = ShuffleRollingWindowSize)
        {
            var slots = new List<QueueSlot>();
            try
            {
                if (shuffle && (shuffleList == null || shuffleList.Count == 0))
                {
                    FillAndShuffleList();
                }

                long total = shuffle && shuffleList != null && shuffleList.Count > 0
                    ? shuffleList.Count
                    : (countTracks.HasValue && countTracks.Value > 0 ? countTracks.Value : listAudio.Count);

                if (total <= 0) return slots;

                long startIdx = GetQueueDisplayStartIndex();
                long curIdx = currentTrack ?? 0;
                int curRelOffset = (int)Math.Max(0, curIdx - startIdx);
                int limit = (int)Math.Min(maxCount, total);

                for (int offset = 0; offset < limit; offset++)
                {
                    long logicalIdx = (startIdx + offset) % total;
                    long realIdx = (shuffle && shuffleList != null && logicalIdx < shuffleList.Count)
                        ? shuffleList[(int)logicalIdx]
                        : logicalIdx;

                    int relOffset = offset - curRelOffset;
                    ExtendedAudio resolved = null;
                    if (realIdx >= 0 && realIdx < listAudio.Count)
                    {
                        resolved = listAudio[(int)realIdx];
                    }
                    else if (_directTrackCache.TryGetValue(realIdx, out var cached))
                    {
                        resolved = cached;
                    }
                    else if (relOffset == 0 && MediaPlayerService.PlayingTrack?.audio != null)
                    {
                        resolved = MediaPlayerService.PlayingTrack;
                    }

                    slots.Add(new QueueSlot
                    {
                        RealIndex = realIdx,
                        RelativeOffset = relOffset,
                        Track = resolved
                    });
                }
            }
            catch { }
            return slots;
        }

        /// <summary>
        /// Поддерживает скользящий буфер из windowSize треков вперёд, догружая пачками по 20 через execute.
        /// </summary>
        public async Task EnsureUpcomingBufferAsync(int windowSize = ShuffleRollingWindowSize, bool forceFullWindow = false)
        {
            try
            {
                var slots = GetQueueWindowSlots(windowSize);
                if (slots.Count == 0) return;

                int resolvedAhead = slots.Count(s => s.RelativeOffset >= 0 && s.Track != null);
                var missing = slots.Where(s => s.Track == null && s.RealIndex >= 0).Select(s => s.RealIndex).Distinct().ToList();

                if (missing.Count == 0) return;
                if (!forceFullWindow && resolvedAhead >= Math.Min(ShuffleReplenishThreshold, slots.Count)) return;

                if (System.Threading.Interlocked.CompareExchange(ref _isReplenishingBuffer, 1, 0) != 0)
                    return;

                try
                {
                    const int batchSize = 20;
                    for (int i = 0; i < missing.Count; i += batchSize)
                    {
                        var chunk = missing.Skip(i).Take(batchSize).ToList();
                        var batch = await GetTracksAtOffsetsBatchAsync(chunk);
                        if (batch != null && batch.Count > 0)
                        {
                            foreach (var kv in batch)
                            {
                                _directTrackCache[kv.Key] = kv.Value;
                                _lastDirectTrack = kv.Value;
                            }

                            QueueTracksBatchResolved?.Invoke(this, batch);
                            AnyQueueTracksBatchResolved?.Invoke(this, (this, batch));
                        }
                    }
                }
                finally
                {
                    System.Threading.Interlocked.Exchange(ref _isReplenishingBuffer, 0);
                }
            }
            catch { }
        }

        /// <summary>
        /// Возвращает следующие maxCount треков в реальном порядке очереди (учитывая перемешивание).
        /// </summary>
        public async Task<List<ExtendedAudio>> GetUpcomingQueueAsync(int maxCount = ShuffleRollingWindowSize)
        {
            await EnsureUpcomingBufferAsync(maxCount, forceFullWindow: true);
            return GetQueueWindowSlots(maxCount)
                .Where(s => s.Track != null)
                .Select(s => s.Track)
                .ToList();
        }

        /// <summary>
        /// Синхронный снимок загруженной очереди в текущем порядке (обычном или перемешанном).
        /// </summary>
        public List<ExtendedAudio> GetOrderedQueueSnapshot(int maxCount = 80)
        {
            var result = new List<ExtendedAudio>();
            if (!shuffle || shuffleList == null || shuffleList.Count == 0)
            {
                long start = GetQueueDisplayStartIndex();
                if (start < 0 || start >= listAudio.Count) start = 0;
                for (int i = (int)start; i < listAudio.Count && result.Count < maxCount; i++)
                    result.Add(listAudio[i]);
                return result;
            }

            long baseIdx = GetQueueDisplayStartIndex();
            int total = shuffleList.Count;
            int limit = Math.Min(maxCount, total);
            for (int offset = 0; offset < limit; offset++)
            {
                int logicalIdx = (int)((baseIdx + offset) % total);
                int realIdx = shuffleList[logicalIdx];
                if (realIdx >= 0 && realIdx < listAudio.Count)
                {
                    result.Add(listAudio[realIdx]);
                }
                else if (_directTrackCache.TryGetValue(realIdx, out var cached))
                {
                    result.Add(cached);
                }
            }
            return result;
        }

        /// <summary>
        /// Запускает воспроизведение конкретного трека из очереди, сохраняя порядок shuffle.
        /// </summary>
        public void PlayFromQueueTrack(ExtendedAudio target)
        {
            if (target == null) return;
            long realIndex = target.NumberInList ?? -1;
            if (realIndex < 0 || (realIndex < listAudio.Count && listAudio[(int)realIndex] != target))
            {
                int found = listAudio.IndexOf(target);
                if (found < 0 && target.audio != null)
                {
                    for (int i = 0; i < listAudio.Count; i++)
                    {
                        var a = listAudio[i];
                        if (a?.audio != null && a.audio.Id == target.audio.Id && a.audio.OwnerId == target.audio.OwnerId)
                        {
                            found = i;
                            break;
                        }
                    }
                }
                if (found >= 0) realIndex = found;
            }

            PlayFromQueueRealIndex(realIndex);
        }

        public void PlayFromQueueRealIndex(long realIndex)
        {
            if (realIndex >= 0)
            {
                long prevLogical = currentTrack ?? 0;
                playTrack(realIndex);
                long newLogical = currentTrack ?? 0;
                if (newLogical > prevLogical && (newLogical - prevLogical) <= 39)
                {
                    QueueAnchorLogicalIndex = prevLogical;
                    _queueAnchorTargetLogicalIndex = newLogical;
                }
                else
                {
                    QueueAnchorLogicalIndex = -1;
                    _queueAnchorTargetLogicalIndex = -1;
                }
            }
        }

        /// <summary>
        /// Воспроизводит плейлист
        /// </summary>
        public void PlayThis()
        {
            this.currentTrack = 0;
            VK_UI3.Services.MediaPlayerService.PlayList(this);

        }

        /// <summary>
        /// Воспроизводит трек
        /// </summary>
        /// <param name="numberInList">Номер трека в списке</param>
        internal void playTrack(long? numberInList)
        {
            if (shuffle)
            {
                int index = shuffleList.IndexOf((int)numberInList);
                currentTrack = index != -1 ? index : 0;
            }
            else
            {
                currentTrack = numberInList;
            }
            VK_UI3.Services.MediaPlayerService.PlayList(this);
        }
        
        /// <summary>
        /// Делится треком во ВКонтакте
        /// </summary>
        public async void shareToVK()
        {
            try
            {
                var a = (await GetTrackPlay()).audio;
                if (a != null)
                    await VK.api.Audio.SetBroadcastAsync(
                       a.OwnerId + "_" + a.Id
                        );
            }
            catch (Exception e)
            {
                // Обработка исключения
            }
        }
        
        #endregion
        
        #region Методы для работы с выбором треков
        
        /// <summary>
        /// Выбирает аудиозапись
        /// </summary>
        /// <param name="extended">Расширенная аудиозапись</param>
        public void SelectAudio(ExtendedAudio extended)
        {
            if (extended.iVKGetAudio != this)
                return;
            
            if (selectedAudio.Contains(extended))
                return;
            
            selectedAudio.Add(extended);
            extended.trackSelectChangedInvoke(new ExtendedAudio.SelectedChange(true));
        }
        
        /// <summary>
        /// Отменяет выбор аудиозаписи
        /// </summary>
        /// <param name="extended">Расширенная аудиозапись</param>
        public void unselectAudio(ExtendedAudio extended)
        {
            if (extended.iVKGetAudio != this)
                return;
            
            if (!selectedAudio.Contains(extended))
                return;
            
            selectedAudio.Remove(extended);
            extended.trackSelectChangedInvoke(new ExtendedAudio.SelectedChange(false));
        }
        
        /// <summary>
        /// Проверяет, выбрана ли аудиозапись
        /// </summary>
        /// <param name="extended">Расширенная аудиозапись</param>
        /// <returns>Флаг выбора</returns>
        public bool AudioIsSelect(ExtendedAudio extended)
        {
            return selectedAudio.Contains(extended);
        }
        
        /// <summary>
        /// Последняя выбранная аудиозапись
        /// </summary>
        private ExtendedAudio lastSelected = null;
        
        /// <summary>
        /// Изменяет выбор аудиозаписи
        /// </summary>
        /// <param name="dataTrack">Расширенная аудиозапись</param>
        /// <param name="shiftPressend">Флаг нажатия Shift</param>
        internal void changeSelect(ExtendedAudio dataTrack, bool shiftPressend)
        {
            if (dataTrack.iVKGetAudio != this)
                return;
            
            var trackSelected = this.selectedAudio.Contains(dataTrack);
            
            if (lastSelected == null || !shiftPressend || !this.listAudio.Contains(lastSelected))
            {
                if (trackSelected)
                {
                    unselectAudio(dataTrack);
                }
                else
                {
                    SelectAudio(dataTrack);
                }
                lastSelected = dataTrack;
                return;
            }
            
            var newSelectedIndex = listAudio.IndexOf(dataTrack);
            var lastSelectedIndex = listAudio.IndexOf(lastSelected);
            
            int step = lastSelectedIndex < newSelectedIndex ? 1 : -1;
            
            for (int i = lastSelectedIndex; i != newSelectedIndex + step; i += step)
            {
                if (trackSelected)
                {
                    unselectAudio(listAudio[i]);
                }
                else
                {
                    SelectAudio(listAudio[i]);
                }
            }
            
            lastSelected = dataTrack;
        }
        
        /// <summary>
        /// Получает список выбранных аудиозаписей
        /// </summary>
        /// <returns>Список расширенных аудиозаписей</returns>
        public List<ExtendedAudio> getSelectedList()
        {
            return new List<ExtendedAudio>(selectedAudio.ToList());
        }
        
        /// <summary>
        /// Отменяет выбор всех аудиозаписей
        /// </summary>
        internal void deselectAll()
        {
            foreach (var item in selectedAudio)
            {
                item.trackSelectChangedInvoke(new ExtendedAudio.SelectedChange(false));
            }
            
            selectedAudio.Clear();
        }
        
        #endregion
        
        #region Методы для работы с перемешиванием
        
        /// <summary>
        /// Заполняет и перемешивает список
        /// </summary>
        public void FillAndShuffleList(bool preserveCurrentTrack = true)
        {
            int trackCount = countTracks == -1 ? listAudio.Count : (int)countTracks;
            if (trackCount <= 0) return;
            
            // Инициализируем shuffleList
            shuffleList = Enumerable.Range(0, trackCount).ToList();
            
            // Перемешиваем список
            Random rng = new Random();
            int n = shuffleList.Count;
            while (n > 1)
            {
                n--;
                int k = rng.Next(n + 1);
                int value = shuffleList[k];
                shuffleList[k] = shuffleList[n];
                shuffleList[n] = value;
            }
            
            // Находим индекс текущего трека в перемешанном списке
            if (preserveCurrentTrack && currentTrack.HasValue)
            {
                int currentTrackIndex = shuffleList.IndexOf((int)currentTrack.Value);
                currentTrack = currentTrackIndex != -1 ? currentTrackIndex : 0;
            }
            else
            {
                currentTrack = 0;
            }
        }

        public void StartFreshShuffle()
        {
            shuffle = true;
            currentTrack = null;
            FillAndShuffleList(preserveCurrentTrack: false);
            NotifyOnListUpdate();
            _ = EnsureUpcomingBufferAsync(ShuffleRollingWindowSize, forceFullWindow: true);
        }
        
        ///summary>
        /// Устанавливает перемешивание
        /// </summary>
        public void setShuffle()
        {
            if (!shuffle)
            {
                FillAndShuffleList();
                shuffle = true;
            }
            NotifyOnListUpdate();
            _ = EnsureUpcomingBufferAsync(ShuffleRollingWindowSize, forceFullWindow: true);
        }
        
        /// <summary>
        /// Отменяет перемешивание списка
        /// </summary>
        internal void UnShuffleList()
        {
            if (shuffle)
            {
                if (currentTrack.HasValue && currentTrack.Value >= 0 && currentTrack.Value < shuffleList.Count)
                {
                    currentTrack = shuffleList[(int)currentTrack.Value];
                }
                
                shuffleList.Clear();
                shuffle = false;
                NotifyOnListUpdate();
            }
        }
        
        #endregion
        
        #region Методы для работы с фотографиями
        
        /// <summary>
        /// Получает URI фотографии
        /// </summary>
        /// <returns>URI фотографии</returns>
        public abstract Uri getPhoto();
        
        /// <summary>
        /// Получает список URI фотографий
        /// </summary>
        /// <returns>Список URI фотографий</returns>
        public abstract List<string> getPhotosList();
        
        #endregion
        
        #region Методы для работы с названием
        
        /// <summary>
        /// Получает название
        /// </summary>
        /// <returns>Название</returns>
        public abstract string getName();
        
        #endregion
        
        #region Методы для уведомлений
        
        /// <summary>
        /// Уведомляет об обновлении количества
        /// </summary>
        public void countUpdated() { onCountUpDated?.RaiseEvent(this, EventArgs.Empty); }
        
        /// <summary>
        /// Уведомляет об обновлении информации
        /// </summary>
        public void InfoUpdated() { onCountUpDated?.RaiseEvent(this, EventArgs.Empty); }
        
        /// <summary>
        /// Уведомляет об обновлении названия
        /// </summary>
        public void NameUpdated() { onNameUpdated?.RaiseEvent(this, EventArgs.Empty); }
        
        /// <summary>
        /// Уведомляет об обновлении фотографии
        /// </summary>
        public void PhotoUpdated() { onPhotoUpdated?.RaiseEvent(this, EventArgs.Empty); }
        
        /// <summary>
        /// Уведомляет об ошибке загрузки
        /// </summary>
        /// <param name="e">Исключение</param>
        public void NotifyonErrorLoad(Exception e)
        {
            onErrorLoad?.Invoke(this, new ErrorLoad(e));
        }
        
        /// <summary>
        /// Уведомляет об обновлении списка
        /// </summary>
        public void NotifyOnListUpdate()
        {
            if (shuffle && countTracks == -1)
            {
                List<int> shuffleListex = new List<int>();
                
                for (int i = shuffleList.Count; listAudio.Count - 1 > i; i++)
                {
                    shuffleListex.Add(i);
                }
                
                Random rng = new Random();
                int n = shuffleListex.Count;
                while (n > 1)
                {
                    n--;
                    int k = rng.Next(n + 1);
                    int value = shuffleListex[k];
                    shuffleListex[k] = shuffleListex[n];
                    shuffleListex[n] = value;
                }
                
                foreach (var item in shuffleListex)
                {
                    shuffleList.Add(item);
                }
            }
            
            var tempList = new List<TaskCompletionSource<bool>>(tcs);
            tcs.Clear();
            foreach (var item in tempList)
            {
                item.TrySetResult(true);
            }
            
            getLoadedTracks = false;
            onListUpdate?.Invoke(this, EventArgs.Empty);
        }
        
        #endregion
        
        #region Методы для работы с номерами
        
        /// <summary>
        /// Обновляет номера аудиозаписей
        /// </summary>
        public void updateNumbers()
        {
            for (int i = 0; i < listAudio.Count; i++)
            {
                listAudio[i].NumberInList = i;
            }
        }
        
        /// <summary>
        /// Удаляет трек из списка
        /// </summary>
        /// <param name="dataTrack">Расширенная аудиозапись</param>
        public void DeleteTrackFromList(ExtendedAudio dataTrack)
        {
            if (shuffle)
            {
                shuffleList.RemoveAt(shuffleList.IndexOf((int)dataTrack.NumberInList));
            }
            listAudio.Remove(dataTrack);
            selectedAudio.Remove(dataTrack);
            
            updateNumbers();
        }
        
        #endregion
        
        #region Методы для вызова событий
        
        /// <summary>
        /// Вызывает событие изменения воспроизводимого аудио
        /// </summary>
        /// <param name="trackdata">Расширенная аудиозапись</param>
        public void ChangePlayAudio(ExtendedAudio trackdata)
        {
            AudioPlayedChangeEvent?.Invoke(trackdata, EventArgs.Empty);
        }
        
        #endregion
        
        #region Методы для сохранения и восстановления
        
        /// <summary>
        /// Сохраняет в файл
        /// </summary>
        public void SaveToFile()
        {
            // Reset the shuffle state
            shuffle = false;
            listAudio.Clear();
            
            // Get the path to the AppData folder
            var appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            
            // Get the path to the database folder in the AppData folder
            var databaseFolderPath = Path.Combine(appDataPath, "classesListCache");
            
            // Create the database folder if it doesn't exist
            Directory.CreateDirectory(databaseFolderPath);
            
            // Create a file stream
            using (var stream = new FileStream(Path.Combine(databaseFolderPath, $"{id}.json"), FileMode.Create))
            {
                // Serialize this object using JsonSerializer
                JsonSerializer.Serialize(stream, this);
            }
        }
        
        /// <summary>
        /// Восстанавливает из файла
        /// </summary>
        /// <param name="id">Идентификатор</param>
        /// <returns>Объект IVKGetAudio</returns>
        public static IVKGetAudio RestoreFromFile(long id)
        {
            // Get the path to the AppData folder
            var appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            
            // Get the path to the database folder in the AppData folder
            var databaseFolderPath = Path.Combine(appDataPath, "classesListCache");
            
            // Create a file stream
            using (var stream = new FileStream(Path.Combine(databaseFolderPath, $"{id}.json"), FileMode.Open))
            {
                // Deserialize this object using JsonSerializer
                return JsonSerializer.Deserialize<IVKGetAudio>(stream);
            }
        }
        
        #endregion
    }
}