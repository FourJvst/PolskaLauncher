namespace MinecraftClient;

internal enum ModLoader
{
    Vanilla,
    Fabric,
    Forge,
    NeoForge
}

internal enum LauncherTheme
{
    Violet,
    Ocean,
    Forest
}

internal enum LauncherIntroAnimation
{
    Fade,
    None
}

internal sealed class LauncherProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string MinecraftVersion { get; set; } = "";
    public ModLoader Loader { get; set; }
    public bool ForgeRedirectAcknowledged { get; set; }
    public int MaximumRamMb { get; set; } = 4096;
    public long PlayTimeSeconds { get; set; }

    public override string ToString() => Name;
}

internal sealed class LauncherState
{
    public List<LauncherProfile> Profiles { get; set; } = [];
    public List<FavoriteServer> FavoriteServers { get; set; } = [];
    public List<string> RecentProfileIds { get; set; } = [];
    public string? ActiveProfileId { get; set; }
    public bool ShowGameConsole { get; set; }
    public bool ShowDiscordActivity { get; set; }
    public bool ShowDiscordServer { get; set; }
    public bool StartWithWindows { get; set; }
    public bool StartFullscreen { get; set; }
    public bool MinimizeOnGameStart { get; set; }
    public int MaximumRamMb { get; set; } = 4096;
    public string? JavaPath { get; set; }
    public string? CustomBackgroundPath { get; set; }
    public LauncherTheme Theme { get; set; } = LauncherTheme.Violet;
    public LauncherIntroAnimation IntroAnimation { get; set; } = LauncherIntroAnimation.Fade;
}

internal sealed class ProfileStore
{
    private readonly object _stateLock = new();
    private readonly string _rootDirectory;
    private readonly string _statePath;

    public string RootDirectory => _rootDirectory;

    public ProfileStore()
        : this(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MinecraftClient"))
    {
    }

    internal ProfileStore(string rootDirectory)
    {
        _rootDirectory = Path.GetFullPath(rootDirectory);
        _statePath = Path.Combine(_rootDirectory, "profiles.json");
    }

    public LauncherState Load()
    {
        lock (_stateLock)
        {
            if (!File.Exists(_statePath))
                return new LauncherState();

            var state = System.Text.Json.JsonSerializer.Deserialize<LauncherState>(
                File.ReadAllText(_statePath),
                new System.Text.Json.JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });

            return state ?? throw new InvalidDataException("Die Profildatei ist leer oder ungültig.");
        }
    }

    public void Save(LauncherState state)
    {
        lock (_stateLock)
        {
            if (File.Exists(_statePath))
            {
                var existing = System.Text.Json.JsonSerializer.Deserialize<LauncherState>(
                    File.ReadAllText(_statePath));
                if (existing is not null)
                {
                    foreach (var profile in state.Profiles)
                    {
                        long savedPlayTime = existing.Profiles.FirstOrDefault(candidate =>
                            candidate.Id == profile.Id)?.PlayTimeSeconds ?? 0;
                        profile.PlayTimeSeconds = Math.Max(profile.PlayTimeSeconds, savedPlayTime);
                    }
                }
            }

            Directory.CreateDirectory(_rootDirectory);
            string temporaryPath = _statePath + ".tmp";
            string json = System.Text.Json.JsonSerializer.Serialize(
                state,
                new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(temporaryPath, json);
            File.Move(temporaryPath, _statePath, true);
        }
    }

    public void RecordPlayTime(string profileId, long elapsedSeconds)
    {
        if (elapsedSeconds <= 0) return;
        lock (_stateLock)
        {
            var state = Load();
            var profile = state.Profiles.FirstOrDefault(candidate => candidate.Id == profileId);
            if (profile is null) return;
            profile.PlayTimeSeconds = checked(profile.PlayTimeSeconds + elapsedSeconds);
            Save(state);
        }
    }

    public string GetProfileDirectory(LauncherProfile profile)
    {
        if (!Guid.TryParseExact(profile.Id, "N", out _))
        {
            throw new InvalidDataException("Das Profil hat eine ungültige Kennung.");
        }

        return Path.Combine(_rootDirectory, "Instances", profile.Id);
    }

    public string GetModsDirectory(LauncherProfile profile) =>
        Path.Combine(GetProfileDirectory(profile), "mods");

    public string GetIconPath(LauncherProfile profile) =>
        Path.Combine(GetProfileDirectory(profile), ".polskalauncher-profile-icon.png");

    public async Task<LauncherProfile> DuplicateAsync(
        LauncherState state, LauncherProfile source, CancellationToken cancellation)
    {
        if (!state.Profiles.Contains(source))
            throw new InvalidOperationException("Das zu kopierende Profil existiert nicht mehr.");

        string baseName = source.Name;
        string name = baseName + " (Kopie)";
        for (int number = 2; state.Profiles.Any(profile =>
                 string.Equals(profile.Name, name, StringComparison.OrdinalIgnoreCase)); number++)
            name = $"{baseName} (Kopie {number})";

        var copy = new LauncherProfile
        {
            Name = name,
            MinecraftVersion = source.MinecraftVersion,
            Loader = source.Loader,
            ForgeRedirectAcknowledged = source.ForgeRedirectAcknowledged
        };
        string sourceDirectory = GetProfileDirectory(source);
        string destination = GetProfileDirectory(copy);
        string staging = destination + ".copying-" + Guid.NewGuid().ToString("N");
        string? previousActiveId = state.ActiveProfileId;
        bool stagingCreated = false;
        bool moved = false;
        bool saved = false;
        try
        {
            if (Directory.Exists(destination) || Directory.Exists(staging))
                throw new IOException("Der Spielordner für die Kopie ist bereits vorhanden.");
            Directory.CreateDirectory(staging);
            stagingCreated = true;
            bool sourceExists;
            try
            {
                var attributes = File.GetAttributes(sourceDirectory);
                if ((attributes & FileAttributes.Directory) == 0)
                    throw new IOException("Der Spielordner des Profils ist kein Verzeichnis.");
                sourceExists = true;
            }
            catch (DirectoryNotFoundException) { sourceExists = false; }
            catch (FileNotFoundException) { sourceExists = false; }
            if (sourceExists)
                await CopyDirectoryAsync(sourceDirectory, staging, cancellation);
            cancellation.ThrowIfCancellationRequested();
            Directory.Move(staging, destination);
            stagingCreated = false;
            moved = true;
            state.Profiles.Add(copy);
            state.ActiveProfileId = copy.Id;
            Save(state);
            saved = true;
            return copy;
        }
        finally
        {
            if (!saved)
            {
                state.Profiles.Remove(copy);
                state.ActiveProfileId = previousActiveId;
                if (stagingCreated) Directory.Delete(staging, true);
                if (moved) Directory.Delete(destination, true);
            }
        }
    }

    private static async Task CopyDirectoryAsync(string source, string destination, CancellationToken cancellation)
    {
        var directories = new Stack<(string Source, string Destination)>();
        directories.Push((source, destination));
        while (directories.TryPop(out var directory))
        {
            cancellation.ThrowIfCancellationRequested();
            if ((File.GetAttributes(directory.Source) & FileAttributes.ReparsePoint) != 0)
                throw new IOException($"Verknüpfungen im Spielordner können nicht kopiert werden: {directory.Source}");
            foreach (string entry in Directory.EnumerateFileSystemEntries(directory.Source))
            {
                cancellation.ThrowIfCancellationRequested();
                FileAttributes attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException($"Verknüpfungen im Spielordner können nicht kopiert werden: {entry}");
                string target = Path.Combine(directory.Destination, Path.GetFileName(entry));
                if ((attributes & FileAttributes.Directory) != 0)
                {
                    Directory.CreateDirectory(target);
                    directories.Push((entry, target));
                    continue;
                }
                await using var input = new FileStream(entry, FileMode.Open, FileAccess.Read, FileShare.Read,
                    81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
                await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                    81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
                await input.CopyToAsync(output, cancellation);
            }
        }
    }
}
