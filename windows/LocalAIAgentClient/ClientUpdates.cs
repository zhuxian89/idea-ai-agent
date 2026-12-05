using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading.Tasks;

namespace LocalAIAgentClient
{
    internal static class ClientUpdates
    {
        private const string Repository = "zhuxian89/local-ai-agent";
        private const string TagPrefix = "windows-client-v";
        private const int PageSize = 100;

        [DataContract]
        private sealed class Release
        {
            [DataMember] public string tag_name { get; set; }
            [DataMember] public bool draft { get; set; }
            [DataMember] public Asset[] assets { get; set; }
        }

        [DataContract]
        private sealed class Asset
        {
            [DataMember] public string name { get; set; }
            [DataMember] public string state { get; set; }
        }

        internal static Uri ReleasePage(Version version) =>
            new Uri($"https://github.com/{Repository}/releases/tag/{TagPrefix}{version}");

        internal static async Task<Version> FindAsync(HttpClient http, Version installed)
        {
            var latest = installed;
            var serializer = new DataContractJsonSerializer(typeof(Release[]));
            for (int page = 1; ; page++) {
                var url = $"https://api.github.com/repos/{Repository}/releases?per_page={PageSize}&page={page}";
                using (var response = await http.GetAsync(url).ConfigureAwait(false)) {
                    response.EnsureSuccessStatusCode();
                    using (var data = await response.Content.ReadAsStreamAsync().ConfigureAwait(false)) {
                        var releases = (Release[])serializer.ReadObject(data) ?? throw new InvalidDataException("GitHub 未返回发布列表。");
                        foreach (var release in releases) {
                            if (release.draft || release.tag_name?.StartsWith(TagPrefix, StringComparison.Ordinal) != true) continue;
                            var suffix = release.tag_name.Substring(TagPrefix.Length);
                            if (!Version.TryParse(suffix, out var version) || version.Build < 0 || version.Revision >= 0 ||
                                suffix != version.ToString() || version <= latest) continue;
                            var name = $"LocalAIAgentClient-{version}-windows-x64-setup.exe";
                            if (release.assets?.Any(a => a.name == name && a.state == "uploaded") == true) latest = version;
                        }
                        if (releases.Length < PageSize) return latest > installed ? latest : null;
                    }
                }
            }
        }
    }
}
