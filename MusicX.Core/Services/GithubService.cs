using System.Net.Http.Json;
using MusicX.Core.Models.Github;
using NLog;

namespace MusicX.Core.Services
{
    public class GithubService
    {
        public GithubService(Logger logger)
        {
        }

        public Task<Release> GetLastRelease()
        {
            return Task.FromResult<Release>(null);
        }

        public Task<Release> GetReleaseByTag(string tag)
        {
            return Task.FromResult<Release>(null);
        }
    }
}
