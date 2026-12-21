using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MinecraftClient;

internal static class AutomaticRequiredMods
{
    public const string CommandKeysProjectId = "65UyswbY";
    public const string UcUtilsProjectId = "14uRCARE";
    public const string ModMenuBadgesProjectId = "eUw8l2Vi";
    private const string ManifestFileName = ".polskalauncher-required-mods.json";
    private const int MaximumMetadataBytes = 1024 * 1024;
    private static readonly IReadOnlyDictionary<string, string> KnownModIds = new Dictionary<string, string>
    {
        [CommandKeysProjectId] = "commandkeys",
        [UcUtilsProjectId] = "ucutils",
        [ModMenuBadgesProjectId] = "modmenu-badges-lib",
        ["mOgUt4GM"] = "modmenu",
        ["P7dR8mSH"] = "fabric-api",
        ["eXts2L7r"] = "placeholder-api",
        ["mIz55oU8"] = "the-rettington-companion"
    };
    private static readonly Regex TomlModId = new(
        """^\s*modId\s*=\s*["']([^"']+)["']""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex TomlModSection = new(
        @"^\[\[\s*mods\s*\]\](?:\s*(?:#.*)?)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static async Task<bool> EnsureInstalledAsync(
        LauncherProfile profile, string modsDirectory, string projectId, IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (projectId is not (CommandKeysProjectId or UcUtilsProjectId or ModMenuBadgesProjectId))
            throw new ArgumentOutOfRangeException(nameof(projectId));
        if (profile.Loader == ModLoader.Vanilla) return false;
        if (projectId == ModMenuBadgesProjectId &&
            (profile.Loader != ModLoader.Fabric || profile.MinecraftVersion != "26.3"))
            return false;

        var client = new ModrinthClient();
        var plan = await client.TryResolveModAsync(projectId, profile.MinecraftVersion, profile.Loader, progress, cancellationToken);
        if (plan is null)
        {
            UpdateManifest(modsDirectory, projectId, null);
            return false;
        }

        var existing = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(modsDirectory))
        {
            foreach (string path in Directory.EnumerateFiles(modsDirectory).Where(ModManager.IsModFile))
            {
                cancellationToken.ThrowIfCancellationRequested();
                foreach (string id in ReadModIds(path).Where(id => KnownModIds.Values.Contains(id, StringComparer.OrdinalIgnoreCase)))
                {
                    if (!existing.TryGetValue(id, out var files))
                        existing.Add(id, files = []);
                    files.Add(path);
                }
            }
        }

        var installedHashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (knownProjectId, id) in KnownModIds)
        {
            if (!existing.TryGetValue(id, out var files) || files.Count != 1) continue;
            await using var file = File.OpenRead(files[0]);
            installedHashes.Add(knownProjectId, Convert.ToHexString(await SHA512.HashDataAsync(file, cancellationToken)));
        }
        if (plan.Any(mod => installedHashes.TryGetValue(mod.ProjectId, out string? hash) &&
                            !string.Equals(hash, mod.Sha512, StringComparison.OrdinalIgnoreCase)))
        {
            plan = await client.TryResolveModAsync(projectId, profile.MinecraftVersion, profile.Loader,
                progress, cancellationToken, installedHashes) ??
                throw new InvalidDataException("Die installierte Pflicht-Mod ist für dieses Profil nicht verfügbar.");
        }

        var toInstall = new List<ResolvedModrinthMod>();
        foreach (var mod in plan)
        {
            if (!KnownModIds.TryGetValue(mod.ProjectId, out string? id))
                throw new InvalidDataException(
                    $"Die unbekannte erforderliche Abhängigkeit „{mod.DisplayName}“ kann nicht sicher automatisch installiert werden.");
            if (existing.TryGetValue(id, out var files))
            {
                if (files.Count != 1)
                    throw new InvalidDataException($"Mehrere Dateien für „{id}“ sind installiert. Bitte prüfe deinen Mods-Ordner.");
                if (ModManager.IsDisabled(files[0]))
                    throw new InvalidDataException($"Die benötigte Mod „{Path.GetFileName(files[0])}“ ist deaktiviert. Bitte aktiviere sie vor dem Spielstart.");
                await using var file = File.OpenRead(files[0]);
                string hash = Convert.ToHexString(await SHA512.HashDataAsync(file, cancellationToken));
                if (!string.Equals(hash, mod.Sha512, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(
                        $"„{Path.GetFileName(files[0])}“ enthält bereits „{id}“, entspricht aber nicht der benötigten Version. " +
                        "Die Datei wird nicht verändert. Bitte prüfe sie im Mods-Ordner.");
                continue;
            }

            if (File.Exists(Path.Combine(modsDirectory, mod.FileName)))
                throw new IOException($"„{mod.FileName}“ ist bereits vorhanden und wird nicht überschrieben.");
            toInstall.Add(mod);
        }

        if (toInstall.Count > 0)
            await client.InstallPackAsync(modsDirectory, toInstall, progress, cancellationToken, replaceExisting: false);
        UpdateManifest(modsDirectory, projectId, plan.Select(mod => KnownModIds[mod.ProjectId]).ToArray());
        return true;
    }

    public static IReadOnlySet<string> GetProtectedIds(LauncherProfile profile, string modsDirectory, IEnumerable<string> installedIds)
    {
        var installed = installedIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var protectedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "commandkeys", "ucutils" };
        var manifest = ReadManifest(modsDirectory);
        foreach (var (projectId, rootId) in new[]
                 {
                     (CommandKeysProjectId, "commandkeys"),
                     (UcUtilsProjectId, "ucutils"),
                     (ModMenuBadgesProjectId, "modmenu-badges-lib")
                 })
        {
            if (projectId == ModMenuBadgesProjectId &&
                (profile.Loader != ModLoader.Fabric || profile.MinecraftVersion != "26.3")) continue;
            if (!installed.Contains(rootId)) continue;
            protectedIds.Add(rootId);
            if (manifest.TryGetValue(projectId, out var ids))
                protectedIds.UnionWith(ids);
            else if (projectId == CommandKeysProjectId)
                protectedIds.UnionWith(["modmenu", "fabric-api", "placeholder-api"]);
            else if (projectId == UcUtilsProjectId)
                protectedIds.UnionWith(["fabric-api", "the-rettington-companion"]);
            else
                protectedIds.UnionWith(["modmenu", "fabric-api", "placeholder-api"]);
        }
        return protectedIds;
    }

    private static Dictionary<string, string[]> ReadManifest(string modsDirectory)
    {
        string path = Path.Combine(modsDirectory, ManifestFileName);
        if (!File.Exists(path)) return new Dictionary<string, string[]>(StringComparer.Ordinal);
        var manifest = JsonSerializer.Deserialize<Dictionary<string, string[]>>(File.ReadAllText(path)) ??
                       throw new InvalidDataException("Die Liste der Pflicht-Mods ist ungültig.");
        if (manifest.Any(entry =>
                entry.Key is not (CommandKeysProjectId or UcUtilsProjectId or ModMenuBadgesProjectId) || entry.Value is null ||
                entry.Value.Any(id => !KnownModIds.Values.Contains(id, StringComparer.OrdinalIgnoreCase))))
            throw new InvalidDataException("Die Liste der Pflicht-Mods enthält unbekannte Einträge.");
        return manifest;
    }

    private static void UpdateManifest(string modsDirectory, string projectId, string[]? ids)
    {
        var manifest = ReadManifest(modsDirectory);
        if (ids is null)
        {
            if (!manifest.Remove(projectId)) return;
        }
        else
            manifest[projectId] = ids;
        Directory.CreateDirectory(modsDirectory);
        string path = Path.Combine(modsDirectory, ManifestFileName);
        string temporary = Path.Combine(modsDirectory, $".required-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(manifest));
            File.Move(temporary, path, true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    internal static IReadOnlySet<string> ReadModIds(string path)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var archive = ZipFile.OpenRead(path);
            var fabric = archive.GetEntry("fabric.mod.json");
            if (fabric is not null)
            {
                using var document = JsonDocument.Parse(ReadMetadata(fabric));
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException("Ungültige Fabric-Mod-Metadaten.");
                if (document.RootElement.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String &&
                    id.GetString() is string value)
                    ids.Add(value);
            }

            foreach (string name in new[] { "META-INF/mods.toml", "META-INF/neoforge.mods.toml" })
            {
                var entry = archive.GetEntry(name);
                if (entry is null) continue;
                bool inModSection = false;
                using var reader = new StringReader(ReadMetadata(entry));
                while (reader.ReadLine() is string line)
                {
                    string trimmed = line.Trim();
                    if (trimmed.StartsWith("[[", StringComparison.Ordinal))
                        inModSection = TomlModSection.IsMatch(trimmed);
                    else if (trimmed.StartsWith("[", StringComparison.Ordinal))
                        inModSection = false;
                    if (!inModSection) continue;
                    var match = TomlModId.Match(line);
                    if (match.Success) ids.Add(match.Groups[1].Value);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or JsonException)
        {
            throw new InvalidDataException($"Die Mod-Datei „{Path.GetFileName(path)}“ konnte nicht auf Konflikte geprüft werden.", exception);
        }
        return ids;
    }

    private static string ReadMetadata(ZipArchiveEntry entry)
    {
        if (entry.Length > MaximumMetadataBytes)
            throw new InvalidDataException("Mod-Metadaten sind zu groß.");
        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    }
}
