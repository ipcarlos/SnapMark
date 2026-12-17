using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SnapMark.Core;

internal sealed record AppRelease(Version Version, string Notes, long Size, string Digest)
{
    internal string FileName => $"SnapMark-Setup-{Version}.exe";
    internal string Url => $"https://github.com/ipcarlos/SnapMark/releases/download/v{Version}/{FileName}";

    internal string Description(bool spanish)
    {
        var parts = Notes.Split("[es]", 2, StringSplitOptions.None);
        return (spanish && parts.Length == 2 ? parts[1] : parts[0])
            .Replace("[en]", "", StringComparison.OrdinalIgnoreCase).Trim();
    }
}

internal sealed class AppUpdates
{
    internal const string Latest = "https://api.github.com/repos/ipcarlos/SnapMark/releases/latest";
    private const string PublicKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE83IqPi2VUCjcupBBK/yDD0fb5BqzMeidB9ay6Wr9Rq/5dUdEhXlfFgivzE7xIrg9BC1K2E6josaYOI+KzduWmw==";
    private readonly HttpClient _client;
    private readonly string _folder;

    internal AppUpdates(HttpClient client, string folder)
    {
        _client = client;
        _client.DefaultRequestHeaders.UserAgent.ParseAdd($"SnapMark/{App.Version}");
        _folder = folder;
    }

    internal static AppRelease? Parse(string json, Version installed)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.GetProperty("draft").GetBoolean() || root.GetProperty("prerelease").GetBoolean()) return null;
        string? tag = root.GetProperty("tag_name").GetString();
        if (tag == null || !tag.StartsWith('v') || !Version.TryParse(tag[1..], out var version)
            || version.Build < 0 || version.Revision >= 0 || tag != $"v{version}") throw new InvalidDataException();
        if (version <= installed) return null;
        string name = $"SnapMark-Setup-{version}.exe";
        var assets = root.GetProperty("assets").EnumerateArray().ToArray();
        var installer = assets.Single(a => a.GetProperty("name").GetString() == name);
        long size = installer.GetProperty("size").GetInt64();
        var digest = installer.GetProperty("digest").GetString();
        if (size is <= 0 or > 268435456 || digest?.Length != 71 || !digest.StartsWith("sha256:", StringComparison.Ordinal)
            || !digest[7..].All(Uri.IsHexDigit)) throw new InvalidDataException();
        var release = new AppRelease(version, root.GetProperty("body").GetString() ?? "", size, digest[7..].ToLowerInvariant());
        if (installer.GetProperty("browser_download_url").GetString() != release.Url ||
            !assets.Any(a => a.GetProperty("name").GetString() == name + ".sig"
                && a.GetProperty("size").GetInt64() == 64)) throw new InvalidDataException();
        return release;
    }

    internal async Task<AppRelease?> CheckAsync(Version installed, CancellationToken token)
    {
        var release = Parse(await _client.GetStringAsync(Latest, token), installed);
        if (release == null) return null;
        var signature = await _client.GetByteArrayAsync(release.Url + ".sig", token);
        using var key = ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(PublicKey), out _);
        var message = Encoding.UTF8.GetBytes($"SnapMark\n{release.Version}\n{release.Digest}");
        if (!key.VerifyData(message, signature, HashAlgorithmName.SHA256)) throw new CryptographicException();
        return release;
    }

    internal async Task<string> DownloadAsync(AppRelease release, IProgress<long> progress, CancellationToken token)
    {
        Directory.CreateDirectory(_folder);
        string file = Path.Combine(_folder, release.FileName);
        string partial = file + ".part";
        long done = File.Exists(partial) ? new FileInfo(partial).Length : 0;
        if (done >= release.Size) done = 0;
        using var request = new HttpRequestMessage(HttpMethod.Get, release.Url);
        if (done > 0) request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(done, null);
        using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable) File.Delete(partial);
        response.EnsureSuccessStatusCode();
        if (response.StatusCode == HttpStatusCode.OK) done = 0;
        else if (response.StatusCode != HttpStatusCode.PartialContent || response.Content.Headers.ContentRange?.From != done)
            throw new InvalidDataException();
        await using (var input = await response.Content.ReadAsStreamAsync(token))
        await using (var output = new FileStream(partial, done == 0 ? FileMode.Create : FileMode.Append, FileAccess.Write, FileShare.None, 65536, true))
        {
            var buffer = new byte[65536];
            int n;
            while ((n = await input.ReadAsync(buffer, token)) > 0)
            {
                if (done + n > release.Size) throw new InvalidDataException();
                await output.WriteAsync(buffer.AsMemory(0, n), token);
                done += n;
                progress.Report(done);
            }
        }
        if (done != release.Size) throw new IOException();
        using (await VerifyAsync(partial, release, token)) { }
        token.ThrowIfCancellationRequested();
        File.Move(partial, file, true);
        return file;
    }

    internal static async Task<FileStream> VerifyAsync(string file, AppRelease release, CancellationToken token)
    {
        var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true);
        try
        {
            var hash = await SHA256.HashDataAsync(stream, token);
            if (stream.Length != release.Size || !Convert.ToHexString(hash).Equals(release.Digest, StringComparison.OrdinalIgnoreCase))
                throw new CryptographicException();
            return stream;
        }
        catch { stream.Dispose(); throw; }
    }
}
