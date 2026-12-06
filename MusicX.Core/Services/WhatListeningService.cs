using Newtonsoft.Json;
using MusicX.Core.Models;

namespace MusicX.Core.Services
{
    public class WhatListeningService : IWhatListeningService
    {
        public WhatListeningService(HttpClient httpClient)
        {
        }

        public Task<List<ListeningItem>> GetWhatListeningAsync()
        {
            return Task.FromResult(new List<ListeningItem>());
        }
    }
}