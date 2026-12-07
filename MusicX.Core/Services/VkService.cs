using MusicX.Core.Helpers;
using MusicX.Core.Models;
using MusicX.Core.Models.General;
using MusicX.Core.Models.Mix;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NLog;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using VkNet.Abstractions;
using VkNet.Abstractions.Core;
using VkNet.Abstractions.Utils;
using VkNet.AudioBypassService.Abstractions;
using VkNet.Enums.Filters;
using VkNet.Exception;
using VkNet.Extensions.DependencyInjection;
using VkNet.Model;
using VkNet.Utils;
using Lyrics = MusicX.Core.Models.Lyrics;


namespace MusicX.Core.Services
{
    public class VkService
    {

        public readonly IVkApiCategories vkApi;
        private readonly IVkApiInvoke apiInvoke;
        private readonly Logger logger;
        private readonly string vkApiVersion = "8.154";

        public bool IsAuth = false;
        private readonly IVkTokenStore tokenStore;
        private readonly IVkApiAuthAsync auth;
        private readonly IVkApi _api;
        private readonly ICustomSectionsService _customSectionsService;
        private readonly IDeviceIdStore _deviceIdStore;
        private readonly ITokenRefreshHandler _tokenRefreshHandler;
        private readonly IRestClient _restClient;

        public async Task<MixSettingsRoot> GetStreamMixSettings(string mixId)
        {
            try
            {
                var parameters = new VkParameters
                {

                    {"device_id", await _deviceIdStore.GetDeviceIdAsync()},

                    {"mix_id", mixId},
                };

                var model = await apiInvoke.CallAsync<MixSettingsRoot>("audio.getStreamMixSettings", parameters);

                return model;
            }
            catch (Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }

        }

        public VkService(Logger logger, IVkApiCategories vkApi, IVkApiInvoke apiInvoke, IVkApiVersionManager versionManager,
                         IVkTokenStore tokenStore, IVkApiAuthAsync auth, IVkApi api, ICustomSectionsService customSectionsService, IDeviceIdStore deviceIdStore, ITokenRefreshHandler tokenRefreshHandler, IRestClient restClient)
        {
            this.vkApi = vkApi;
            this.apiInvoke = apiInvoke;
            this.tokenStore = tokenStore;
            this.auth = auth;
            _api = api;
            _customSectionsService = customSectionsService;
            _deviceIdStore = deviceIdStore;
            _tokenRefreshHandler = tokenRefreshHandler;
            _restClient = restClient;


            var ver = vkApiVersion.Split('.');
            versionManager.SetVersion(int.Parse(ver[0]), int.Parse(ver[1]));

            var log = LogManager.Setup().GetLogger("Common");

            if (logger == null) this.logger = log;
            else this.logger = logger;
        }

        public async Task<string> AuthAsync(string login, string password, Func<string> twoFactorAuth)
        {
            try
            {
                logger.Info("Invoke auth with login and password");

                await auth.AuthorizeAsync(new ApiAuthParams()
                {
                    Login = login,
                    Password = password,
                    TwoFactorAuthorization = twoFactorAuth
                });


                var user = await vkApi.Users.GetAsync(new List<long>());
                _api.UserId = user[0].Id;
                IsAuth = true;

                logger.Info($"User '{user[0].Id}' successful sign in");


                return tokenStore.Token;
            }catch(Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }
           
        }

        public async Task SetTokenAsync(string token)
        {
            try
            {
                logger.Info("Set user token");

                await auth.AuthorizeAsync(new ApiAuthParams()
                {
                    AccessToken = token
                });

                try
                {
                    var user = await vkApi.Users.GetAsync(new List<long>());
                    _api.UserId = user[0].Id;
                    logger.Info($"User '{user[0].Id}' successful sign in");
                }
                catch (VkApiMethodInvokeException e) when (e.ErrorCode == 1117) // token has expired
                {
                    if (await _tokenRefreshHandler.RefreshTokenAsync(token) is null)
                        throw;
                }

                IsAuth = true;
            }catch(Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }
           

        }
        private readonly JsonSerializerOptions _jsonSerializerOptions = new(JsonSerializerDefaults.Web);
        public async Task<List<Audio>> GetStreamMixAudios(
            string mixId = "common",
            int append = 0,
            int count = 50,
            ImmutableDictionary<string, ImmutableArray<string>>? options = null,
            string? promptEvents = null,
            string? refParam = null,
            string? entityId = null)
        {
            try
            {
                var parameters = new VkParameters
                {
                    {"extended", "1"},
                    {"device_id", await _deviceIdStore.GetDeviceIdAsync()},
                    {"mix_id", mixId},
                    {"append", append},
                    {"count", count}
                };

                // Добавляем options, если не null
                if (options != null)
                {
                    parameters.Add("options", System.Text.Json.JsonSerializer.Serialize(options, _jsonSerializerOptions));
                }

                // Добавляем prompt_events, если не null
                if (!string.IsNullOrEmpty(promptEvents))
                {
                    parameters.Add("prompt_events", promptEvents);
                }

                // Добавляем ref, если не null
                if (!string.IsNullOrEmpty(refParam))
                {
                    parameters.Add("ref", refParam);
                }

                // Добавляем entity_id, если не null
                if (!string.IsNullOrEmpty(entityId))
                {
                    parameters.Add("entity_id", entityId);
                }

                string json = null;
                try
                {
                    json = await apiInvoke.InvokeAsync("audio.getStreamMixAudios", parameters);
                }
                catch (Exception ex)
                {
                    logger.Warn($"audio.getStreamMixAudios invoke failed: {ex.Message}");
                }

                if (!string.IsNullOrEmpty(json))
                {
                    try
                    {
                        var jObj = JObject.Parse(json);
                        var response = jObj["response"];
                        if (response is JArray jArray)
                        {
                            var list = jArray.ToObject<List<Audio>>();
                            if (list != null && list.Count > 0) return list;
                        }
                        else if (response is JObject respObj)
                        {
                            if (respObj["audios"] is JArray audiosArray)
                            {
                                var list = audiosArray.ToObject<List<Audio>>();
                                if (list != null && list.Count > 0) return list;
                            }
                            else if (respObj["items"] is JArray itemsArray)
                            {
                                var list = itemsArray.ToObject<List<Audio>>();
                                if (list != null && list.Count > 0) return list;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        logger.Warn($"audio.getStreamMixAudios parse failed: {ex.Message}");
                    }
                }

                return new List<Audio>();
            }
            catch (Exception ex)
            {
                logger.Error("VK API ERROR in GetStreamMixAudios:");
                logger.Error(ex, ex.Message);
                return new List<Audio>();
            }
        }


        public async Task<ResponseData> GetAudioCatalogAsync(string url = null)
        {
            try
            {
                logger.Info("Invoke 'catalog.getAudio' ");

                var parameters = new VkParameters
                {
                    
                    {"extended", "1"},
                    
                    {"device_id", await _deviceIdStore.GetDeviceIdAsync()}
                };

                if(url != null)
                {
                    parameters.Add("url", url);
                }

                var json = await apiInvoke.InvokeAsync("catalog.getAudio", parameters);
                logger.Debug("RESULT OF 'catalog.getAudio'" + json);

                var model = JsonConvert.DeserializeObject<ResponseData>(json);

                logger.Info("Successful invoke 'catalog.getAudio' ");

                return model.Process();
            }catch(Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }
            

        }

        public async ValueTask<ResponseData> GetSectionAsync(string sectionId, string startFrom = null)
        {
            try
            {
                var model = await _customSectionsService.HandleSectionRequest(sectionId, startFrom);

                if (model != null)
                    return model;
                
                logger.Info($"Invoke 'catalog.getSection' with sectionId = '{sectionId}' ");

                var parameters = new VkParameters
                {
                    
                    {"extended", "1"},
                    
                    {"device_id", await _deviceIdStore.GetDeviceIdAsync()},
                    {"section_id", sectionId },
                    {"need_blocks", 1 },
                };

                if (startFrom != null) parameters.Add("start_from", startFrom);


                var json = await apiInvoke.InvokeAsync("catalog.getSection", parameters);
                logger.Debug("RESULT OF 'catalog.getSection'" + json);





                model = JsonConvert.DeserializeObject<ResponseData>(json);

                logger.Info("Successful invoke 'catalog.getSection' ");
                var a = model.Process();

                return a;
            }catch (Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }
        }

        public async Task<ResponseData> GetBlockItemsAsync(string blockId)
        {
            try
            {
                logger.Info($"Invoke 'catalog.getBlockItems' with blockId = '{blockId}' ");

                var parameters = new VkParameters
                {
                    
                    {"extended", "1"},
                    {"device_id", await _deviceIdStore.GetDeviceIdAsync()},
                    
                    {"block_id", blockId },
                };


                var json = await apiInvoke.InvokeAsync("catalog.getBlockItems", parameters);
                logger.Debug("RESULT OF 'catalog.getBlockItems'" + json);


                var model = JsonConvert.DeserializeObject<ResponseData>(json);

                logger.Info("Successful invoke 'catalog.getBlockItems' ");

                return model.Process();
            }catch(Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }
        }

        public async Task<ResponseData> GetAudioSearchAsync(string query = null, string context= null)
        {
            try
            {
                logger.Info($"Invoke 'catalog.getAudioSearch' with query = '{query}' ");

                var parameters = new VkParameters
                {
                    
                    {"extended", "1"},
                    
                    {"device_id", await _deviceIdStore.GetDeviceIdAsync()},
                };

                if (query != null)
                {
                    parameters.Add("query", query);
                }
                else parameters.Add("need_blocks", "1");
                if (context != null) parameters.Add("context", context);


                var json = await apiInvoke.InvokeAsync("catalog.getAudioSearch", parameters);
                logger.Debug("RESULT OF 'catalog.getAudioSearch'" + json);


                var model = JsonConvert.DeserializeObject<ResponseData>(json);
                logger.Info("Successful invoke 'catalog.getAudioSearch' ");

                return model.Process();
            }catch(Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }
        }

        public async Task<ResponseData> GetAudioArtistAsync(string artistId)
        {
            try
            {
                logger.Info($"Invoke 'catalog.getAudioArtist' with artistId = '{artistId}' ");

                var parameters = new VkParameters
                {
                    
                    {"extended", "1"},
                    
                    {"device_id", await _deviceIdStore.GetDeviceIdAsync()},
                    {"artist_id", artistId}

                };


                var json = await apiInvoke.InvokeAsync("catalog.getAudioArtist", parameters);
                logger.Debug("RESULT OF 'catalog.getAudioArtist'" + json);


                var model = JsonConvert.DeserializeObject<ResponseData>(json);

                logger.Info("Successful invoke 'catalog.getAudioArtist' ");


                return model.Process();
            }catch (Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }
        }




        public async Task<ResponseData> GetAudioUser(string userId)
        {
            try
            {
                logger.Info($"Invoke 'catalog.getAudio' with artistId = '{userId}' ");

                var parameters = new VkParameters
                {
                    {"extended", "1"},
                    {"device_id", await _deviceIdStore.GetDeviceIdAsync()},
                    {"owner_id", userId}
                };


                var json = await apiInvoke.InvokeAsync("catalog.getAudio", parameters);
                logger.Debug("RESULT OF 'catalog.getAudio'" + json);


                var model = JsonConvert.DeserializeObject<ResponseData>(json);

                logger.Info("Successful invoke 'catalog.getAudio' ");


                return model.Process();
            }
            catch (Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }
        }



        public async Task<ResponseData> GetAudioCuratorAsync(string curatorId, string url)
        {
            try
            {
                logger.Info($"Invoke 'catalog.getAudioCurator' with curatorId = '{curatorId}' ");

                var parameters = new VkParameters
                {
                    
                    {"extended", "1"},
                    {"device_id", await _deviceIdStore.GetDeviceIdAsync()},
                    
                    {"curator_id", curatorId},
                    {"url", url}
                };


                var json = await apiInvoke.InvokeAsync("catalog.getAudioCurator", parameters);
                logger.Debug("RESULT OF 'catalog.getAudioCurator'" + json);


                var model = JsonConvert.DeserializeObject<ResponseData>(json);

                logger.Info("Successful invoke 'catalog.getAudioCurator' ");


                return model.Process();
            }catch(Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }
        }

        public async Task<ResponseData> GetPlaylistAsync(int count, long albumId, string accessKey, long ownerId, int offset = 0, int needOwner = 1)
        {
            try
            {
                logger.Info($"Invoke 'execute.getPlaylist' with albumId = '{albumId}' ");

                var parameters = new VkParameters
                {
                    {"v", vkApiVersion },

                    {"lang", "ru"},
                    {"audio_count", count },
                    {"need_playlist", 1 },
                    {"owner_id", ownerId},
                    {"access_key", accessKey},
                    {"func_v", 10 },
                    {"id", albumId},
                    {"audio_offset", offset },
                    
                    {"count", "10"},
                    {"need_owner", needOwner }
                };

                var json  = await apiInvoke.InvokeAsync("execute.getPlaylist", parameters);
                logger.Debug("RESULT OF 'execute.getPlaylist'" + json);


                var model = JsonConvert.DeserializeObject<ResponseData>(json);

                logger.Info("Successful invoke 'execute.getPlaylist' ");


                return model.Process();
            }catch(Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }

        }

        private void LogAudioAction(string msg)
        {
            try
            {
                var dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Velox");
                if (!System.IO.Directory.Exists(dir)) System.IO.Directory.CreateDirectory(dir);
                var file = System.IO.Path.Combine(dir, "audio_actions.log");
                System.IO.File.AppendAllText(file, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [VkService] {msg}{Environment.NewLine}");
            }
            catch { }
        }

        public async Task<long?> AudioAddAsync(long audioId, long ownerId, string accessKey = null, string trackCode = null)
        {
            LogAudioAction($"audio.add START: audioId={audioId}, ownerId={ownerId}, accessKey='{accessKey}', trackCode='{trackCode}'");
            try
            {
                logger.Info($"Invoke 'audio.add' with audioId = '{audioId}' and ownerId = '{ownerId}' and accessKey = '{accessKey}' ");

                var parameters = new VkParameters
                {
                    {"audio_id", audioId},
                    {"owner_id", ownerId}
                };

                if (!string.IsNullOrEmpty(accessKey))
                {
                    parameters.Add("access_key", accessKey);
                }

                if (!string.IsNullOrEmpty(trackCode))
                {
                    parameters.Add("track_code", trackCode);
                }

                var json = await apiInvoke.InvokeAsync("audio.add", parameters);
                LogAudioAction($"audio.add SUCCESS: response='{json}'");
                logger.Debug("RESULT OF 'audio.add'" + json);
                logger.Info("Successful invoke 'audio.add' ");

                if (long.TryParse(json, out long newId))
                {
                    return newId;
                }

                return 1;
            }
            catch (Exception ex)
            {
                LogAudioAction($"audio.add ERROR: {ex.GetType().Name}: {ex.Message}");
                logger.Error("VK API ERROR in AudioAddAsync:");
                logger.Error(ex, ex.Message);
                System.Diagnostics.Debug.WriteLine($"[VkService] AudioAddAsync error: {ex}");
                return null;
            }
        }

        public async Task AudioDeleteAsync(long audioId, long ownerId)
        {
            LogAudioAction($"audio.delete START: audioId={audioId}, ownerId={ownerId}");
            try
            {
                logger.Info($"audio.delete' with audioId = '{audioId}' and ownerId = '{ownerId}' ");

                var parameters = new VkParameters
                {
                    {"audio_id", audioId},
                    {"owner_id", ownerId}
                };

                var json = await apiInvoke.InvokeAsync("audio.delete", parameters);
                LogAudioAction($"audio.delete SUCCESS: response='{json}'");
                logger.Debug("RESULT OF 'audio.delete'" + json);
                logger.Info("Successful invoke 'audio.delete' ");
            }
            catch (Exception ex)
            {
                LogAudioAction($"audio.delete ERROR: {ex.GetType().Name}: {ex.Message}");
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }
        }

        public async Task<bool> AudioRestoreAsync(long audioId, long ownerId)
        {
            LogAudioAction($"audio.restore START: audioId={audioId}, ownerId={ownerId}");
            try
            {
                logger.Info($"Invoke 'audio.restore' with audioId = '{audioId}' and ownerId = '{ownerId}' ");

                var parameters = new VkParameters
                {
                    {"audio_id", audioId},
                    {"owner_id", ownerId}
                };

                var json = await apiInvoke.InvokeAsync("audio.restore", parameters);
                LogAudioAction($"audio.restore SUCCESS: response='{json}'");
                logger.Debug("RESULT OF 'audio.restore'" + json);
                logger.Info("Successful invoke 'audio.restore' ");
                return true;
            }
            catch (Exception ex)
            {
                LogAudioAction($"audio.restore ERROR: {ex.GetType().Name}: {ex.Message}");
                logger.Error("VK API ERROR in AudioRestoreAsync:");
                logger.Error(ex, ex.Message);
                return false;
            }
        }

        public async Task<User> GetCurrentUserAsync()
        {
            try
            {
                var users = await vkApi.Users.GetAsync(new List<long>(), ProfileFields.Photo200);
                var currentUser = users?.FirstOrDefault();
                return currentUser;
            }catch(Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }
           
        }

        public async Task<User> GetUserAsync(long userId)
        {
            try
            {
                var users = await vkApi.Users.GetAsync(new List<long> { userId }, ProfileFields.Photo200);
                var currentUser = users?.FirstOrDefault();
                return currentUser;
            }catch (Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }
           
        }

        public async Task<Owner> OwnerAsync(long ownerId)
        {
            try
            {
                if (ownerId > 0)
                {
                    var users = await vkApi.Users.GetAsync(new List<long>() { ownerId });
                    var user = users?.FirstOrDefault();
                    if (user != null)
                    {
                        var owner = new Owner()
                        {
                            Id = user.Id,
                            Name = user.LastName + " " + user.FirstName
                        };
                        return owner;
                    }
                    else return null;
                }
                else
                {
                    ownerId *= (-1);
                    var groups = await vkApi.Groups.GetByIdAsync(new List<string>() { ownerId.ToString() }, "",
                        GroupsFields.Description);
                    var group = groups?.FirstOrDefault();
                    if (group != null)
                    {
                        var owner = new Owner()
                        {
                            Id = ownerId,
                            Name = group.Name,
                        };
                        return owner;
                    }
                    else return null;
                }
            }catch (Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }
            

        }

        public async Task<JObject> AddPlaylistAsync(long playlistId, long ownerId, string accessKey)
        {
            try
            {
                logger.Info($"audio.followPlaylist' with playlistId = '{playlistId}' and ownerId = '{ownerId}' and accessKey = {accessKey} ");

                var parameters = new VkParameters
                {
                    
                    
                    {"playlist_id", playlistId},
                    {"owner_id", ownerId},
                    
                };

                if (accessKey != null) parameters.Add("access_key", accessKey);

                var json = JObject.Parse((await apiInvoke.InvokeAsync("audio.followPlaylist", parameters)));



    
                logger.Info("Successful invoke 'audio.followPlaylist' ");
                return json;
            }
            catch(Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }
            

        }

        public async Task<bool> DeletePlaylistAsync(long playlistId, long ownerId)
        {
            try
            {
                var result = await vkApi.Audio.DeletePlaylistAsync(ownerId, playlistId);
                return result;

            }catch(Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }
        }

        public async Task<ResponseData> AudioGetAsync(long? playlistId, long? ownerId, string? assessKey, long offset = 0, long count = 100)
        {
            try
            {
                logger.Info($"invoke 'audio.get' with playlistId = '{playlistId}' and ownerId = '{ownerId}' and accessKey = {assessKey} ");


                var parameters = new VkParameters
                {
                    
                    
                    {"offset", offset },
                    {"count", count }
                };

                if(playlistId != null)
                {
                    parameters.Add("playlist_id", playlistId);
                }

                if (ownerId != null)
                {
                    parameters.Add("owner_id", ownerId);
                }

                if (assessKey != null)
                {
                    parameters.Add("access_key", assessKey);
                }


                var json = await apiInvoke.InvokeAsync("audio.get", parameters);

                logger.Debug("RESULT OF 'audio.get'" + json);


                var model = JsonConvert.DeserializeObject<ResponseData>(json);

                logger.Info("Successful invoke 'audio.get' ");

                return model;
                //vkApi.Audio.GetAsync(new VkNet.Model.RequestParams.AudioGetParams() { })
            }catch(Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }


        }

        /// <summary>
        /// Пакетно получает треки по списку смещений через VK execute (до 20 запросов за 1 HTTP-вызов).
        /// </summary>
        public async Task<Dictionary<long, MusicX.Core.Models.Audio>> AudioGetOffsetsBatchAsync(
            long? playlistId, long? ownerId, string? accessKey, IReadOnlyList<long> offsets)
        {
            var result = new Dictionary<long, MusicX.Core.Models.Audio>();
            var distinct = offsets?.Where(o => o >= 0).Distinct().ToList() ?? new List<long>();
            if (distinct.Count == 0) return result;

            const int chunkSize = 20;
            for (int start = 0; start < distinct.Count; start += chunkSize)
            {
                var chunk = distinct.Skip(start).Take(chunkSize).ToList();
                try
                {
                    var sb = new StringBuilder();
                    sb.Append("var r=[];var a;");
                    foreach (var off in chunk)
                    {
                        sb.Append("a=API.audio.get({");
                        if (playlistId != null) sb.Append($"\"playlist_id\":{playlistId.Value},");
                        if (ownerId != null) sb.Append($"\"owner_id\":{ownerId.Value},");
                        if (!string.IsNullOrEmpty(accessKey)) sb.Append($"\"access_key\":{JsonConvert.ToString(accessKey)},");
                        sb.Append($"\"offset\":{off},\"count\":1}}).items;");
                        sb.Append("if(a&&a.length>0){r.push(a[0]);}else{r.push(null);}");
                    }
                    sb.Append("return r;");

                    var parameters = new VkParameters { { "code", sb.ToString() } };
                    var json = await apiInvoke.InvokeAsync("execute", parameters);
                    var token = JToken.Parse(json);
                    var arr = (token as JArray) ?? (token["response"] as JArray);

                    for (int i = 0; i < chunk.Count && arr != null && i < arr.Count; i++)
                    {
                        if (arr[i] != null && arr[i]!.Type == JTokenType.Object)
                        {
                            var audio = arr[i]!.ToObject<MusicX.Core.Models.Audio>();
                            if (audio != null)
                            {
                                result[chunk[i]] = audio;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    logger.Warn($"AudioGetOffsetsBatchAsync execute fallback: {ex.Message}");
                    using var sem = new SemaphoreSlim(4);
                    var tasks = chunk.Select(async off =>
                    {
                        await sem.WaitAsync();
                        try
                        {
                            var resp = await AudioGetAsync(playlistId, ownerId, accessKey, off, 1);
                            var item = resp?.Items?.FirstOrDefault();
                            if (item != null)
                            {
                                lock (result) result[off] = item;
                            }
                        }
                        catch { }
                        finally { sem.Release(); }
                    }).ToArray();
                    await Task.WhenAll(tasks);
                }
            }

            return result;
        }

        public async Task<ResponseData> ReplaceBlockAsync(string replaceId)
        {
            try
            {
                logger.Info($"invoke 'catalog.replaceBlocks' with replaceId = {replaceId} ");

                var parameters = new VkParameters
                {
                    
                    {"device_id", await _deviceIdStore.GetDeviceIdAsync()},
                    
                    {"replacement_ids", replaceId},
                };



                var json = await apiInvoke.InvokeAsync("catalog.replaceBlocks", parameters);

                logger.Debug("RESULT OF 'catalog.replaceBlocks'" + json);


                var model = JsonConvert.DeserializeObject<ResponseData>(json);

                logger.Info("Successful invoke 'catalog.replaceBlocks' ");


                return model.Process();
            }catch(Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }
        }

        public async Task StatsTrackEvents(List<TrackEvent> obj)
        {
            try
            {
                logger.Info($"invoke 'stats.trackEvents' ");

                var stats = JsonConvert.SerializeObject(obj);
                var parameters = new VkParameters
                {
                    
                    {"device_id", await _deviceIdStore.GetDeviceIdAsync()},
                    
                    {"events", stats},
                };

                Debug.WriteLine($"SEND stats.trackEvents : {stats}");

                var json = await apiInvoke.InvokeAsync("stats.trackEvents", parameters);

                logger.Info("Successful invoke 'stats.trackEvents' ");
            }catch(Exception ex)
            {
                Debug.Fail(ex.Message, ex.StackTrace);
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }
        }

        public async Task FollowCurator(long curatorId)
        {
            try
            {
                logger.Info($"invoke 'audio.followCurator' with curatorId = {curatorId} ");

                var parameters = new VkParameters
                {
                    
                    {"device_id", await _deviceIdStore.GetDeviceIdAsync()},
                    
                    {"curator_id", curatorId},
                };


                var json = await apiInvoke.InvokeAsync("audio.followCurator", parameters);

                logger.Debug("RESULT OF 'audio.followCurator'" + json);
            }
            catch (Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }
        }

        public async Task UnfollowCurator(long curatorId)
        {
            try
            {
                logger.Info($"invoke 'audio.unfollowCurator' with curatorId = {curatorId} ");

                var parameters = new VkParameters
                {
                    
                    {"device_id", await _deviceIdStore.GetDeviceIdAsync()},
                    
                    {"curator_id", curatorId},
                };


                var json = await apiInvoke.InvokeAsync("audio.unfollowCurator", parameters);

                logger.Debug("RESULT OF 'audio.unfollowCurator'" + json);
            }
            catch (Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }

        }

        public async Task FollowArtist(string artistId, string referenceId)
        {
            try
            {
                logger.Info($"invoke 'audio.followArtist' with curatorId = {artistId} ");

                var parameters = new VkParameters
                {
                    
                    {"device_id", await _deviceIdStore.GetDeviceIdAsync()},
                    
                    {"artist_id", artistId},
                    {"ref", referenceId},
                };


                var json = await apiInvoke.InvokeAsync("audio.followArtist", parameters);

                logger.Debug("RESULT OF 'audio.followArtist'" + json);
            }
            catch (Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }
        }

        public async Task UnfollowArtist(string artistId, string referenceId)
        {
            try
            {
                logger.Info($"invoke 'audio.unfollowArtist' with curatorId = {artistId} ");

                var parameters = new VkParameters
                {
                    
                    {"device_id", await _deviceIdStore.GetDeviceIdAsync()},
                    
                    {"artist_id", artistId},
                    {"ref", referenceId},
                };


                var json = await apiInvoke.InvokeAsync("audio.unfollowArtist", parameters);

                logger.Debug("RESULT OF 'audio.unfollowArtist'" + json);
            }
            catch (Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }

        }

        public async Task<RestrictionPopupData> AudioGetRestrictionPopup(string trackCode, string audio)
        {
            try
            {
                logger.Info($"invoke 'audio.getRestrictionPopup' with trackCode= {trackCode} and audio = {audio} ");

                var parameters = new VkParameters
                {
                    
                    {"device_id", await _deviceIdStore.GetDeviceIdAsync()},
                    
                    {"track_code", trackCode},
                    {"audio_id", audio }
                };


                var json = await apiInvoke.InvokeAsync("audio.getRestrictionPopup", parameters);

                var model = JsonConvert.DeserializeObject<RestrictionPopupData>(json);


                logger.Debug("RESULT OF 'audio.getRestrictionPopup'" + json);

                return model;
            }
            catch (Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }

        }

        public async Task<ResponseData> GetPodcastsAsync(string url = null)
        {
            try
            {
                logger.Info($"Invoke 'catalog.getPodcasts' with curatorId ");

                var parameters = new VkParameters
                {
                    
                    {"extended", "1"},
                    {"device_id", await _deviceIdStore.GetDeviceIdAsync()},
                    
                    {"url", url},
                };


                var json = await apiInvoke.InvokeAsync("catalog.getPodcasts", parameters);
                logger.Debug("RESULT OF 'catalog.getPodcasts'" + json);


                var model = JsonConvert.DeserializeObject<ResponseData>(json);

                logger.Info("Successful invoke 'catalog.getAudioCurator' ");


                return model.Process();
            }
            catch (Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }
        }

        public async Task<ResponseData> SectionHomeAsync()
        {
            var code = "var catalogs = API.catalog.getAudio({\"need_blocks\": 0}).catalog.sections;return API.catalog.getSection({\"need_blocks\": 1, \"section_id\": catalogs[0].id});";

            var parameters = new VkParameters
                {
                    
                    {"extended", "1"},
                    {"device_id", await _deviceIdStore.GetDeviceIdAsync()},
                    
                    {"code", code},
                };


            var json = await apiInvoke.InvokeAsync("execute", parameters);


            var model = JsonConvert.DeserializeObject<ResponseData>(json);

            logger.Debug("RESULT OF 'execute'" + json);

            return model.Process();
        }

        public async Task<ResponseData> GetRecommendationsAudio(string audio)
        {
            try
            {
                var parameters = new VkParameters
                {
                    
                    {"device_id", await _deviceIdStore.GetDeviceIdAsync()},
                    
                    {"target_audio", audio},
                };


                var json = await apiInvoke.InvokeAsync("audio.getRecommendations", parameters);


                var model = JsonConvert.DeserializeObject<ResponseData>(json);

                return model;
            }catch (Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }
          
        }

        public async Task SetBroadcastAsync(Audio? audio)
        {
            try
            {
                if (audio is null)
                {
                    await vkApi.Audio.SetBroadcastAsync();
                     return;
                }

                await vkApi.Audio.SetBroadcastAsync(audio.OwnerId + "_" + audio.Id + "_" + audio.AccessKey);
            }
            catch (Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }
        }

        public async Task<List<Playlist>> GetPlaylistsAsync(long ownerId)
        {
            try
            {
                var parameters = new VkParameters
                {
                    
                    {"device_id", await _deviceIdStore.GetDeviceIdAsync()},
                    
                    {"owner_id", ownerId},
                    {"count", 100}

                };


                var json = await apiInvoke.InvokeAsync("audio.getPlaylists", parameters);


                var model = JsonConvert.DeserializeObject<OldResponseData<Playlist>>(json);

                return model.Items;
            }
            catch (Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }
        }


        public async Task AddToPlaylistAsync(Audio audio, long ownerId, long playlistId)
        {
            try
            {
                var audioId = audio.OwnerId + "_" + audio.Id;
                await vkApi.Audio.AddToPlaylistAsync(ownerId, playlistId, new List<string>() { audioId });
            }catch(Exception ex)
             {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }
         }

        public async Task<long> CreatePlaylistAsync(long ownerId, string title, string description, IEnumerable<Audio> tracks)
        {
            try
            {
                var audios = tracks.Select(t => t.OwnerId + "_" + t.Id).ToList();

                var result = await vkApi.Audio.CreatePlaylistAsync(ownerId, title, description, audios);

                return result.Id;
            }catch (Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }
        }

        public async Task DeletePlayListCoveAsync(long ownerId, long id)
        {
            try
            {
                var parameters = new VkParameters
                {

                    {"device_id", await _deviceIdStore.GetDeviceIdAsync()},
                    { "v", 5.143},
                    {"owner_id", ownerId},
                    {"playlist_id", id}
                };


                var json = await apiInvoke.InvokeAsync("audio.deletePlaylistCoverPhoto", parameters);

            }
            catch (Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }
        }
        public async Task SetPlaylistCoverAsync(long ownerId, long playlistId, string hash, string photo)
        {
            try
            {
                var parameters = new VkParameters
                {
                    
                    {"device_id", await _deviceIdStore.GetDeviceIdAsync()},
                    { "v", 5.143},
                    {"owner_id", ownerId},

                    {"hash", hash},
                    {"photo", photo}
                };


                var json = await apiInvoke.InvokeAsync("audio.setPlaylistCoverPhoto", parameters);

            }
            catch (Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }
        }

        public async Task<string?> GetPlaylistCoverUploadServerAsync(long ownerId, long playlistId)
        {
            try
            {
                var parameters = new VkParameters
                {
                    
                    {"device_id", await _deviceIdStore.GetDeviceIdAsync()},
                    { "v", 5.143},
                    {"owner_id", ownerId},
                    {"playlist_id", playlistId},
                };

                var json = await apiInvoke.InvokeAsync("photos.getAudioPlaylistCoverUploadServer", parameters);
                var js = JObject.Parse(json);



                return js["upload_url"].ToString() ;
            }
            catch(Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }   
        }

        public async Task<UploadPhotoToServer> UploadPhotoToServer(string uploadUrl, string path)
        {
            using var httpClient = new HttpClient();
            using (var stream = File.OpenRead(path))
            {
                var content = new MultipartFormDataContent();
                var streamContent = new StreamContent(stream);
                streamContent.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
                content.Add(streamContent, "photo", Path.GetFileName(path));

                var response = await httpClient.PostAsync(uploadUrl, content).ConfigureAwait(false);

                var result = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

                var data = JsonConvert.DeserializeObject<UploadPhotoToServer>(result);

                return data;

            }
        }


        public async Task EditPlaylistAsync(long ownerId, int playlistId, string title, string description, List<Audio> tracks)
        {
            try
            {
                var audios = tracks.Select(t => t.OwnerId + "_" + t.Id);

                var result = await vkApi.Audio.EditPlaylistAsync(ownerId, playlistId, title, description, audios);

            }
            catch (Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }
        }

        public async Task<BoomToken> GetBoomToken()
        {
            var uuid = Guid.NewGuid();

            try
            {
                var parameters = new VkParameters
                {

                    {"device_id", await _deviceIdStore.GetDeviceIdAsync()},
                    {"app_id", 6767438 },
                    {"app_id", 6767438 },
                    {"timestamp", DateTimeOffset.Now.ToUnixTimeSeconds() },
                    {"app_secret", "ppBOmwQYYOMGulmaiPyK" },
                    {"package", "com.uma.musicvk" },
                    {"uuid", uuid.ToString() },
                    {"digest_hash", "2D0D1nXbs2cX1/Q8wFkyv93NHts="}
                };

                var json = await apiInvoke.InvokeAsync("auth.getCredentialsForService", parameters);

                var result = JsonConvert.DeserializeObject<List<BoomToken>>(json);

                var model = result.FirstOrDefault();

                if(model != null)
                {
                    model.Uuid = uuid.ToString();
                }

                return model;
            }
            catch (Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }
        }

        public async Task FollowOwner(long ownerId)
        {
            try
            {
                logger.Info($"Invoke 'audio.followOwner' with ownerId ");
                var parameters = new VkParameters
                {
                    
                    {"device_id", await _deviceIdStore.GetDeviceIdAsync()},
                    
                    {"owner_id", ownerId},
                };

                var json = await apiInvoke.InvokeAsync("audio.followOwner", parameters);
                logger.Debug("RESULT OF 'audio.followOwner'" + json);
                
                logger.Info("Successful invoke 'audio.followOwner' ");
            }
            catch(Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }   
        }
        
        public async Task UnfollowOwner(long ownerId)
        {
            try
            {
                logger.Info($"Invoke 'audio.unfollowOwner' with ownerId ");
                var parameters = new VkParameters
                {
                    
                    {"device_id", await _deviceIdStore.GetDeviceIdAsync()},
                    
                    {"owner_id", ownerId},
                };

                var json = await apiInvoke.InvokeAsync("audio.unfollowOwner", parameters);
                logger.Debug("RESULT OF 'audio.unfollowOwner'" + json);
                
                logger.Info("Successful invoke 'audio.unfollowOwner' ");
            }
            catch(Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }   
        }

        public async Task<Lyrics> GetLyrics(string audioId)
        {
            try
            {
                logger.Info($"Invoke 'audio.getLyrics' with audioId  {audioId}");
                var parameters = new VkParameters
                {

                    {"device_id", await _deviceIdStore.GetDeviceIdAsync()},

                    {"audio_id", audioId},
                };

                var json = await apiInvoke.InvokeAsync("audio.getLyrics", parameters);
                logger.Debug("RESULT OF 'audio.getLyrics'" + json);

                var model = JsonConvert.DeserializeObject<Lyrics>(json);

                logger.Info("Successful invoke 'audio.getLyrics' ");

                return model;
            }
            catch (Exception ex)
            {
                logger.Error("VK API ERROR:");
                logger.Error(ex, ex.Message);
                throw;
            }
        }
        public async Task<AppLaunchParamsResponse> GetMiniAppLaunchParams(long appId)
        {
            var parameters = new VkParameters
            {
                {"device_id", await _deviceIdStore.GetDeviceIdAsync()},
                {"mini_app_id", appId},
                {"referer", "recs"}
            };

            try
            {
                var model = await apiInvoke.CallAsync<AppLaunchParamsResponse>("apps.getAppLaunchParams",
                    parameters);

                return model;
            }
            catch (Exception e)
            {
                logger.Error(e);
                throw;
            }
        }

        public async Task<CredentialResponse> GetMiniAppCredentialToken(string sourceUrl, string scope)
        {
            var parameters = new VkParameters
            {
                {"device_id", await _deviceIdStore.GetDeviceIdAsync()},
                {"display", "android"},
                {"scope", scope},
                {"response_type", "token"},
                {"redirect_uri", "https://oauth.vk.ru/blank.html"},
                {"client_id", 52384530},
                {"source_url", sourceUrl},
                {"https", true},
                {"v", vkApiVersion},
                {"access_token", _api.Token}
            };

            try
            {
                var response = await _restClient.PostAsync(new("https://api.vk.ru/oauth/authorize"), parameters, Encoding.UTF8);

                if (!response.ResponseUri.Fragment.StartsWith("#access_token="))
                    throw new VkApiException("Access token not found");

                var query = Url.ParseQueryString("?" + response.ResponseUri.Fragment[1..]);
                return new CredentialResponse(query["access_token"]);
            }
            catch (Exception e)
            {
                logger.Error(e);
                throw;
            }
        }
    }
}
