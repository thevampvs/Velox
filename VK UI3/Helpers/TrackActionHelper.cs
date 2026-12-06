using System;
using System.IO;
using System.Threading.Tasks;
using VK_UI3.DB;
using VK_UI3.VKs;
using VK_UI3.VKs.IVK;

namespace VK_UI3.Helpers
{
    public static class TrackActionHelper
    {
        public static void LogAction(string message)
        {
            try
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Velox");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                var file = Path.Combine(dir, "audio_actions.log");
                File.AppendAllText(file, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [TrackActionHelper] {message}{Environment.NewLine}");
            }
            catch { }
        }

        public static async Task<bool> ToggleLikeAsync(ExtendedAudio track, bool willBeLiked)
        {
            if (track?.audio == null) return false;

            long myId = AccountsDB.activeAccount?.id ?? 0;
            var vkService = VK.vkService;
            if (vkService == null) return false;

            // Сохраняем исходные ID
            if (track.OriginalAudioId == 0 && track.audio.Id != null)
                track.OriginalAudioId = (long)track.audio.Id;
            if (track.OriginalOwnerId == 0 && track.audio.OwnerId != null)
                track.OriginalOwnerId = (long)track.audio.OwnerId;

            string accessKey = track.audio.AccessKey;
            if (string.IsNullOrEmpty(accessKey) && track.audio.Album != null)
                accessKey = track.audio.Album.AccessKey;
            string trackCode = track.audio.TrackCode;

            LogAction($"ToggleLikeAsync START: willBeLiked={willBeLiked}, title='{track.audio.Title}', artist='{track.audio.Artist}', id={track.audio.Id}, owner={track.audio.OwnerId}, origId={track.OriginalAudioId}, origOwner={track.OriginalOwnerId}, releaseAudioId='{track.audio.Release_audio_id}', accessKey='{accessKey}', iVKGetAudio={track.iVKGetAudio?.GetType().Name}, myId={myId}");

            try
            {
                if (willBeLiked)
                {
                    // === ДОБАВЛЕНИЕ В "МОЮ МУЗЫКУ" ===

                    // Сценарий 1: Если трек играет из UserAudio («Моя музыка») и был только что удален пользователем в этой сессии
                    if (track.iVKGetAudio is UserAudio && track.OriginalOwnerId == myId)
                    {
                        long restoreId = track.OriginalAudioId != 0 ? track.OriginalAudioId : (long)track.audio.Id;
                        LogAction($"Track was from UserAudio. Trying audio.restore for id={restoreId}, owner={myId}");

                        try
                        {
                            bool restored = await vkService.AudioRestoreAsync(restoreId, myId);
                            LogAction($"audio.restore returned: {restored}");
                            if (restored)
                            {
                                track.audio.Id = restoreId;
                                track.audio.OwnerId = myId;
                                track.IsLikedOverride = true;
                                return true;
                            }
                        }
                        catch (Exception ex)
                        {
                            LogAction($"audio.restore failed: {ex.Message}");
                        }
                    }

                    // Сценарий 2: Добавление каталожного трека или трека из плейлиста в "Мою музыку" через audio.add
                    long addId = 0;
                    long addOwner = 0;

                    // Если у трека есть Release_audio_id (например "-2001707892_147707892"),
                    // то настоящий автор и каталожный ID находятся именно там!
                    if (!string.IsNullOrEmpty(track.audio.Release_audio_id))
                    {
                        var parts = track.audio.Release_audio_id.Split('_');
                        if (parts.Length == 2 && long.TryParse(parts[0], out long relOwner) && long.TryParse(parts[1], out long relId))
                        {
                            addOwner = relOwner;
                            addId = relId;
                            LogAction($"Resolved real catalog audio from Release_audio_id: addId={addId}, addOwner={addOwner}");
                        }
                    }

                    // Если Release_audio_id нет или не распарсился:
                    if (addId == 0 || addOwner == 0)
                    {
                        addId = (track.OriginalAudioId != 0 && track.OriginalOwnerId != myId) ? track.OriginalAudioId : (long)track.audio.Id;
                        addOwner = (track.OriginalOwnerId != 0 && track.OriginalOwnerId != myId) ? track.OriginalOwnerId : (long)track.audio.OwnerId;
                    }

                    // Если addOwner всё ещё равен myId (пользовательский загруженный MP3 трек):
                    if (addOwner == myId)
                    {
                        LogAction($"Track has no catalog release (addOwner == myId). Trying restore...");
                        bool restored = await vkService.AudioRestoreAsync(addId, myId);
                        if (restored)
                        {
                            track.IsLikedOverride = true;
                            return true;
                        }
                        return false;
                    }

                    LogAction($"Calling AudioAddAsync: addId={addId}, addOwner={addOwner}, accessKey='{accessKey}', trackCode='{trackCode}'");

                    var newId = await vkService.AudioAddAsync(addId, addOwner, accessKey, trackCode);
                    LogAction($"AudioAddAsync returned: {newId}");

                    if (newId != null)
                    {
                        track.OriginalAudioId = addId;
                        track.OriginalOwnerId = addOwner;
                        track.audio.Id = newId.Value;
                        track.audio.OwnerId = myId;
                        track.IsLikedOverride = true;
                        return true;
                    }

                    return false;
                }
                else
                {
                    // === УДАЛЕНИЕ ИЗ "МОЕЙ МУЗЫКИ" ===
                    long delId = (long)track.audio.Id;
                    long delOwner = myId != 0 ? myId : (long)track.audio.OwnerId;

                    LogAction($"Calling AudioDeleteAsync: delId={delId}, delOwner={delOwner}");
                    await vkService.AudioDeleteAsync(delId, delOwner);
                    LogAction("AudioDeleteAsync finished successfully");

                    track.IsLikedOverride = false;
                    return true;
                }
            }
            catch (Exception ex)
            {
                LogAction($"ToggleLikeAsync EXCEPTION: {ex.GetType().Name}: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"[TrackActionHelper] ToggleLikeAsync ERROR: {ex}");
                return false;
            }
        }
    }
}
