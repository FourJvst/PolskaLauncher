namespace MinecraftClient;

internal sealed record ModListItem(string FileName, bool Enabled, bool Required, string? MetadataError = null)
{
    public string DisplayName => Enabled ? FileName : FileName[..^".disabled".Length];
    public override string ToString() => DisplayName;
}

internal static class ModManager
{
    private const string DisabledSuffix = ".disabled";

    public static bool IsDisabled(string path) =>
        path.EndsWith(".jar" + DisabledSuffix, StringComparison.OrdinalIgnoreCase);

    public static bool IsModFile(string path) =>
        path.EndsWith(".jar", StringComparison.OrdinalIgnoreCase) || IsDisabled(path);

    public static IReadOnlyList<ModListItem> List(LauncherProfile profile, string directory)
    {
        Directory.CreateDirectory(directory);
        var files = Directory.EnumerateFiles(directory).Where(IsModFile).Select(path =>
        {
            try
            {
                return (Path: path, Ids: AutomaticRequiredMods.ReadModIds(path), Error: (string?)null);
            }
            catch (InvalidDataException exception)
            {
                return (Path: path, Ids: (IReadOnlySet<string>)new HashSet<string>(), Error: exception.Message);
            }
        }).ToArray();
        var protectedIds = AutomaticRequiredMods.GetProtectedIds(profile, directory, files.SelectMany(file => file.Ids));
        if (RequiredLauncherMod.AppliesTo(profile)) protectedIds = protectedIds
            .Append("polskalauncher_required").ToHashSet(StringComparer.OrdinalIgnoreCase);
        return files.Select(file => new ModListItem(
                Path.GetFileName(file.Path), !IsDisabled(file.Path),
                file.Error is not null || file.Ids.Any(protectedIds.Contains) ||
                (RequiredLauncherMod.AppliesTo(profile) &&
                 string.Equals(Path.GetFileName(file.Path), RequiredLauncherMod.FileName, StringComparison.OrdinalIgnoreCase)),
                file.Error))
            .OrderBy(item => item.DisplayName, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static void SetEnabled(LauncherProfile profile, string directory, string fileName, bool enabled)
    {
        var item = List(profile, directory).FirstOrDefault(candidate =>
            string.Equals(candidate.FileName, fileName, StringComparison.OrdinalIgnoreCase)) ??
            throw new FileNotFoundException("Die ausgewählte Mod ist nicht mehr vorhanden.", fileName);
        if (item.Enabled == enabled) return;
        if (!enabled && item.Required)
            throw new InvalidOperationException("Diese Mod wird vom Launcher benötigt und kann nicht deaktiviert werden.");
        string destination = enabled ? item.DisplayName : item.FileName + DisabledSuffix;
        File.Move(Path.Combine(directory, item.FileName), Path.Combine(directory, destination), false);
    }
}
