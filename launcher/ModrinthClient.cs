using System.Buffers;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MinecraftClient;

internal sealed class ModrinthClient
{
    private const long MaximumModBytes = 100 * 1024 * 1024;
    private const long MaximumPackBytes = 512 * 1024 * 1024;
    private static readonly Uri ApiBaseUri = new("https://api.modrinth.com/v2/");
    private static readonly HttpClient HttpClient = CreateHttpClient();
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly IReadOnlyDictionary<string, string[]> PerformanceProjects =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["fabric"] = ["sodium", "lithium", "ferrite-core", "immediatelyfast", "entityculling"],
            ["forge"] = ["embeddium", "modernfix", "ferrite-core", "immediatelyfast", "entityculling"],
            ["neoforge"] = ["embeddium", "modernfix", "ferrite-core", "immediatelyfast", "entityculling"]
        };

    public async Task<ModrinthSearchPage> SearchModsAsync(
        string query,
        string minecraftVersion,
        ModLoader loader,
        int offset,
        CancellationToken cancellationToken = default)
    {
        string loaderName = GetLoaderName(loader);
        return await SearchProjectsAsync(query, minecraftVersion, ModrinthProjectType.Mod, offset, loaderName, cancellationToken);
    }

    public Task<ModrinthSearchPage> SearchPacksAsync(
        string query, string minecraftVersion, ModrinthProjectType type, int offset,
        CancellationToken cancellationToken = default)
    {
        if (type is not (ModrinthProjectType.ResourcePack or ModrinthProjectType.Shader))
            throw new ArgumentOutOfRangeException(nameof(type));
        return SearchProjectsAsync(query, minecraftVersion, type, offset, null, cancellationToken);
    }

    private static async Task<ModrinthSearchPage> SearchProjectsAsync(
        string query, string minecraftVersion, ModrinthProjectType type, int offset,
        string? loaderName, CancellationToken cancellationToken)
    {
        if (offset < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(offset));
        }

        string projectType = type switch
        {
            ModrinthProjectType.Mod => "mod",
            ModrinthProjectType.ResourcePack => "resourcepack",
            ModrinthProjectType.Shader => "shader",
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };
        var filters = new List<string[]> { new[] { $"project_type:{projectType}" }, new[] { $"versions:{minecraftVersion}" } };
        if (loaderName is not null) filters.Add(new[] { $"categories:{loaderName}" });
        string facets = JsonSerializer.Serialize(filters);
        string path = $"search?query={Uri.EscapeDataString(query.Trim())}" +
                      $"&facets={Uri.EscapeDataString(facets)}&limit=20&offset={offset}";
        var result = await GetJsonAsync<ModrinthSearchResponse>(new Uri(ApiBaseUri, path), cancellationToken);
        if (result.Hits is null || result.TotalHits < 0)
        {
            throw new InvalidDataException("Modrinth hat ungültige Suchergebnisse geliefert.");
        }

        return new ModrinthSearchPage(
            result.Hits.Select(hit =>
            {
                if (string.IsNullOrWhiteSpace(hit.ProjectId) || string.IsNullOrWhiteSpace(hit.Title))
                {
                    throw new InvalidDataException("Ein Modrinth-Suchergebnis hat keine Projekt-ID oder keinen Namen.");
                }
                return new ModrinthSearchResult(
                    hit.ProjectId, hit.Title, hit.Author ?? "", hit.Description ?? "", hit.IconUrl, hit.Downloads);
            }).ToArray(),
            result.TotalHits);
    }

    public async Task<ResolvedModrinthPack> ResolvePackAsync(
        string projectId, string minecraftVersion, ModrinthProjectType type,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(projectId))
            throw new ArgumentException("Eine Modrinth-Projekt-ID ist erforderlich.", nameof(projectId));
        if (type is not (ModrinthProjectType.ResourcePack or ModrinthProjectType.Shader))
            throw new ArgumentOutOfRangeException(nameof(type));

        string gameVersions = Uri.EscapeDataString(JsonSerializer.Serialize(new[] { minecraftVersion }));
        string path = $"project/{Uri.EscapeDataString(projectId)}/version?game_versions={gameVersions}";
        var versions = await GetJsonAsync<List<ModrinthVersion>>(new Uri(ApiBaseUri, path), cancellationToken);
        var version = versions
            .Where(item => string.Equals(item.ProjectId, projectId, StringComparison.Ordinal) &&
                           string.Equals(item.VersionType, "release", StringComparison.OrdinalIgnoreCase) &&
                           item.GameVersions.Contains(minecraftVersion, StringComparer.OrdinalIgnoreCase) &&
                           item.Files.Any(file => file.FileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(item => item.DatePublished)
            .FirstOrDefault() ?? throw new InvalidOperationException(
                $"Für dieses Projekt gibt es keine stabile Version für Minecraft {minecraftVersion}.");
        var file = version.Files.Where(item => item.FileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(item => item.Primary).FirstOrDefault() ??
            throw new InvalidDataException("Für diese Version wurde keine ZIP-Datei gefunden.");
        if (!IsSafeFileName(file.FileName, ".zip"))
            throw new InvalidDataException("Modrinth hat einen ungültigen Dateinamen geliefert.");
        if (!file.Hashes.TryGetValue("sha512", out string? hash) || string.IsNullOrWhiteSpace(hash))
            throw new InvalidDataException($"Für {file.FileName} fehlt der SHA-512-Prüfwert.");
        var dependencies = version.Dependencies
            .Where(item => string.Equals(item.DependencyType, "required", StringComparison.OrdinalIgnoreCase))
            .Select(item => item.ProjectId ?? item.VersionId ?? item.FileName ?? "Nicht näher bezeichnet")
            .ToArray();
        return new ResolvedModrinthPack(version.Name, version.VersionNumber, file.FileName,
            ValidateDownloadUri(file.Url), hash, dependencies, version.Loaders.ToArray());
    }

    public async Task InstallArchiveAsync(string directory, ResolvedModrinthPack pack,
        CancellationToken cancellationToken = default, IProgress<string>? progress = null)
    {
        if (!IsSafeFileName(pack.FileName, ".zip"))
            throw new InvalidDataException("Ungültiger Pack-Dateiname.");
        ValidateDownloadUri(pack.DownloadUri.AbsoluteUri);
        Directory.CreateDirectory(directory);
        string temporaryPath = Path.Combine(directory, $".modrinth-{Guid.NewGuid():N}.tmp");
        try
        {
            await DownloadAndVerifyAsync(pack.FileName, pack.DownloadUri, pack.Sha512,
                temporaryPath, MaximumPackBytes, cancellationToken, progress);
            File.Move(temporaryPath, Path.Combine(directory, pack.FileName), false);
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }

    public async Task<ModrinthUpdateCheck> CheckInstalledModAsync(
        string filePath, string minecraftVersion, ModLoader loader,
        CancellationToken cancellationToken = default)
    {
        string loaderName = GetLoaderName(loader);
        await using var file = File.OpenRead(filePath);
        string installedHash = Convert.ToHexString(
            await SHA512.HashDataAsync(file, cancellationToken)).ToLowerInvariant();
        string path = $"version_file/{installedHash}?algorithm=sha512";
        ModrinthVersion installed;
        try
        {
            installed = await GetJsonAsync<ModrinthVersion>(new Uri(ApiBaseUri, path), cancellationToken);
        }
        catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            return new ModrinthUpdateCheck(false, false, null, null, false);
        }

        if (string.IsNullOrWhiteSpace(installed.ProjectId) ||
            string.IsNullOrWhiteSpace(installed.Id) ||
            !installed.Files.Any(item => item.Hashes.TryGetValue("sha512", out string? hash) &&
                string.Equals(hash, installedHash, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidDataException("Modrinth konnte die installierte Mod-Datei nicht zuverlässig zuordnen.");
        }

        bool currentCompatible =
            installed.GameVersions.Contains(minecraftVersion, StringComparer.OrdinalIgnoreCase) &&
            installed.Loaders.Contains(loaderName, StringComparer.OrdinalIgnoreCase);
        var latest = await FindLatestCompatibleVersionOrNullAsync(
            installed.ProjectId, minecraftVersion, loaderName, cancellationToken);
        bool updateAvailable = latest is not null &&
            !string.Equals(latest.Id, installed.Id, StringComparison.Ordinal) &&
            latest.DatePublished > installed.DatePublished;
        return new ModrinthUpdateCheck(
            true,
            currentCompatible,
            installed.VersionNumber,
            latest?.VersionNumber,
            updateAvailable);
    }

    public async Task<IReadOnlyList<ResolvedModrinthMod>> ResolveModAsync(
        string projectId,
        string minecraftVersion,
        ModLoader loader,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(projectId))
        {
            throw new ArgumentException("Eine Modrinth-Projekt-ID ist erforderlich.", nameof(projectId));
        }

        string loaderName = GetLoaderName(loader);
        progress?.Report("Prüfe kompatible Mod-Version und Abhängigkeiten …");
        var version = await FindLatestCompatibleVersionAsync(projectId, minecraftVersion, loaderName, cancellationToken);
        return await ResolveVersionAsync(projectId, version, minecraftVersion, loaderName, progress, cancellationToken);
    }

    public async Task<IReadOnlyList<ResolvedModrinthMod>?> TryResolveModAsync(
        string projectId, string minecraftVersion, ModLoader loader,
        IProgress<string>? progress = null, CancellationToken cancellationToken = default,
        IReadOnlyDictionary<string, string>? installedHashes = null)
    {
        if (string.IsNullOrWhiteSpace(projectId))
            throw new ArgumentException("Eine Modrinth-Projekt-ID ist erforderlich.", nameof(projectId));
        string loaderName = GetLoaderName(loader);
        string? installedHash = installedHashes is not null && installedHashes.TryGetValue(projectId, out var hash) ? hash : null;
        var version = await FindLatestCompatibleVersionOrNullAsync(projectId, minecraftVersion, loaderName, cancellationToken, installedHash);
        if (version is null && installedHash is not null)
            throw new InvalidDataException($"Die installierte Mod „{projectId}“ ist keine bekannte stabile Version für dieses Profil.");
        return version is null ? null :
            await ResolveVersionAsync(projectId, version, minecraftVersion, loaderName, progress, cancellationToken, installedHashes);
    }

    private static async Task<IReadOnlyList<ResolvedModrinthMod>> ResolveVersionAsync(
        string projectId, ModrinthVersion version, string minecraftVersion, string loaderName,
        IProgress<string>? progress, CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? installedHashes = null)
    {
        if (!string.Equals(version.ProjectId, projectId, StringComparison.Ordinal))
        {
            throw new InvalidDataException("Modrinth hat eine Version für ein anderes Projekt geliefert.");
        }
        var resolved = new Dictionary<string, ResolvedModrinthMod>(StringComparer.OrdinalIgnoreCase);
        await AddVersionAndRequiredDependenciesAsync(
            version, minecraftVersion, loaderName, resolved,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase), progress, cancellationToken, installedHashes);
        return ValidateAndOrderResolvedMods(resolved);
    }

    public async Task<IReadOnlyList<ResolvedModrinthMod>> ResolvePerformancePackAsync(
        string minecraftVersion,
        ModLoader loader,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        string loaderName = GetLoaderName(loader);

        if (!PerformanceProjects.TryGetValue(loaderName, out string[]? projects))
        {
            throw new InvalidOperationException($"Für {loaderName} gibt es kein Performance-Preset.");
        }

        var resolvedByProject = new Dictionary<string, ResolvedModrinthMod>(StringComparer.OrdinalIgnoreCase);
        foreach (string projectSlug in projects)
        {
            progress?.Report($"Prüfe {projectSlug} auf Modrinth …");
            ModrinthVersion version = await FindLatestCompatibleVersionAsync(
                projectSlug,
                minecraftVersion,
                loaderName,
                cancellationToken);
            await AddVersionAndRequiredDependenciesAsync(
                version,
                minecraftVersion,
                loaderName,
                resolvedByProject,
                new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                progress,
                cancellationToken);
        }

        return ValidateAndOrderResolvedMods(resolvedByProject);
    }

    private static IReadOnlyList<ResolvedModrinthMod> ValidateAndOrderResolvedMods(
        IDictionary<string, ResolvedModrinthMod> resolvedByProject)
    {
        var resolvedMods = resolvedByProject.Values
            .OrderBy(mod => mod.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var duplicateFileNames = resolvedMods
            .GroupBy(mod => mod.FileName, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicateFileNames is not null)
        {
            throw new InvalidDataException(
                $"Modrinth hat mehrere Mods mit demselben Dateinamen zurückgegeben: {duplicateFileNames.Key}");
        }

        return resolvedMods;
    }

    private static string GetLoaderName(ModLoader loader) => loader switch
    {
        ModLoader.Fabric => "fabric",
        ModLoader.Forge => "forge",
        ModLoader.NeoForge => "neoforge",
        _ => throw new InvalidOperationException("Für Modrinth-Mods wird ein Fabric-, Forge- oder NeoForge-Profil benötigt.")
    };

    public async Task InstallPackAsync(
        string modsDirectory,
        IReadOnlyList<ResolvedModrinthMod> mods,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default,
        bool replaceExisting = true)
    {
        if (mods.Count == 0)
        {
            throw new InvalidOperationException("Das Modrinth-Preset enthält keine kompatiblen Mods.");
        }

        Directory.CreateDirectory(modsDirectory);
        string stagingDirectory = Path.Combine(modsDirectory, $".modrinth-{Guid.NewGuid():N}");
        string downloadDirectory = Path.Combine(stagingDirectory, "downloads");
        string backupDirectory = Path.Combine(stagingDirectory, "backup");
        Directory.CreateDirectory(downloadDirectory);
        Directory.CreateDirectory(backupDirectory);

        try
        {
            for (int index = 0; index < mods.Count; index++)
            {
                var mod = mods[index];
                progress?.Report($"Lade {index + 1}/{mods.Count}: {mod.DisplayName} …");
                await DownloadAndVerifyAsync(mod.FileName, mod.DownloadUri, mod.Sha512,
                    Path.Combine(downloadDirectory, mod.FileName), MaximumModBytes, cancellationToken, progress);
            }

            var committed = new List<InstallRecord>();
            try
            {
                foreach (var mod in mods)
                {
                    string source = Path.Combine(downloadDirectory, mod.FileName);
                    string destination = Path.Combine(modsDirectory, mod.FileName);
                    string backup = Path.Combine(backupDirectory, mod.FileName);
                    bool hadExistingFile = File.Exists(destination);
                    var record = new InstallRecord(destination, backup, hadExistingFile);

                    if (hadExistingFile)
                    {
                        if (!replaceExisting)
                        {
                            throw new IOException($"Die Datei „{mod.FileName}“ ist bereits vorhanden und wird nicht überschrieben.");
                        }
                        File.Move(destination, backup);
                        committed.Add(record);
                    }

                    File.Move(source, destination);
                    if (!hadExistingFile)
                    {
                        committed.Add(record);
                    }
                }
            }
            catch (Exception installException)
            {
                var rollbackErrors = RollbackInstall(committed);
                if (rollbackErrors.Count > 0)
                {
                    rollbackErrors.Insert(0, installException);
                    throw new AggregateException(
                        "Die Mod-Installation und das Wiederherstellen der vorherigen Dateien sind fehlgeschlagen.",
                        rollbackErrors);
                }

                throw;
            }

            progress?.Report("Alle Mods wurden geprüft und installiert.");
        }
        finally
        {
            if (Directory.Exists(stagingDirectory))
            {
                Directory.Delete(stagingDirectory, recursive: true);
            }
        }
    }

    private static async Task AddVersionAndRequiredDependenciesAsync(
        ModrinthVersion version,
        string minecraftVersion,
        string loader,
        IDictionary<string, ResolvedModrinthMod> resolvedByProject,
        ISet<string> visiting,
        IProgress<string>? progress,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? installedHashes = null)
    {
        EnsureCompatible(version, minecraftVersion, loader);

        if (string.IsNullOrWhiteSpace(version.ProjectId) || string.IsNullOrWhiteSpace(version.Id))
        {
            throw new InvalidDataException("Modrinth hat eine Version ohne Projekt- oder Versions-ID geliefert.");
        }

        if (resolvedByProject.TryGetValue(version.ProjectId, out var existing))
        {
            if (!string.Equals(existing.VersionId, version.Id, StringComparison.Ordinal))
            {
                throw new InvalidDataException(
                    $"Modrinth hat widersprüchliche Versionen für die Abhängigkeit {version.ProjectId} geliefert.");
            }

            return;
        }

        if (!visiting.Add(version.ProjectId))
        {
            return;
        }

        foreach (var dependency in version.Dependencies.Where(dependency =>
                     string.Equals(dependency.DependencyType, "required", StringComparison.OrdinalIgnoreCase)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            ModrinthVersion dependencyVersion;
            if (!string.IsNullOrWhiteSpace(dependency.VersionId))
            {
                dependencyVersion = await GetVersionByIdAsync(dependency.VersionId, cancellationToken);
            }
            else if (!string.IsNullOrWhiteSpace(dependency.ProjectId))
            {
                string? installedHash = installedHashes is not null &&
                    installedHashes.TryGetValue(dependency.ProjectId, out var existingHash) ? existingHash : null;
                dependencyVersion = await FindLatestCompatibleVersionOrNullAsync(
                    dependency.ProjectId, minecraftVersion, loader, cancellationToken, installedHash) ??
                    throw new InvalidDataException(installedHash is null
                        ? $"Für die erforderliche Abhängigkeit „{dependency.ProjectId}“ gibt es keine stabile Version für dieses Profil."
                        : $"Die installierte Abhängigkeit „{dependency.ProjectId}“ ist keine bekannte stabile Version für dieses Profil.");
            }
            else
            {
                throw new InvalidDataException(
                    $"Modrinth hat eine erforderliche Abhängigkeit ohne Versions- oder Projekt-ID gemeldet: {version.Name}");
            }

            await AddVersionAndRequiredDependenciesAsync(
                dependencyVersion,
                minecraftVersion,
                loader,
                resolvedByProject,
                visiting,
                progress,
                cancellationToken,
                installedHashes);
        }

        var file = version.Files
            .Where(file => file.FileName.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(file => file.Primary)
            .FirstOrDefault() ??
            throw new InvalidDataException($"Für {version.Name} wurde keine JAR-Datei gefunden.");

        var downloadUri = ValidateDownloadUri(file.Url);
        string? sha512 = file.Hashes.TryGetValue("sha512", out string? hash) ? hash : null;
        if (string.IsNullOrWhiteSpace(sha512))
        {
            throw new InvalidDataException($"Für {file.FileName} fehlt der SHA-512-Prüfwert.");
        }

        if (!IsSafeFileName(file.FileName, ".jar"))
        {
            throw new InvalidDataException("Modrinth hat einen ungültigen Dateinamen geliefert.");
        }

        resolvedByProject.Add(
            version.ProjectId,
            new ResolvedModrinthMod(
                version.ProjectId,
                version.Id,
                version.Name,
                version.VersionNumber,
                file.FileName,
                downloadUri,
                sha512));
        visiting.Remove(version.ProjectId);
        progress?.Report($"Kompatibel: {version.Name} {version.VersionNumber}");
    }

    private static async Task<ModrinthVersion> FindLatestCompatibleVersionAsync(
        string projectIdOrSlug,
        string minecraftVersion,
        string loader,
        CancellationToken cancellationToken)
    {
        return await FindLatestCompatibleVersionOrNullAsync(projectIdOrSlug, minecraftVersion, loader, cancellationToken) ??
            throw new InvalidOperationException(
                $"Für „{projectIdOrSlug}“ gibt es auf Modrinth keine stabile Version für Minecraft {minecraftVersion} mit {loader}.");
    }

    private static async Task<ModrinthVersion?> FindLatestCompatibleVersionOrNullAsync(
        string projectIdOrSlug,
        string minecraftVersion,
        string loader,
        CancellationToken cancellationToken,
        string? preferredSha512 = null)
    {
        string gameVersions = Uri.EscapeDataString(JsonSerializer.Serialize(new[] { minecraftVersion }));
        string loaders = Uri.EscapeDataString(JsonSerializer.Serialize(new[] { loader }));
        string url = $"project/{Uri.EscapeDataString(projectIdOrSlug)}/version?game_versions={gameVersions}&loaders={loaders}";
        var versions = await GetJsonAsync<List<ModrinthVersion>>(new Uri(ApiBaseUri, url), cancellationToken);
        return versions
            .Where(version =>
                string.Equals(version.VersionType, "release", StringComparison.OrdinalIgnoreCase) &&
                version.GameVersions.Contains(minecraftVersion, StringComparer.OrdinalIgnoreCase) &&
                version.Loaders.Contains(loader, StringComparer.OrdinalIgnoreCase) &&
                (preferredSha512 is null || version.Files.Any(file =>
                    file.FileName.EndsWith(".jar", StringComparison.OrdinalIgnoreCase) &&
                    file.Hashes.TryGetValue("sha512", out string? hash) &&
                    string.Equals(hash, preferredSha512, StringComparison.OrdinalIgnoreCase))))
            .OrderByDescending(version => version.DatePublished)
            .FirstOrDefault();
    }

    private static async Task<ModrinthVersion> GetVersionByIdAsync(
        string versionId,
        CancellationToken cancellationToken)
    {
        string path = $"version/{Uri.EscapeDataString(versionId)}";
        return await GetJsonAsync<ModrinthVersion>(new Uri(ApiBaseUri, path), cancellationToken);
    }

    private static async Task<T> GetJsonAsync<T>(Uri uri, CancellationToken cancellationToken)
    {
        using var response = await HttpClient.GetAsync(uri, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            string body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException(
                $"Modrinth API antwortete mit HTTP {(int)response.StatusCode}: {body}",
                null,
                response.StatusCode);
        }

        return await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken) ??
               throw new InvalidDataException("Modrinth hat eine leere API-Antwort geliefert.");
    }

    private static async Task DownloadAndVerifyAsync(
        string fileName, Uri downloadUri, string sha512, string destination,
        long maximumBytes, CancellationToken cancellationToken, IProgress<string>? progress = null)
    {
        using var response = await HttpClient.GetAsync(
            downloadUri,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            string body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException(
                $"Download von {fileName} fehlgeschlagen (HTTP {(int)response.StatusCode}): {body}",
                null,
                response.StatusCode);
        }

        if (response.Content.Headers.ContentLength is long length && length > maximumBytes)
        {
            throw new InvalidDataException($"{fileName} überschreitet die maximale Größe von {maximumBytes / (1024 * 1024)} MB.");
        }

        await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var output = new FileStream(
            destination,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 64 * 1024,
            useAsync: true);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);
        long totalBytes = 0;
        long lastProgressMilliseconds = -250;
        var stopwatch = Stopwatch.StartNew();
        try
        {
            while (true)
            {
                int count = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken);
                if (count == 0)
                {
                    break;
                }

                totalBytes += count;
                if (totalBytes > maximumBytes)
                {
                    throw new InvalidDataException($"{fileName} überschreitet die maximale Größe von {maximumBytes / (1024 * 1024)} MB.");
                }

                hash.AppendData(buffer, 0, count);
                await output.WriteAsync(buffer.AsMemory(0, count), cancellationToken);
                if (stopwatch.ElapsedMilliseconds - lastProgressMilliseconds >= 250)
                {
                    long? expectedBytes = response.Content.Headers.ContentLength;
                    string amount = expectedBytes is > 0
                        ? $"{Math.Min(100, totalBytes * 100 / expectedBytes.Value)}% " +
                          $"({totalBytes / 1_000_000d:F1}/{expectedBytes.Value / 1_000_000d:F1} MB)"
                        : $"{totalBytes / 1_000_000d:F1} MB";
                    double megabytesPerSecond = totalBytes / Math.Max(stopwatch.Elapsed.TotalSeconds, 0.001) /
                                                1_000_000d;
                    progress?.Report($"Lade {fileName}: {amount} · {megabytesPerSecond:F1} MB/s");
                    lastProgressMilliseconds = stopwatch.ElapsedMilliseconds;
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        progress?.Report($"Prüfe Download von {fileName} …");
        string actualHash = Convert.ToHexString(hash.GetHashAndReset());
        if (!string.Equals(actualHash, sha512, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"Die Prüfsumme von {fileName} stimmt nicht mit Modrinth überein.");
        }
    }

    private static List<Exception> RollbackInstall(IEnumerable<InstallRecord> records)
    {
        var errors = new List<Exception>();
        foreach (var record in records.Reverse())
        {
            try
            {
                if (record.HadExistingFile && File.Exists(record.BackupPath))
                {
                    if (File.Exists(record.DestinationPath))
                    {
                        File.Delete(record.DestinationPath);
                    }

                    File.Move(record.BackupPath, record.DestinationPath);
                }
                else if (!record.HadExistingFile && File.Exists(record.DestinationPath))
                {
                    File.Delete(record.DestinationPath);
                }
            }
            catch (Exception exception)
            {
                errors.Add(exception);
            }
        }

        return errors;
    }

    private static void EnsureCompatible(ModrinthVersion version, string minecraftVersion, string loader)
    {
        if (!version.GameVersions.Contains(minecraftVersion, StringComparer.OrdinalIgnoreCase) ||
            !version.Loaders.Contains(loader, StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                $"Die Modrinth-Version „{version.Name} {version.VersionNumber}“ passt nicht zu Minecraft {minecraftVersion} mit {loader}.");
        }
    }

    private static Uri ValidateDownloadUri(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            !string.Equals(uri.Host, "cdn.modrinth.com", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Modrinth hat eine nicht erlaubte Download-Adresse geliefert.");
        }

        return uri;
    }

    private static bool IsSafeFileName(string fileName, string extension) =>
        !string.IsNullOrWhiteSpace(fileName) &&
        string.Equals(Path.GetFileName(fileName), fileName, StringComparison.Ordinal) &&
        fileName.EndsWith(extension, StringComparison.OrdinalIgnoreCase) &&
        fileName.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MinecraftClient/1.0.0");
        return client;
    }

    private sealed class ModrinthSearchResponse
    {
        [JsonPropertyName("hits")]
        public List<ModrinthSearchHit>? Hits { get; set; }

        [JsonPropertyName("total_hits")]
        public int TotalHits { get; set; }
    }

    private sealed class ModrinthSearchHit
    {
        [JsonPropertyName("project_id")]
        public string ProjectId { get; set; } = "";

        [JsonPropertyName("title")]
        public string Title { get; set; } = "";

        [JsonPropertyName("author")]
        public string? Author { get; set; }

        [JsonPropertyName("description")]
        public string? Description { get; set; }

        [JsonPropertyName("icon_url")]
        public string? IconUrl { get; set; }

        [JsonPropertyName("downloads")]
        public long Downloads { get; set; }
    }

    private sealed class ModrinthVersion
    {
        public ModrinthVersion()
        {
        }

        [JsonPropertyName("id")]
        public string Id { get; set; } = "";

        [JsonPropertyName("project_id")]
        public string ProjectId { get; set; } = "";

        [JsonPropertyName("name")]
        public string Name { get; set; } = "";

        [JsonPropertyName("version_number")]
        public string VersionNumber { get; set; } = "";

        [JsonPropertyName("version_type")]
        public string VersionType { get; set; } = "";

        [JsonPropertyName("date_published")]
        public DateTimeOffset DatePublished { get; set; }

        [JsonPropertyName("game_versions")]
        public List<string> GameVersions { get; set; } = [];

        [JsonPropertyName("loaders")]
        public List<string> Loaders { get; set; } = [];

        [JsonPropertyName("files")]
        public List<ModrinthFile> Files { get; set; } = [];

        [JsonPropertyName("dependencies")]
        public List<ModrinthDependency> Dependencies { get; set; } = [];
    }

    private sealed class ModrinthFile
    {
        public ModrinthFile()
        {
        }

        [JsonPropertyName("hashes")]
        public Dictionary<string, string> Hashes { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        [JsonPropertyName("url")]
        public string Url { get; set; } = "";

        [JsonPropertyName("filename")]
        public string FileName { get; set; } = "";

        [JsonPropertyName("primary")]
        public bool Primary { get; set; }
    }

    private sealed class ModrinthDependency
    {
        public ModrinthDependency()
        {
        }

        [JsonPropertyName("version_id")]
        public string? VersionId { get; set; }

        [JsonPropertyName("project_id")]
        public string? ProjectId { get; set; }

        [JsonPropertyName("dependency_type")]
        public string DependencyType { get; set; } = "";

        [JsonPropertyName("file_name")]
        public string? FileName { get; set; }
    }

    private sealed record InstallRecord(
        string DestinationPath,
        string BackupPath,
        bool HadExistingFile);
}

internal enum ModrinthProjectType { Mod, ResourcePack, Shader }

internal sealed record ResolvedModrinthPack(
    string DisplayName, string VersionNumber, string FileName, Uri DownloadUri,
    string Sha512, IReadOnlyList<string> RequiredDependencies, IReadOnlyList<string> Loaders);

internal sealed record ResolvedModrinthMod(
    string ProjectId,
    string VersionId,
    string DisplayName,
    string VersionNumber,
    string FileName,
    Uri DownloadUri,
    string Sha512);

internal sealed record ModrinthSearchResult(
    string ProjectId, string Title, string Author, string Description, string? IconUrl, long Downloads)
{
    public override string ToString() => $"{Title}  ·  {Author}";
}

internal sealed record ModrinthSearchPage(IReadOnlyList<ModrinthSearchResult> Hits, int TotalHits);
internal sealed record ModrinthUpdateCheck(
    bool IsModrinth, bool CurrentCompatible, string? CurrentVersion,
    string? LatestCompatibleVersion, bool UpdateAvailable);
