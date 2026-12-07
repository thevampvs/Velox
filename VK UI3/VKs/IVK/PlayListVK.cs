using Microsoft.UI.Dispatching;
using MusicX.Core.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using VK_UI3.Helpers;
using VkNet.Model.Attachments;
using VkNet.Model.RequestParams;
using VkNet.Utils;

namespace VK_UI3.VKs.IVK
{
    /// <summary>
    /// Класс для работы с плейлистами ВКонтакте
    /// </summary>
    public class PlayListVK : IVKGetAudio, IVKGetTracksMore
    {
        #region Поля и свойства
        
        /// <summary>
        /// Плейлист
        /// </summary>
        public AudioPlaylist playlist;
        
        /// <summary>
        /// Год
        /// </summary>
        public string _Year;
        
        /// <summary>
        /// Описание
        /// </summary>
        public string _Description;
        
        /// <summary>
        /// Жанры
        /// </summary>
        public string genres;
        
        /// <summary>
        /// Исполнители
        /// </summary>
        public string artists;
        
        /// <summary>
        /// Количество воспроизведений
        /// </summary>
        public string Plays { get; private set; }
        
        /// <summary>
        /// Семафор для ограничения количества одновременных запросов
        /// </summary>
        private static SemaphoreSlim semaphore = new SemaphoreSlim(1, 1);
        
        #endregion
        
        #region Конструкторы
        
        /// <summary>
        /// Конструктор
        /// </summary>
        /// <param name="_playlist">Плейлист</param>
        /// <param name="dispatcher">Диспетчер</param>
        public PlayListVK(AudioPlaylist _playlist, DispatcherQueue dispatcher) : base(dispatcher)
        {
            this.playlist = _playlist;
            getLoadedTracks = true;
            DispatcherQueue = dispatcher;
            Task.Run(async () =>
            {
                try
                {
                    MusicX.Core.Models.General.ResponseData p = null;
                    try
                    {
                        p = await VK.vkService.GetPlaylistAsync(100, _playlist.Id, _playlist.AccessKey, _playlist.OwnerId);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"[PlayListVK] VK.vkService.GetPlaylistAsync failed ({ex.Message}), trying fallback...");
                    }
                    
                    if (p?.Playlist != null)
                    {
                        if ((p.Playlist.MainArtists == null || p.Playlist.MainArtists.Count == 0) && p.Playlist.OwnerId < 0 && p.Groups != null)
                        {
                            p.Playlist.OwnerName = p.Groups[0].Name;
                        }
                        
                        playlist = p.Playlist;
                        playlist.groupOwner = _playlist.groupOwner;
                        playlist.userOwner = _playlist.userOwner;
                        playlist.OwnerName = _playlist.OwnerName;
                        if (p.Audios != null)
                        {
                            playlist.Audios = new ReadOnlyCollection<VkNet.Model.Attachments.Audio>(p.Audios.Cast<VkNet.Model.Attachments.Audio>().ToList());
                        }
                    }
                    else
                    {
                        // Fallback: try getting full playlist info from VK API directly
                        try
                        {
                            var parameters = new VkParameters
                            {
                                { "owner_id", _playlist.OwnerId },
                                { "playlist_id", _playlist.Id }
                            };
                            if (!string.IsNullOrEmpty(_playlist.AccessKey))
                            {
                                parameters.Add("access_key", _playlist.AccessKey);
                            }
                            var fullPl = await VK.api.CallAsync<AudioPlaylist>("audio.getPlaylistById", parameters);
                            if (fullPl != null)
                            {
                                playlist = fullPl;
                                playlist.groupOwner = _playlist.groupOwner;
                                playlist.userOwner = _playlist.userOwner;
                                if (string.IsNullOrEmpty(playlist.OwnerName))
                                    playlist.OwnerName = _playlist.OwnerName;
                            }
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"[PlayListVK] audio.getPlaylistById fallback failed: {ex.Message}");
                        }
                    }
                    
                    if (playlist == null)
                    {
                        playlist = _playlist;
                    }
                    if (playlist.Id == -21)
                    {
                        if (string.IsNullOrEmpty(playlist.Title))
                            playlist.Title = "Для вас";
                        if (string.IsNullOrEmpty(playlist.Description))
                            playlist.Description = "Рекомендации на основе ваших предпочтений";
                        if (playlist.Count <= 0)
                            playlist.Count = 100;
                    }
                    
                    name = playlist.Title;
                    _Year = playlist.Year != 0 ? playlist.Year.ToString() : null;
                    _Description = playlist.Description;
                    
                    genres = string.Empty;
                    if (playlist.Genres != null)
                    {
                        foreach (var genre in playlist.Genres)
                        {
                            genres += $"{genre.Name}, ";
                        }
                        if (playlist.Genres.Count > 0 && genres.Length >= 2)
                        {
                            genres = genres.Remove(genres.Length - 2);
                        }
                    }
                    
                    countTracks = playlist.Count;
                    countUpdated();
                    
                    if (playlist.Cover != null)
                    {
                        photoUri = new Uri(playlist.Cover);
                        PhotoUpdated();
                    }
                    
                    if (playlist.Year == 0)
                    {
                        var date = playlist.UpdateTime;
                        _Year = $"Обновлен {date.ToString("dd MMMM")}";
                        if (string.IsNullOrEmpty(genres)) genres = "Подборка";
                    }
                    
                    if (playlist.MainArtists != null && playlist.MainArtists.Count > 0)
                    {
                        string s = string.Empty;
                        foreach (var trackArtist in playlist.MainArtists)
                        {
                            s += trackArtist.Name + ", ";
                        }
                        if (s.Length >= 2)
                        {
                            artists = s.Remove(s.Length - 2);
                        }
                    }
                    else
                    {
                        artists = playlist.OwnerName;
                    }
                    
                    if (playlist.Audios != null && playlist.Audios.Count > 0)
                    {
                        listAudio.AddRange(playlist.Audios.Select(item => new ExtendedAudio(item, this)));
                    }
                    
                    // If no tracks were loaded yet, load them via AudioGetAsync or VK.api.Audio.GetAsync!
                    if (listAudio.Count == 0)
                    {
                        bool loadedViaService = false;
                        try
                        {
                            var res = await VK.vkService.AudioGetAsync(playlist.Id, playlist.OwnerId, playlist.AccessKey).ConfigureAwait(false);
                            if (res?.Items != null && res.Items.Count > 0)
                            {
                                listAudio.AddRange(res.Items.Select(item => new ExtendedAudio(item, this)));
                                loadedViaService = true;
                            }
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"[PlayListVK] VK.vkService.AudioGetAsync error: {ex.Message}");
                        }

                        if (!loadedViaService)
                        {
                            try
                            {
                                var audios = await VK.api.Audio.GetAsync(new AudioGetParams
                                {
                                    PlaylistId = playlist.Id,
                                    OwnerId = playlist.OwnerId,
                                    AccessKey = playlist.AccessKey,
                                    Offset = 0,
                                    Count = 100
                                });
                                if (audios != null && audios.Count > 0)
                                {
                                    listAudio.AddRange(audios.Select(item => new ExtendedAudio(item, this)));
                                    if (countTracks == 0 || countTracks < listAudio.Count)
                                    {
                                        countTracks = audios.TotalCount > 0 ? (int)audios.TotalCount : listAudio.Count;
                                        countUpdated();
                                    }
                                }
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine($"[PlayListVK] VK.api.Audio.GetAsync error: {ex.Message}");
                            }
                        }
                    }
                    
                    if (playlist.Plays > 1000000)
                    {
                        Plays = Math.Round(playlist.Plays / 1000000d, 2) + "М";
                    }
                    else if (playlist.Plays > 1000)
                    {
                        Plays = Math.Round(playlist.Plays / 1000d, 2) + "К";
                    }
                    else
                    {
                        Plays = playlist.Plays.ToString();
                    }
                }
                catch (Exception e)
                {
                    Console.WriteLine($"Ошибка при получении плейлиста: {e.Message}");
                }
                finally
                {
                    getLoadedTracks = false;
                    NotifyOnListUpdate();
                }
            });
        }
        
        /// <summary>
        /// Конструктор
        /// </summary>
        /// <param name="_playlist">Рекомендуемый плейлист</param>
        /// <param name="dispatcher">Диспетчер</param>
        public PlayListVK(RecommendedPlaylist _playlist, DispatcherQueue dispatcher) : base(dispatcher)
        {
            try
            {
                playlist = _playlist.Playlist;
                foreach (var audio in _playlist.Audios)
                {
                    listAudio.Add(new ExtendedAudio(audio, this));
                }
                countTracks = playlist.Count;
                
                _Description = playlist.Description;
            }
            catch (Exception e)
            {
                // Логируем ошибку
                Console.WriteLine($"Ошибка при создании плейлиста из рекомендаций: {e.Message}");
                // Можно также вызвать событие ошибки, если это предусмотрено
                // onErrorLoad?.Invoke(this, new ErrorLoad(e));
            }
        }
        
        #endregion
        
        #region Методы для получения данных
        
        /// <summary>
        /// Получает количество треков
        /// </summary>
        /// <returns>Количество треков</returns>
        public override long? getCount()
        {
            return null;
        }
        
        /// <summary>
        /// Получает название
        /// </summary>
        /// <returns>Название</returns>
        public override string getName()
        {
            return null;
        }
        
        /// <summary>
        /// Получает URI фотографии
        /// </summary>
        /// <returns>URI фотографии</returns>
        public override Uri getPhoto()
        {
            return null;
        }
        
        /// <summary>
        /// Получает список URI фотографий
        /// </summary>
        /// <returns>Список URI фотографий</returns>
        public override List<string> getPhotosList()
        {
            List<string> list = new List<string>();
            if (playlist.Cover != null)
                list.Add(playlist.Cover);
            else
            {
                if (playlist.Thumbs != null)
                    foreach (var item in playlist.Thumbs)
                    {
                        list.Add(
                            item.Photo600 ??
                            item.Photo1200 ??
                            item.Photo300 ??
                            item.Photo34 ??
                            item.Photo270 ??
                            item.Photo135 ??
                            item.Photo68
                            );
                    }
            }
            return list;
        }
        
        #endregion
        
        #region Методы для получения треков
        
        /// <summary>
        /// Получает треки
        /// </summary>
        public override void GetTracks()
        {
            semaphore.Wait(); // Ожидает освобождения семафора
            
            try
            {
                if (getLoadedTracks) return;
                
                if ((playlist.Count > 0 && listAudio.Count >= playlist.Count) || itsAll)
                {
                    itsAll = true;
                    NotifyOnListUpdate();
                    return;
                }
                
                getLoadedTracks = true;
                
                task = Task.Run(async () =>
                {
                    try
                    {
                        int offset = listAudio.Count;
                        int count = 100;
                        
                        if (countTracks > listAudio.Count || playlist.Id == -21 || countTracks <= 0)
                        {
                            List<ExtendedAudio> extendedAudios = null;
                            try
                            {
                                var response = await VK.vkService.AudioGetAsync(playlist.Id, playlist.OwnerId, playlist.AccessKey, listAudio.Count, count);
                                if (response?.Items != null && response.Items.Count > 0)
                                {
                                    extendedAudios = response.Items.Select(item => new ExtendedAudio(item, this)).ToList();
                                }
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine($"[PlayListVK] AudioGetAsync error: {ex.Message}");
                            }

                            if (extendedAudios == null || extendedAudios.Count == 0)
                            {
                                try
                                {
                                    var audios = await VK.api.Audio.GetAsync(new AudioGetParams
                                    {
                                        PlaylistId = playlist.Id,
                                        OwnerId = playlist.OwnerId,
                                        AccessKey = playlist.AccessKey,
                                        Offset = listAudio.Count,
                                        Count = count
                                    });
                                    if (audios != null && audios.Count > 0)
                                    {
                                        extendedAudios = audios.Select(item => new ExtendedAudio(item, this)).ToList();
                                    }
                                }
                                catch (Exception ex)
                                {
                                    Console.WriteLine($"[PlayListVK] VK.api.Audio.GetAsync error: {ex.Message}");
                                }
                            }

                            if ((extendedAudios == null || extendedAudios.Count == 0) && playlist.Id == -21)
                            {
                                try
                                {
                                    var recAudios = await VK.api.Audio.GetRecommendationsAsync(
                                        userId: playlist.OwnerId > 0 ? playlist.OwnerId : (VK_UI3.DB.AccountsDB.activeAccount?.id ?? 0),
                                        count: (uint)count,
                                        offset: (uint)listAudio.Count,
                                        shuffle: false
                                    );
                                    if (recAudios != null && recAudios.Any())
                                    {
                                        extendedAudios = recAudios.Select(item => new ExtendedAudio(item, this)).ToList();
                                        if (countTracks <= 0) countTracks = 100;
                                    }
                                }
                                catch (Exception ex)
                                {
                                    Console.WriteLine($"[PlayListVK] GetRecommendationsAsync fallback error: {ex.Message}");
                                }
                            }
                            
                            if (extendedAudios != null && extendedAudios.Count > 0)
                            {
                                if (DispatcherQueue != null)
                                {
                                    using var resetEvent = new ManualResetEvent(false);
                                    if (DispatcherQueue.TryEnqueue(() =>
                                    {
                                        listAudio.AddRange(extendedAudios);
                                        resetEvent.Set();
                                    }))
                                    {
                                        resetEvent.WaitOne();
                                    }
                                }
                            }
                            else
                            {
                                itsAll = true;
                            }
                            
                            if (countTracks <= listAudio.Count()) itsAll = true;
                            
                            getLoadedTracks = false;
                        }
                        NotifyOnListUpdate();
                        task = null;
                    }
                    catch (Exception e)
                    {
                        // Обработка ошибки при получении треков
                        getLoadedTracks = false;
                        Console.WriteLine($"Ошибка при получении треков плейлиста: {e.Message}");
                        // Можно также вызвать событие ошибки, если это предусмотрено
                        // onErrorLoad?.Invoke(this, new ErrorLoad(e));
                        task = null;
                    }
                });
            }
            finally
            {
                semaphore.Release(); // Освобождает семафор
            }
        }
        
        /// <summary>
        /// Получает треки
        /// </summary>
        /// <param name="counter">Количество треков</param>
        public void GetTracks(int counter)
        {
            semaphore.Wait(); 
            
            try
            {
                if (getLoadedTracks) return;
                
                if ((playlist.Count > 0 && listAudio.Count >= playlist.Count) || itsAll)
                {
                    itsAll = true;
                    NotifyOnListUpdate();
                    return;
                }
                
                getLoadedTracks = true;
                
                task = Task.Run(async () =>
                {
                    try
                    {
                        int offset = listAudio.Count;
                        int count = counter;
                        
                        if (countTracks > listAudio.Count || playlist.Id == -21 || countTracks <= 0)
                        {
                            List<ExtendedAudio> extendedAudios = null;
                            try
                            {
                                var response = await VK.vkService.AudioGetAsync(playlist.Id, playlist.OwnerId, playlist.AccessKey, listAudio.Count, count);
                                if (response?.Items != null && response.Items.Count > 0)
                                {
                                    extendedAudios = response.Items.Select(item => new ExtendedAudio(item, this)).ToList();
                                }
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine($"[PlayListVK] AudioGetAsync error: {ex.Message}");
                            }

                            if (extendedAudios == null || extendedAudios.Count == 0)
                            {
                                try
                                {
                                    var audios = await VK.api.Audio.GetAsync(new AudioGetParams
                                    {
                                        PlaylistId = playlist.Id,
                                        OwnerId = playlist.OwnerId,
                                        AccessKey = playlist.AccessKey,
                                        Offset = listAudio.Count,
                                        Count = count
                                    });
                                    if (audios != null && audios.Count > 0)
                                    {
                                        extendedAudios = audios.Select(item => new ExtendedAudio(item, this)).ToList();
                                    }
                                }
                                catch (Exception ex)
                                {
                                    Console.WriteLine($"[PlayListVK] VK.api.Audio.GetAsync error: {ex.Message}");
                                }
                            }

                            if ((extendedAudios == null || extendedAudios.Count == 0) && playlist.Id == -21)
                            {
                                try
                                {
                                    var recAudios = await VK.api.Audio.GetRecommendationsAsync(
                                        userId: playlist.OwnerId > 0 ? playlist.OwnerId : (VK_UI3.DB.AccountsDB.activeAccount?.id ?? 0),
                                        count: (uint)count,
                                        offset: (uint)listAudio.Count,
                                        shuffle: false
                                    );
                                    if (recAudios != null && recAudios.Any())
                                    {
                                        extendedAudios = recAudios.Select(item => new ExtendedAudio(item, this)).ToList();
                                        if (countTracks <= 0) countTracks = 100;
                                    }
                                }
                                catch (Exception ex)
                                {
                                    Console.WriteLine($"[PlayListVK] GetRecommendationsAsync fallback error: {ex.Message}");
                                }
                            }
                            
                            if (extendedAudios != null && extendedAudios.Count > 0)
                            {
                                if (DispatcherQueue != null)
                                {
                                    using var resetEvent = new ManualResetEvent(false);
                                    if (DispatcherQueue.TryEnqueue(() =>
                                    {
                                        listAudio.AddRange(extendedAudios);
                                        resetEvent.Set();
                                    }))
                                    {
                                        resetEvent.WaitOne();
                                    }
                                }
                            }
                            else
                            {
                                itsAll = true;
                            }
                            
                            if (countTracks <= listAudio.Count()) itsAll = true;
                            
                            getLoadedTracks = false;
                        }
                        NotifyOnListUpdate();
                        task = null;
                    }
                    catch (Exception e)
                    {
                        // Обработка ошибки при получении треков
                        getLoadedTracks = false;
                        Console.WriteLine($"Ошибка при получении треков плейлиста: {e.Message}");
                        // Можно также вызвать событие ошибки, если это предусмотрено
                        // onErrorLoad?.Invoke(this, new ErrorLoad(e));
                        task = null;
                    }
                });
            }
            finally
            {
                semaphore.Release(); // Освобождает семафор
            }
        }
        
        /// <summary>
        /// Получает один трек плейлиста напрямую по смещению для моментального переключения при перемешивании
        /// </summary>
        public override async Task<ExtendedAudio> GetTrackAtOffsetAsync(long offset)
        {
            try
            {
                try
                {
                    var response = await VK.vkService.AudioGetAsync(playlist.Id, playlist.OwnerId, playlist.AccessKey, offset, 1);
                    if (response?.Items != null && response.Items.Count > 0)
                    {
                        var extendedAudio = new ExtendedAudio(response.Items[0], this);
                        extendedAudio.NumberInList = offset;
                        return extendedAudio;
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[PlayListVK] AudioGetAsync offset error: {ex.Message}");
                }

                var audios = await VK.api.Audio.GetAsync(new AudioGetParams
                {
                    PlaylistId = playlist.Id,
                    OwnerId = playlist.OwnerId,
                    AccessKey = playlist.AccessKey,
                    Offset = offset,
                    Count = 1
                });
                if (audios != null && audios.Count > 0)
                {
                    var extendedAudio = new ExtendedAudio(audios[0], this);
                    extendedAudio.NumberInList = offset;
                    return extendedAudio;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Ошибка при получении трека плейлиста по смещению {offset}: {ex.Message}");
            }
            return null;
        }

        public override async Task<Dictionary<long, ExtendedAudio>> GetTracksAtOffsetsBatchAsync(IReadOnlyList<long> offsets)
        {
            var dict = new Dictionary<long, ExtendedAudio>();
            try
            {
                if (playlist == null) return dict;
                var items = await VK.vkService.AudioGetOffsetsBatchAsync(playlist.Id, playlist.OwnerId, playlist.AccessKey, offsets);
                foreach (var kv in items)
                {
                    dict[kv.Key] = new ExtendedAudio(kv.Value, this) { NumberInList = kv.Key };
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Ошибка пакетного получения треков плейлиста: {ex.Message}");
            }
            return dict;
        }
        
        #endregion
    }
}
