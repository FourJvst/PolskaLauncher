using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace MinecraftClient;

internal enum LauncherUpdateResult { NotApplicable, UpToDate, Ready }
internal sealed record LauncherUpdateProgress(Version Version, long Downloaded, long Total);

internal static class LauncherUpdater
{
    private const string Repository = "FourJvst/PolskaLauncher";
    private const string AssetName = "ZERO CLIENT.exe";
    private const long MaximumAssetSize = 512L * 1024 * 1024;
    private static readonly Uri LatestRelease = new($"https://api.github.com/repos/{Repository}/releases/latest");
    private static readonly HttpClient Client = CreateClient();
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    internal sealed record ReleaseInfo(
        Version Version, Uri DownloadUrl, long Size, string Digest, string? Name, string? Body, Uri ReleasePageUrl);
    private sealed record PendingUpdate(string Version);

    public static async Task<LauncherUpdateResult> CheckAndDownloadAsync(
        CancellationToken cancellation, HttpClient? client = null, string? executable = null,
        Version? currentVersion = null, string? storageRoot = null,
        IProgress<LauncherUpdateProgress>? progress = null, Action<ReleaseInfo>? releaseFound = null)
    {
        executable ??= SingleFileExecutable();
        if (executable is null) return LauncherUpdateResult.NotApplicable;
        currentVersion ??= CurrentVersion();
        client ??= Client;
        var release = await GetLatestReleaseAsync(client, cancellation);
        releaseFound?.Invoke(release);
        if (release.Version <= currentVersion) return LauncherUpdateResult.UpToDate;

        progress?.Report(new LauncherUpdateProgress(release.Version, 0, release.Size));
        string directory = UpdateDirectory(executable, storageRoot);
        Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, $"download-{Guid.NewGuid():N}.tmp");
        try
        {
            await DownloadAsync(client, release, temporary, cancellation, progress);
            ValidateExecutableVersion(temporary, release.Version);
            File.Move(temporary, CandidatePath(directory), true);

            string marker = Path.Combine(directory, $"pending-{Guid.NewGuid():N}.tmp");
            try
            {
                await File.WriteAllTextAsync(marker,
                    JsonSerializer.Serialize(new PendingUpdate(release.Version.ToString(3)), JsonOptions),
                    cancellation);
                File.Move(marker, PendingPath(directory), true);
            }
            finally
            {
                if (File.Exists(marker)) File.Delete(marker);
            }
            return LauncherUpdateResult.Ready;
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    public static bool TryStartPendingUpdate()
    {
        string? executable = SingleFileExecutable();
        if (executable is null) return false;
        string directory = UpdateDirectory(executable);
        if (!File.Exists(PendingPath(directory))) return false;

        try
        {
            var pending = ReadPending(directory);
            if (pending <= CurrentVersion())
            {
                File.Delete(PendingPath(directory));
                return false;
            }
            if (!File.Exists(CandidatePath(directory)))
                throw new InvalidDataException("Die heruntergeladene Update-Datei fehlt.");

            string helper = Path.Combine(directory, "update-helper.exe");
            File.Copy(executable, helper, true);
            var start = new ProcessStartInfo(helper) { UseShellExecute = false, CreateNoWindow = true };
            start.ArgumentList.Add("--update-helper");
            start.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            start.ArgumentList.Add(executable);
            if (Process.Start(start) is null)
                throw new InvalidOperationException("Das Update-Hilfsprogramm konnte nicht gestartet werden.");
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                           InvalidDataException or JsonException or InvalidOperationException or
                                           System.ComponentModel.Win32Exception)
        {
            MessageBox.Show($"Das Update konnte nicht vorbereitet werden. Der bisherige Launcher wird geöffnet.\n\n{exception.Message}",
                "Launcher-Update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
    }

    public static void RunHelper(string[] args)
    {
        string? executable = null;
        bool installed = false;
        try
        {
            if (args.Length != 3 || !int.TryParse(args[1], out int parentId) || parentId <= 0 ||
                !Path.IsPathFullyQualified(args[2]) ||
                !string.Equals(Path.GetFileName(args[2]), AssetName, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Ungültige Update-Parameter.");
            executable = Path.GetFullPath(args[2]);
            using (var parent = FindProcess(parentId))
            {
                if (parent is not null && !parent.WaitForExit(30_000))
                    throw new IOException("Der bisherige Launcher wurde nicht rechtzeitig beendet.");
            }

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            InstallPendingAsync(executable, CurrentVersion(), Client, timeout.Token).GetAwaiter().GetResult();
            installed = true;
            StartLauncher(executable, skipUpdate: false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                           InvalidDataException or JsonException or HttpRequestException or
                                           OperationCanceledException or InvalidOperationException or
                                           System.ComponentModel.Win32Exception)
        {
            if (installed)
            {
                MessageBox.Show($"Das Update wurde installiert, aber der Launcher konnte nicht automatisch gestartet werden. Bitte starte ihn erneut.\n\n{exception.Message}",
                    "Launcher-Update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            else
            {
                MessageBox.Show($"Das Update konnte nicht installiert werden. Der bisherige Launcher bleibt erhalten.\n\n{exception.Message}",
                    "Launcher-Update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                if (executable is not null)
                {
                    try { StartLauncher(executable, skipUpdate: true); }
                    catch (Exception restartError) when (restartError is IOException or InvalidOperationException or
                                                          System.ComponentModel.Win32Exception)
                    {
                        MessageBox.Show($"Bitte starte den Launcher erneut.\n\n{restartError.Message}",
                            "Launcher-Update", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }
    }

    internal static async Task InstallPendingAsync(string executable, Version currentVersion, HttpClient client,
        CancellationToken cancellation, string? storageRoot = null)
    {
        string directory = UpdateDirectory(executable, storageRoot);
        Version pending = ReadPending(directory);
        var release = await GetLatestReleaseAsync(client, cancellation);
        if (release.Version != pending || release.Version <= currentVersion)
            throw new InvalidDataException("Das vorbereitete Update ist nicht mehr das aktuelle GitHub-Release.");
        InstallVerifiedUpdate(executable, CandidatePath(directory), release);
        DeleteCompletedFile(PendingPath(directory));
        DeleteCompletedFile(CandidatePath(directory));
    }

    internal static async Task<ReleaseInfo> GetLatestReleaseAsync(HttpClient client, CancellationToken cancellation)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestRelease);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellation);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellation);
        using var data = new MemoryStream();
        byte[] buffer = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellation)) != 0)
        {
            if (data.Length + read > 1024 * 1024) throw new InvalidDataException("Die Release-Antwort ist zu groß.");
            data.Write(buffer, 0, read);
        }
        data.Position = 0;
        var release = await JsonSerializer.DeserializeAsync<GitHubRelease>(data, JsonOptions, cancellation)
            ?? throw new InvalidDataException("Die Release-Antwort ist leer.");
        if (release.Draft != false || release.Prerelease != false || !TryParseTag(release.Tag, out var version))
            throw new InvalidDataException("Das GitHub-Release hat keine gültige stabile Version.");
        var assets = release.Assets?.Where(asset => asset is { Name: AssetName, State: "uploaded" }).ToArray();
        if (assets is not { Length: 1 })
            throw new InvalidDataException("Das GitHub-Release enthält keine eindeutige Launcher-Datei.");
        var asset = assets[0]!;
        if (asset.Size <= 0 || asset.Size > MaximumAssetSize ||
            asset.Digest is null || !Regex.IsMatch(asset.Digest, @"\Asha256:[0-9a-fA-F]{64}\z") ||
            !Uri.TryCreate(asset.Url, UriKind.Absolute, out var uri) || !IsExpectedAssetUrl(uri, release.Tag!))
            throw new InvalidDataException("Die GitHub-Release-Datei oder ihr SHA-256-Wert ist ungültig.");
        Version parsedVersion = version!;
        var releasePageUrl = new Uri($"https://github.com/{Repository}/releases/tag/v{parsedVersion.ToString(3)}");
        return new ReleaseInfo(parsedVersion, uri, asset.Size, asset.Digest[7..].ToUpperInvariant(),
            release.Name, release.Body, releasePageUrl);
    }

    internal static Task<ReleaseInfo> GetLatestReleaseAsync(CancellationToken cancellation) =>
        GetLatestReleaseAsync(Client, cancellation);

    internal static async Task DownloadAsync(HttpClient client, ReleaseInfo release, string destination,
        CancellationToken cancellation, IProgress<LauncherUpdateProgress>? progress = null)
    {
        Uri url = release.DownloadUrl;
        for (int redirects = 0; redirects <= 5; redirects++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellation);
            if ((int)response.StatusCode is >= 300 and < 400)
            {
                if (redirects == 5 || response.Headers.Location is null)
                    throw new InvalidDataException("Zu viele oder ungültige Download-Weiterleitungen.");
                var next = new Uri(url, response.Headers.Location);
                if (!IsAllowedDownloadUri(next, release.DownloadUrl))
                    throw new InvalidDataException("Die Download-Weiterleitung ist nicht vertrauenswürdig.");
                url = next;
                continue;
            }
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is long length && length != release.Size)
                throw new InvalidDataException("Die Größe des Updates stimmt nicht mit GitHub überein.");

            await using var source = await response.Content.ReadAsStreamAsync(cancellation);
            await using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] buffer = new byte[81920];
            long total = 0;
            int lastPercentage = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, cancellation)) != 0)
            {
                total += read;
                if (total > release.Size) throw new InvalidDataException("Die Update-Datei ist größer als angegeben.");
                hash.AppendData(buffer, 0, read);
                await output.WriteAsync(buffer.AsMemory(0, read), cancellation);
                int percentage = (int)(total * 100 / release.Size);
                if (percentage > lastPercentage)
                {
                    lastPercentage = percentage;
                    progress?.Report(new LauncherUpdateProgress(release.Version, total, release.Size));
                }
            }
            if (total != release.Size || !string.Equals(Convert.ToHexString(hash.GetHashAndReset()), release.Digest,
                    StringComparison.Ordinal))
                throw new InvalidDataException("Das Update ist unvollständig oder die Prüfsumme stimmt nicht.");
            return;
        }
        throw new InvalidDataException("Die Update-Datei konnte nicht heruntergeladen werden.");
    }

    internal static void InstallVerifiedUpdate(string executable, string candidate, ReleaseInfo release)
    {
        string directory = Path.GetDirectoryName(executable)
            ?? throw new InvalidDataException("Der Launcher-Pfad ist ungültig.");
        string temporary = Path.Combine(directory, $".polskalauncher-update-{Guid.NewGuid():N}.tmp");
        string backup = Path.Combine(directory, $".polskalauncher-backup-{Guid.NewGuid():N}.exe");
        bool replaced = false;
        try
        {
            using (var source = new FileStream(candidate, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                source.CopyTo(output);
            using (var stream = new FileStream(temporary, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length != release.Size ||
                    !string.Equals(Convert.ToHexString(SHA256.HashData(stream)), release.Digest, StringComparison.Ordinal))
                    throw new InvalidDataException("Die gespeicherte Update-Datei stimmt nicht mit GitHub überein.");
            }
            ValidateExecutableVersion(temporary, release.Version);
            File.Replace(temporary, executable, backup, false);
            replaced = true;
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
            if (replaced && File.Exists(backup))
            {
                try { File.Delete(backup); }
                catch (IOException error) { Trace.TraceWarning("Update-Sicherung konnte nicht entfernt werden: {0}", error.Message); }
                catch (UnauthorizedAccessException error) { Trace.TraceWarning("Update-Sicherung konnte nicht entfernt werden: {0}", error.Message); }
            }
        }
    }

    private static void ValidateExecutableVersion(string path, Version expected)
    {
        var info = FileVersionInfo.GetVersionInfo(path);
        if (info.FileMajorPart != expected.Major || info.FileMinorPart != expected.Minor ||
            info.FileBuildPart != expected.Build)
            throw new InvalidDataException("Die Dateiversion stimmt nicht mit dem GitHub-Tag überein.");
    }

    private static void DeleteCompletedFile(string path)
    {
        try { File.Delete(path); }
        catch (IOException error) { Trace.TraceWarning("Update-Datei konnte nicht entfernt werden: {0}", error.Message); }
        catch (UnauthorizedAccessException error) { Trace.TraceWarning("Update-Datei konnte nicht entfernt werden: {0}", error.Message); }
    }

    private static Version ReadPending(string directory)
    {
        var pending = JsonSerializer.Deserialize<PendingUpdate>(File.ReadAllText(PendingPath(directory)), JsonOptions);
        if (pending is null || !TryParseTag("v" + pending.Version, out var version))
            throw new InvalidDataException("Die gespeicherte Update-Version ist ungültig.");
        return version!;
    }

    private static bool TryParseTag(string? tag, out Version? version)
    {
        version = null;
        if (tag is null || tag.Length > 32 ||
            !Regex.IsMatch(tag, @"\Av\.?(?:0|[1-9]\d*)\.(?:0|[1-9]\d*)\.(?:0|[1-9]\d*)\z"))
            return false;
        int versionStart = tag[1] == '.' ? 2 : 1;
        if (!Version.TryParse(tag[versionStart..], out var parsed)) return false;
        version = new Version(parsed.Major, parsed.Minor, parsed.Build, 0);
        return true;
    }

    private static bool IsExpectedAssetUrl(Uri uri, string tag) =>
        uri.Scheme == Uri.UriSchemeHttps && uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) &&
        uri.IsDefaultPort && string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Query) &&
        string.IsNullOrEmpty(uri.Fragment) &&
        uri.AbsolutePath == $"/{Repository}/releases/download/{tag}/{AssetName}";

    private static bool IsAllowedDownloadUri(Uri uri, Uri original) =>
        uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && string.IsNullOrEmpty(uri.UserInfo) &&
        string.IsNullOrEmpty(uri.Fragment) &&
        ((uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) && uri.AbsolutePath == original.AbsolutePath) ||
         uri.Host.Equals("release-assets.githubusercontent.com", StringComparison.OrdinalIgnoreCase) ||
         uri.Host.Equals("objects.githubusercontent.com", StringComparison.OrdinalIgnoreCase));

    private static string? SingleFileExecutable()
    {
        string? path = Environment.ProcessPath;
#pragma warning disable IL3000 // An empty entry-assembly location identifies the single-file bundle.
        return string.IsNullOrEmpty(Assembly.GetEntryAssembly()?.Location) && path is not null &&
               string.Equals(Path.GetFileName(path), AssetName, StringComparison.OrdinalIgnoreCase)
            ? Path.GetFullPath(path) : null;
#pragma warning restore IL3000
    }

    private static Version CurrentVersion() =>
        Assembly.GetEntryAssembly()?.GetName().Version ?? throw new InvalidOperationException("Launcher-Version fehlt.");

    internal static string UpdateDirectory(string executable, string? storageRoot = null)
    {
        string root = storageRoot ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MinecraftClient", "Updates");
        string identity = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(executable).ToUpperInvariant())));
        return Path.Combine(root, identity);
    }
    private static string PendingPath(string directory) => Path.Combine(directory, "pending.json");
    private static string CandidatePath(string directory) => Path.Combine(directory, "candidate.exe");

    private static Process? FindProcess(int processId)
    {
        try { return Process.GetProcessById(processId); }
        catch (ArgumentException) { return null; }
    }

    private static void StartLauncher(string executable, bool skipUpdate)
    {
        var start = new ProcessStartInfo(executable) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(executable)! };
        if (skipUpdate) start.ArgumentList.Add("--skip-update-once");
        if (Process.Start(start) is null) throw new InvalidOperationException("Der Launcher konnte nicht gestartet werden.");
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ZERO CLIENT-Updater/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    private sealed class GitHubRelease
    {
        [JsonPropertyName("tag_name")] public string? Tag { get; set; }
        public string? Name { get; set; }
        public string? Body { get; set; }
        public bool? Draft { get; set; }
        public bool? Prerelease { get; set; }
        public GitHubAsset?[]? Assets { get; set; }
    }

    private sealed class GitHubAsset
    {
        public string? Name { get; set; }
        public string? State { get; set; }
        public long Size { get; set; }
        public string? Digest { get; set; }
        [JsonPropertyName("browser_download_url")] public string? Url { get; set; }
    }
}
