using System;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace SeamlessMice
{
    internal static class Updates
    {
        private const string Latest = "https://api.github.com/repos/kaiizu/seamless-mice/releases/latest";
        internal const string Releases = "https://github.com/kaiizu/seamless-mice/releases";
        internal static readonly Version Current = typeof(Updates).Assembly.GetName().Version;
        internal static bool Installed { get { return File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "installed.flag")); } }

        [DataContract]
        private sealed class Release
        {
            [DataMember(Name = "tag_name", IsRequired = true)] public string Tag { get; set; }
            [DataMember(Name = "draft", IsRequired = true)] public bool Draft { get; set; }
            [DataMember(Name = "prerelease", IsRequired = true)] public bool Preview { get; set; }
            [DataMember(Name = "assets")] public Asset[] Assets { get; set; }
        }

        [DataContract]
        private sealed class Asset
        {
            [DataMember(Name = "name")] public string Name { get; set; }
            [DataMember(Name = "digest")] public string Digest { get; set; }
        }

        internal sealed class Package
        {
            internal string VersionText, Name, Digest, Url;
        }

        internal static Package Parse(byte[] json, Version current, bool installed)
        {
            Release release;
            using (var input = new MemoryStream(json))
                release = (Release)new DataContractJsonSerializer(typeof(Release)).ReadObject(input);
            Version version;
            if (release == null || release.Draft || release.Preview || String.IsNullOrEmpty(release.Tag) ||
                !Version.TryParse(release.Tag.TrimStart('v'), out version) || version.Build < 0 ||
                version.Revision >= 0 || (release.Tag != "v" + version && release.Tag != version.ToString()))
                throw new InvalidDataException("Unexpected release tag.");
            if (version <= current) return null;
            string name = "SeamlessMice-" + version + (installed ? "-x64.msi" : "-windows-x64.zip");
            foreach (Asset asset in release.Assets ?? Array.Empty<Asset>())
            {
                if (asset == null || asset.Name != name || asset.Digest == null ||
                    asset.Digest.Length != 71 || !asset.Digest.StartsWith("sha256:", StringComparison.Ordinal)) continue;
                string hash = asset.Digest.Substring(7);
                foreach (char c in hash) if (!Uri.IsHexDigit(c)) throw new InvalidDataException("Invalid digest.");
                return new Package { VersionText = version.ToString(), Name = name, Digest = hash,
                    Url = Releases + "/download/" + release.Tag + "/" + name };
            }
            throw new InvalidDataException("Missing release asset or SHA-256.");
        }

        private static async Task<byte[]> Fetch(string url, int limit, int seconds, CancellationToken token)
        {
            using (var client = new HttpClient(new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false }))
            {
                client.DefaultRequestHeaders.UserAgent.ParseAdd("SeamlessMice/" + Current.ToString(3));
                client.Timeout = TimeSpan.FromSeconds(seconds);
                client.MaxResponseContentBufferSize = limit;
                var uri = new Uri(url);
                for (int hop = 0; hop < 3; hop++)
                {
                    using (var response = await client.GetAsync(uri, token).ConfigureAwait(false))
                    {
                        Uri next = response.Headers.Location;
                        if ((int)response.StatusCode >= 300 && (int)response.StatusCode < 400 &&
                            url != Latest && next != null && next.IsAbsoluteUri && next.Scheme == Uri.UriSchemeHttps &&
                            next.IsDefaultPort && next.Host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase))
                        {
                            uri = next;
                            continue;
                        }
                        response.EnsureSuccessStatusCode();
                        return await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    }
                }
                throw new InvalidDataException("Too many redirects.");
            }
        }

        internal static async Task<Package> Check(CancellationToken token)
        {
            byte[] json = await Fetch(Latest, 1024 * 1024, 15, token).ConfigureAwait(false);
            return Parse(json, Current, Installed);
        }

        internal static void Verify(byte[] data, string expected)
        {
            using (var sha = SHA256.Create())
            {
                string hash = BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
                if (!String.Equals(hash, expected, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("SHA-256 mismatch.");
            }
        }

        internal static async Task<string> Download(Package package, CancellationToken token)
        {
            byte[] data = await Fetch(package.Url, 16 * 1024 * 1024, 60, token).ConfigureAwait(false);
            Verify(data, package.Digest);
            token.ThrowIfCancellationRequested();
            string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SeamlessMice", "Updates", Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
            Directory.CreateDirectory(directory);
            string file = Path.Combine(directory, package.Name);
            using (var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                output.Write(data, 0, data.Length);
            return file;
        }
    }
}
