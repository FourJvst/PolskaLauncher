using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MinecraftClient;

internal sealed class FavoriteServer
{
    public string Name { get; set; } = "";
    public string Address { get; set; } = "";

    [System.Text.Json.Serialization.JsonIgnore]
    public string Status { get; set; } = "Noch nicht geprüft";

    public override string ToString() => $"{Name}  ·  {Address}  —  {Status}";
}

internal readonly record struct ServerEndpoint(string Host, int Port)
{
    public static ServerEndpoint Parse(string value)
    {
        string address = value.Trim();
        if (address.Length is 0 or > 253 || address.Any(char.IsWhiteSpace))
            throw new InvalidDataException("Gib eine gültige Serveradresse ein.");

        string host;
        int port = 25565;
        if (address[0] == '[')
        {
            int closingBracket = address.IndexOf(']');
            if (closingBracket < 0)
                throw new InvalidDataException("Die IPv6-Adresse ist ungültig.");
            host = address[1..closingBracket];
            string suffix = address[(closingBracket + 1)..];
            if (suffix.Length > 0 && (!suffix.StartsWith(':') ||
                !int.TryParse(suffix[1..], out port)))
                throw new InvalidDataException("Der Server-Port ist ungültig.");
        }
        else
        {
            int firstColon = address.IndexOf(':');
            int lastColon = address.LastIndexOf(':');
            if (firstColon >= 0 && firstColon == lastColon)
            {
                host = address[..firstColon];
                if (!int.TryParse(address[(firstColon + 1)..], out port))
                    throw new InvalidDataException("Der Server-Port ist ungültig.");
            }
            else
            {
                host = address;
            }
        }

        if (IPAddress.TryParse(host, out var ipAddress))
            host = ipAddress.ToString();
        else if (Uri.CheckHostName(host) != UriHostNameType.Dns)
            throw new InvalidDataException("Die Serveradresse muss ein gültiger Hostname oder eine IP-Adresse sein.");

        if (port is < 1 or > 65535)
            throw new InvalidDataException("Der Server-Port muss zwischen 1 und 65535 liegen.");
        return new ServerEndpoint(host, port);
    }

    public string ToLaunchArguments() => $" --server {Host} --port {Port}";
}

internal sealed class ServerFavoriteDialog : Form
{
    private readonly TextBox _name = new();
    private readonly TextBox _address = new();

    public ServerFavoriteDialog()
    {
        Text = "ZERO CLIENT · Server hinzufügen";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(440, 250);
        BackColor = Color.FromArgb(8, 7, 14);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10);

        var fields = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(22),
            ColumnCount = 1,
            RowCount = 4
        };
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        _name.Dock = DockStyle.Fill;
        _name.MaxLength = 40;
        _address.Dock = DockStyle.Fill;
        _address.MaxLength = 253;
        StyleInput(_name);
        StyleInput(_address);
        fields.Controls.Add(Field("Servername"), 0, 0);
        fields.Controls.Add(_name, 0, 1);
        fields.Controls.Add(Field("Adresse (z. B. mc.example.net)"), 0, 2);
        fields.Controls.Add(_address, 0, 3);

        var add = new Button
        {
            Text = "HINZUFÜGEN",
            Dock = DockStyle.Fill,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(139, 53, 255),
            ForeColor = Color.White
        };
        add.FlatAppearance.BorderSize = 0;
        add.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(_name.Text))
            {
                MessageBox.Show(this, "Gib einen Servernamen ein.", "Name fehlt",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                _name.Focus();
                return;
            }
            try
            {
                _ = ServerEndpoint.Parse(_address.Text);
            }
            catch (InvalidDataException exception)
            {
                MessageBox.Show(this, exception.Message, "Adresse ungültig",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                _address.Focus();
                return;
            }
            DialogResult = DialogResult.OK;
            Close();
        };
        var cancel = new Button
        {
            Text = "Abbrechen",
            DialogResult = DialogResult.Cancel,
            Dock = DockStyle.Fill,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(24, 21, 34),
            ForeColor = Color.White
        };
        cancel.FlatAppearance.BorderSize = 0;
        var footer = new TableLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 62,
            Padding = new Padding(22, 8, 22, 12),
            ColumnCount = 2,
            RowCount = 1
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        footer.Controls.Add(cancel, 0, 0);
        footer.Controls.Add(add, 1, 0);
        Controls.Add(fields);
        Controls.Add(footer);
        AcceptButton = add;
        CancelButton = cancel;
    }

    public FavoriteServer CreateFavorite()
    {
        var endpoint = ServerEndpoint.Parse(_address.Text);
        return new FavoriteServer
        {
            Name = _name.Text.Trim(),
            Address = (endpoint.Host.Contains(':') ? $"[{endpoint.Host}]" : endpoint.Host) +
                      (endpoint.Port == 25565 ? "" : $":{endpoint.Port}")
        };
    }

    private static Label Field(string text) => new()
    {
        Text = text,
        ForeColor = Color.FromArgb(148, 143, 160),
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft
    };

    private static void StyleInput(TextBox input)
    {
        input.BackColor = Color.FromArgb(18, 16, 28);
        input.ForeColor = Color.White;
        input.BorderStyle = BorderStyle.FixedSingle;
    }
}

internal static class MinecraftServerPinger
{
    public static async Task<string> PingAsync(ServerEndpoint endpoint, CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        using var client = new TcpClient();
        await client.ConnectAsync(endpoint.Host, endpoint.Port, timeout.Token).ConfigureAwait(false);
        using NetworkStream stream = client.GetStream();

        using (var handshake = new MemoryStream())
        {
            WriteVarInt(handshake, 0);
            WriteVarInt(handshake, int.MaxValue);
            WriteString(handshake, endpoint.Host);
            handshake.WriteByte((byte)(endpoint.Port >> 8));
            handshake.WriteByte((byte)endpoint.Port);
            WriteVarInt(handshake, 1);
            await WritePacketAsync(stream, handshake.ToArray(), timeout.Token).ConfigureAwait(false);
        }
        await WritePacketAsync(stream, [0], timeout.Token).ConfigureAwait(false);

        int packetLength = await ReadVarIntAsync(stream, timeout.Token).ConfigureAwait(false);
        int packetId = await ReadVarIntAsync(stream, timeout.Token).ConfigureAwait(false);
        int jsonLength = await ReadVarIntAsync(stream, timeout.Token).ConfigureAwait(false);
        if (packetLength < 2 || packetLength > 1_048_576 || packetId != 0 ||
            jsonLength < 1 || jsonLength > 1_048_576 || jsonLength > packetLength)
            throw new InvalidDataException("Der Server hat eine ungültige Statusantwort gesendet.");

        byte[] response = await ReadExactlyAsync(stream, jsonLength, timeout.Token).ConfigureAwait(false);
        using var document = JsonDocument.Parse(response);
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Der Server hat eine ungültige Statusantwort gesendet.");
        string version = root.TryGetProperty("version", out var versionElement) &&
                         versionElement.ValueKind == JsonValueKind.Object &&
                         versionElement.TryGetProperty("name", out var versionName) &&
                         versionName.ValueKind == JsonValueKind.String
            ? versionName.GetString() ?? ""
            : "";
        string players = root.TryGetProperty("players", out var playersElement) &&
                         playersElement.ValueKind == JsonValueKind.Object &&
                         playersElement.TryGetProperty("online", out var online) &&
                         online.TryGetInt32(out int onlineCount) &&
                         playersElement.TryGetProperty("max", out var maximum) &&
                         maximum.TryGetInt32(out int maximumCount)
            ? $"{onlineCount}/{maximumCount}"
            : "";
        return string.IsNullOrWhiteSpace(players)
            ? $"Online{(version.Length > 0 ? $" · {version}" : "")}"
            : $"Online · {players}{(version.Length > 0 ? $" · {version}" : "")}";
    }

    private static async Task WritePacketAsync(NetworkStream stream, byte[] payload, CancellationToken cancellation)
    {
        using var packet = new MemoryStream();
        WriteVarInt(packet, payload.Length);
        packet.Write(payload);
        byte[] bytes = packet.ToArray();
        await stream.WriteAsync(bytes, 0, bytes.Length, cancellation).ConfigureAwait(false);
    }

    private static async Task<int> ReadVarIntAsync(NetworkStream stream, CancellationToken cancellation)
    {
        int result = 0;
        int position = 0;
        byte[] single = new byte[1];
        while (position < 35)
        {
            int read = await stream.ReadAsync(single, 0, 1, cancellation).ConfigureAwait(false);
            if (read == 0) throw new EndOfStreamException("Der Server hat die Verbindung geschlossen.");
            byte value = single[0];
            result |= (value & 0x7f) << position;
            if ((value & 0x80) == 0) return result;
            position += 7;
        }
        throw new InvalidDataException("Der Server hat eine ungültige Antwort gesendet.");
    }

    private static async Task<byte[]> ReadExactlyAsync(
        NetworkStream stream, int length, CancellationToken cancellation)
    {
        byte[] bytes = new byte[length];
        int offset = 0;
        while (offset < bytes.Length)
        {
            int read = await stream.ReadAsync(bytes, offset, bytes.Length - offset, cancellation)
                .ConfigureAwait(false);
            if (read == 0) throw new EndOfStreamException("Die Serverantwort war unvollständig.");
            offset += read;
        }
        return bytes;
    }

    private static void WriteString(Stream stream, string value)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(value);
        WriteVarInt(stream, bytes.Length);
        stream.Write(bytes);
    }

    private static void WriteVarInt(Stream stream, int value)
    {
        uint unsigned = unchecked((uint)value);
        while ((unsigned & ~0x7fu) != 0)
        {
            stream.WriteByte((byte)((unsigned & 0x7f) | 0x80));
            unsigned >>= 7;
        }
        stream.WriteByte((byte)unsigned);
    }
}

internal static class ProfilePackageStore
{
    private const int MaximumEntries = 20_000;
    private const long MaximumExpandedBytes = 2L * 1024 * 1024 * 1024;
    private static readonly HashSet<string> ExcludedFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "assets", "libraries", "versions", "logs", "crash-reports", "natives", "downloads", "screenshots"
    };
    private static readonly HashSet<string> ExcludedFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        "servers.dat", "usercache.json", "usernamecache.json", "launcher_accounts.json",
        "launcher_profiles.json", "accounts.json"
    };
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static void Export(LauncherProfile profile, string sourceDirectory, string packagePath, bool includeWorlds)
    {
        string temporary = packagePath + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            using (var archive = ZipFile.Open(temporary, ZipArchiveMode.Create))
            {
                var manifest = archive.CreateEntry("manifest.json", CompressionLevel.Optimal);
                var exportProfile = new LauncherProfile
                {
                    Name = profile.Name,
                    MinecraftVersion = profile.MinecraftVersion,
                    Loader = profile.Loader,
                    MaximumRamMb = profile.MaximumRamMb,
                    ForgeRedirectAcknowledged = profile.ForgeRedirectAcknowledged
                };
                using (var output = manifest.Open())
                    JsonSerializer.Serialize(output, exportProfile, JsonOptions);

                if (Directory.Exists(sourceDirectory))
                {
                    string[] files = EnumerateFiles(sourceDirectory, includeWorlds).ToArray();
                    if (files.Length + 1 > MaximumEntries ||
                        files.Sum(file => new FileInfo(file).Length) > MaximumExpandedBytes)
                        throw new InvalidDataException("Das Profilpaket wäre zu groß zum Teilen.");
                    foreach (string file in files)
                    {
                        string relative = Path.GetRelativePath(sourceDirectory, file);
                        string entryName = "instance/" + relative.Replace('\\', '/');
                        archive.CreateEntryFromFile(file, entryName, CompressionLevel.Optimal);
                    }
                }
            }
            File.Move(temporary, packagePath, true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    public static LauncherProfile Import(
        string packagePath, LauncherState state, ProfileStore store)
    {
        using var archive = ZipFile.OpenRead(packagePath);
        if (archive.Entries.Count is < 1 or > MaximumEntries)
            throw new InvalidDataException("Das Profilpaket enthält eine ungültige Anzahl an Dateien.");

        ZipArchiveEntry[] manifests = archive.Entries
            .Where(entry => entry.FullName == "manifest.json")
            .ToArray();
        if (manifests.Length != 1 || manifests[0].Length > 64 * 1024)
            throw new InvalidDataException("Das Profilpaket enthält keine gültige ZERO CLIENT-Datei.");
        using var manifestStream = manifests[0].Open();
        var source = JsonSerializer.Deserialize<LauncherProfile>(manifestStream) ??
                     throw new InvalidDataException("Die Profildaten im Paket sind ungültig.");
        ValidateProfile(source);

        long expandedBytes = 0;
        var files = new List<(ZipArchiveEntry Entry, string RelativePath)>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.Entries)
        {
            if (entry.FullName == "manifest.json") continue;
            string relative = ValidateInstanceEntryForBackup(entry);
            if (!seenPaths.Add(relative))
                throw new InvalidDataException("Das Profilpaket enthält doppelte Dateipfade.");
            expandedBytes = checked(expandedBytes + entry.Length);
            if (expandedBytes > MaximumExpandedBytes)
                throw new InvalidDataException("Das Profilpaket ist zu groß.");
            files.Add((entry, relative));
        }

        string name = MakeUniqueName(state, source.Name + " (Import)");
        var profile = new LauncherProfile
        {
            Name = name,
            MinecraftVersion = source.MinecraftVersion,
            Loader = source.Loader,
            MaximumRamMb = IsValidRam(source.MaximumRamMb) ? source.MaximumRamMb : 4096,
            ForgeRedirectAcknowledged = source.ForgeRedirectAcknowledged
        };
        string destination = store.GetProfileDirectory(profile);
        string staging = destination + ".importing-" + Guid.NewGuid().ToString("N");
        bool stagingCreated = false;
        bool moved = false;
        bool saved = false;
        string? previousActiveId = state.ActiveProfileId;
        try
        {
            if (Directory.Exists(destination) || Directory.Exists(staging))
                throw new IOException("Der Zielordner für das importierte Profil existiert bereits.");
            Directory.CreateDirectory(staging);
            stagingCreated = true;
            foreach (var (entry, relative) in files)
            {
                string target = ResolveInside(staging, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                using Stream input = entry.Open();
                using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                CopyLimited(input, output, entry.Length);
            }
            Directory.Move(staging, destination);
            stagingCreated = false;
            moved = true;
            state.Profiles.Add(profile);
            state.ActiveProfileId = profile.Id;
            store.Save(state);
            saved = true;
            return profile;
        }
        finally
        {
            if (!saved)
            {
                state.Profiles.Remove(profile);
                state.ActiveProfileId = previousActiveId;
                if (stagingCreated && Directory.Exists(staging)) Directory.Delete(staging, true);
                if (moved && Directory.Exists(destination)) Directory.Delete(destination, true);
            }
        }
    }

    private static IEnumerable<string> EnumerateFiles(string root, bool includeWorlds)
    {
        if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Ein verknüpfter Profilordner kann nicht exportiert werden.");
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.TryPop(out string? directory))
        {
            foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
            {
                FileAttributes attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException($"Verknüpfungen können nicht geteilt werden: {entry}");
                string relative = Path.GetRelativePath(root, entry);
                string firstSegment = relative.Split(Path.DirectorySeparatorChar)[0];
                if ((attributes & FileAttributes.Directory) != 0)
                {
                    if (ExcludedFolders.Contains(firstSegment) ||
                        (!includeWorlds && string.Equals(firstSegment, "saves", StringComparison.OrdinalIgnoreCase)))
                        continue;
                    pending.Push(entry);
                }
                else if (ExcludedFolders.Contains(firstSegment) ||
                         ExcludedFiles.Contains(Path.GetFileName(entry)) ||
                         (!includeWorlds && string.Equals(firstSegment, "saves", StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }
                else
                {
                    yield return entry;
                }
            }
        }
    }

    internal static string ValidateInstanceEntryForBackup(ZipArchiveEntry entry)
    {
        if ((entry.ExternalAttributes >> 16 & 0xf000) == 0xa000)
            throw new InvalidDataException("Verknüpfungen im Profilpaket werden nicht unterstützt.");
        string name = entry.FullName;
        if (!name.StartsWith("instance/", StringComparison.Ordinal) || name.Contains('\\') ||
            name.Contains(':') || name.EndsWith('/'))
            throw new InvalidDataException("Das Profilpaket enthält einen ungültigen Dateipfad.");
        string relative = name["instance/".Length..];
        string[] segments = relative.Split('/');
        if (segments.Length == 0 || segments.Any(segment =>
                segment.Length == 0 || segment is "." or ".."))
            throw new InvalidDataException("Das Profilpaket enthält einen unsicheren Dateipfad.");
        return relative.Replace('/', Path.DirectorySeparatorChar);
    }

    private static string ResolveInside(string root, string relative)
    {
        string fullRoot = Path.GetFullPath(root) + Path.DirectorySeparatorChar;
        string target = Path.GetFullPath(Path.Combine(root, relative));
        if (!target.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Der Profilpfad liegt außerhalb des Zielordners.");
        return target;
    }

    internal static void ValidateProfile(LauncherProfile profile)
    {
        if (string.IsNullOrWhiteSpace(profile.Name) || profile.Name.Length > 32 ||
            profile.Name.Any(char.IsControl) ||
            string.IsNullOrWhiteSpace(profile.MinecraftVersion) || profile.MinecraftVersion.Length > 32 ||
            profile.MinecraftVersion.Any(character =>
                !char.IsAsciiLetterOrDigit(character) && character is not '.' and not '-' and not '_') ||
            !Enum.IsDefined(profile.Loader))
            throw new InvalidDataException("Das Profilpaket enthält ungültige Profildaten.");
    }

    internal static bool IsValidRam(int value) =>
        value is 2048 or 3072 or 4096 or 6144 or 8192 or 10240 or 12288 or 16384;

    private static string MakeUniqueName(LauncherState state, string baseName)
    {
        baseName = baseName[..Math.Min(baseName.Length, 32)];
        string name = baseName;
        for (int number = 2; state.Profiles.Any(profile =>
                 string.Equals(profile.Name, name, StringComparison.OrdinalIgnoreCase)); number++)
        {
            string suffix = $" {number}";
            name = baseName[..Math.Min(baseName.Length, 32 - suffix.Length)] + suffix;
        }
        return name;
    }

    private static void CopyLimited(Stream input, Stream output, long expectedLength)
    {
        byte[] buffer = new byte[81920];
        long copied = 0;
        int read;
        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            copied = checked(copied + read);
            if (copied > expectedLength || copied > MaximumExpandedBytes)
                throw new InvalidDataException("Eine Datei im Profilpaket ist größer als angegeben.");
            output.Write(buffer, 0, read);
        }
        if (copied != expectedLength)
            throw new InvalidDataException("Eine Datei im Profilpaket ist unvollständig.");
    }
}

internal static class ProfileBackupStore
{
    private const int MaximumRestorePoints = 5;
    private const int MaximumEntries = 20_000;
    private const long MaximumExpandedBytes = 2L * 1024 * 1024 * 1024;
    private static readonly string[] TrackedDirectories = ["mods", "config", "resourcepacks", "shaderpacks"];
    private static readonly string[] TrackedFiles = ["options.txt", "servers.dat"];
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string GetDirectory(ProfileStore store, LauncherProfile profile) =>
        Path.Combine(store.RootDirectory, "Backups", profile.Id);

    public static IReadOnlyList<string> List(ProfileStore store, LauncherProfile profile)
    {
        string directory = GetDirectory(store, profile);
        if (!Directory.Exists(directory)) return [];
        return Directory.GetFiles(directory, "*.zip")
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .ToArray();
    }

    public static string? CreateRestorePoint(
        ProfileStore store, LauncherProfile profile, string? preserveBackupPath = null)
    {
        string profileDirectory = store.GetProfileDirectory(profile);
        string directory = GetDirectory(store, profile);
        Directory.CreateDirectory(directory);
        var files = EnumerateTrackedFiles(profileDirectory).ToArray();
        if (files.Length + 1 > MaximumEntries ||
            files.Sum(file => new FileInfo(file).Length) > MaximumExpandedBytes)
            throw new InvalidDataException("Der Sicherungspunkt wäre zu groß.");
        string fingerprint = GetFingerprint(profile, profileDirectory, files);
        string? latest = List(store, profile).FirstOrDefault();
        if (latest is not null && string.Equals(ReadManifest(latest).Fingerprint, fingerprint,
                StringComparison.Ordinal))
            return null;

        var manifest = new ProfileBackupManifest
        {
            Profile = CopyProfile(profile),
            Fingerprint = fingerprint,
            CreatedUtc = DateTimeOffset.UtcNow
        };
        string path = Path.Combine(directory,
            $"restorepoint-{DateTime.UtcNow:yyyyMMdd-HHmmssfff}-{Guid.NewGuid():N}.zip");
        string temporary = path + ".tmp";
        try
        {
            using (var archive = ZipFile.Open(temporary, ZipArchiveMode.Create))
            {
                var manifestEntry = archive.CreateEntry("manifest.json", CompressionLevel.Optimal);
                using (var output = manifestEntry.Open())
                    JsonSerializer.Serialize(output, manifest, JsonOptions);
                foreach (string file in files)
                {
                    string relative = Path.GetRelativePath(profileDirectory, file);
                    archive.CreateEntryFromFile(file, "instance/" + relative.Replace('\\', '/'),
                        CompressionLevel.Optimal);
                }
            }
            File.Move(temporary, path);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }

        string[] backups = List(store, profile).ToArray();
        var retained = backups.Take(MaximumRestorePoints)
            .Select(Path.GetFullPath)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (preserveBackupPath is not null)
        {
            string preserve = Path.GetFullPath(preserveBackupPath);
            if (backups.Any(path => string.Equals(Path.GetFullPath(path), preserve,
                    StringComparison.OrdinalIgnoreCase)) && !retained.Contains(preserve))
            {
                if (retained.Count == MaximumRestorePoints)
                    retained.Remove(Path.GetFullPath(backups[MaximumRestorePoints - 1]));
                retained.Add(preserve);
            }
        }
        foreach (string old in backups)
            if (!retained.Contains(Path.GetFullPath(old))) File.Delete(old);
        return path;
    }

    public static LauncherProfile Restore(
        string backupPath, ProfileStore store, LauncherState state, LauncherProfile targetProfile)
    {
        CreateRestorePoint(store, targetProfile, backupPath);
        using var archive = ZipFile.OpenRead(backupPath);
        if (archive.Entries.Count > MaximumEntries)
            throw new InvalidDataException("Der Wiederherstellungspunkt enthält zu viele Dateien.");
        ZipArchiveEntry[] manifests = archive.Entries
            .Where(entry => entry.FullName == "manifest.json")
            .ToArray();
        if (manifests.Length != 1 || manifests[0].Length > 64 * 1024)
            throw new InvalidDataException("Der Wiederherstellungspunkt ist ungültig.");
        using var manifestStream = manifests[0].Open();
        var manifest = JsonSerializer.Deserialize<ProfileBackupManifest>(manifestStream) ??
                       throw new InvalidDataException("Die Sicherungsdaten sind ungültig.");
        if (manifest.Profile is null || manifest.Profile.Id != targetProfile.Id ||
            string.IsNullOrEmpty(manifest.Fingerprint))
            throw new InvalidDataException("Die Sicherungsdaten sind unvollständig.");
        ProfilePackageStore.ValidateProfile(manifest.Profile);

        string staging = Path.Combine(Path.GetDirectoryName(store.GetProfileDirectory(targetProfile))!,
            ".restore-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        var allowedFiles = new HashSet<string>(TrackedFiles, StringComparer.OrdinalIgnoreCase);
        var allowedDirectories = new HashSet<string>(TrackedDirectories, StringComparer.OrdinalIgnoreCase);
        var extracted = new List<(ZipArchiveEntry Entry, string RelativePath)>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long expandedBytes = 0;
        try
        {
            foreach (var entry in archive.Entries)
            {
                if (entry.FullName == "manifest.json") continue;
                string relative = ProfilePackageStore.ValidateInstanceEntryForBackup(entry);
                string firstSegment = relative.Split(Path.DirectorySeparatorChar)[0];
                if (!allowedDirectories.Contains(firstSegment) &&
                    (relative.Contains(Path.DirectorySeparatorChar) || !allowedFiles.Contains(firstSegment)))
                    throw new InvalidDataException("Die Sicherung enthält einen nicht unterstützten Pfad.");
                if (!seenPaths.Add(relative))
                    throw new InvalidDataException("Die Sicherung enthält doppelte Dateipfade.");
                expandedBytes = checked(expandedBytes + entry.Length);
                if (expandedBytes > MaximumExpandedBytes)
                    throw new InvalidDataException("Der Wiederherstellungspunkt ist zu groß.");
                extracted.Add((entry, relative));
            }

            foreach (var (entry, relative) in extracted)
            {
                string target = Path.GetFullPath(Path.Combine(staging, relative));
                string stagingRoot = Path.GetFullPath(staging) + Path.DirectorySeparatorChar;
                if (!target.StartsWith(stagingRoot, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Der Wiederherstellungspunkt enthält einen unsicheren Pfad.");
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                using Stream input = entry.Open();
                using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                CopyLimited(input, output, entry.Length);
            }

            string profileDirectory = store.GetProfileDirectory(targetProfile);
            var changes = new List<RestoreSwap>();
            try
            {
                foreach (string name in TrackedDirectories.Concat(TrackedFiles))
                {
                    string current = Path.Combine(profileDirectory, name);
                    string staged = Path.Combine(staging, name);
                    string saved = Path.Combine(staging, ".previous", name);
                    bool currentExists = Directory.Exists(current) || File.Exists(current);
                    bool stagedExists = Directory.Exists(staged) || File.Exists(staged);
                    if (!currentExists && !stagedExists) continue;
                    var change = new RestoreSwap(current, saved, currentExists);
                    changes.Add(change);
                    if (currentExists)
                    {
                        if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                            throw new IOException($"Verknüpfung kann nicht wiederhergestellt werden: {current}");
                        Directory.CreateDirectory(Path.GetDirectoryName(saved)!);
                        if (Directory.Exists(current)) Directory.Move(current, saved);
                        else File.Move(current, saved);
                    }
                    if (Directory.Exists(staged))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(current)!);
                        Directory.Move(staged, current);
                        change.Installed = true;
                    }
                    else if (File.Exists(staged))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(current)!);
                        File.Move(staged, current);
                        change.Installed = true;
                    }
                }

                ProfilePackageStore.ValidateProfile(manifest.Profile);
                LauncherProfile previousProfile = CopyProfile(targetProfile);
                LauncherProfile restored = CopyProfile(manifest.Profile);
                targetProfile.MinecraftVersion = restored.MinecraftVersion;
                targetProfile.Loader = restored.Loader;
                targetProfile.MaximumRamMb = ProfilePackageStore.IsValidRam(restored.MaximumRamMb)
                    ? restored.MaximumRamMb
                    : 4096;
                targetProfile.ForgeRedirectAcknowledged = restored.ForgeRedirectAcknowledged;
                try
                {
                    store.Save(state);
                }
                catch
                {
                    targetProfile.MinecraftVersion = previousProfile.MinecraftVersion;
                    targetProfile.Loader = previousProfile.Loader;
                    targetProfile.MaximumRamMb = previousProfile.MaximumRamMb;
                    targetProfile.ForgeRedirectAcknowledged = previousProfile.ForgeRedirectAcknowledged;
                    throw;
                }
            }
            catch
            {
                RollBackSwaps(changes);
                throw;
            }
            return targetProfile;
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
        }
    }

    private static IEnumerable<string> EnumerateTrackedFiles(string profileDirectory)
    {
        foreach (string directoryName in TrackedDirectories)
        {
            string root = Path.Combine(profileDirectory, directoryName);
            if (!Directory.Exists(root)) continue;
            if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
                throw new IOException($"Verknüpfungen können nicht gesichert werden: {root}");
            var pending = new Stack<string>();
            pending.Push(root);
            while (pending.TryPop(out string? current))
            {
                foreach (string entry in Directory.EnumerateFileSystemEntries(current))
                {
                    if ((File.GetAttributes(entry) & FileAttributes.ReparsePoint) != 0)
                        throw new IOException($"Verknüpfungen können nicht gesichert werden: {entry}");
                    if (Directory.Exists(entry)) pending.Push(entry);
                    else yield return entry;
                }
            }
        }
        foreach (string fileName in TrackedFiles)
        {
            string file = Path.Combine(profileDirectory, fileName);
            if (File.Exists(file))
            {
                if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException($"Verknüpfungen können nicht gesichert werden: {file}");
                yield return file;
            }
        }
    }

    private static string GetFingerprint(
        LauncherProfile profile, string profileDirectory, IReadOnlyList<string> files)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        string metadata = $"{profile.MinecraftVersion}\n{profile.Loader}\n{profile.MaximumRamMb}\n";
        hash.AppendData(Encoding.UTF8.GetBytes(metadata));
        foreach (string file in files.OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
        {
            hash.AppendData(Encoding.UTF8.GetBytes(
                Path.GetRelativePath(profileDirectory, file).Replace('\\', '/') + "\n"));
            using var input = File.OpenRead(file);
            hash.AppendData(SHA256.HashData(input));
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static ProfileBackupManifest ReadManifest(string path)
    {
        using var archive = ZipFile.OpenRead(path);
        var entry = archive.GetEntry("manifest.json") ??
                    throw new InvalidDataException("Die Sicherung enthält keine Profildaten.");
        if (entry.Length > 64 * 1024)
            throw new InvalidDataException("Die Profildaten der Sicherung sind ungültig.");
        using var stream = entry.Open();
        return JsonSerializer.Deserialize<ProfileBackupManifest>(stream) ??
               throw new InvalidDataException("Die Profildaten der Sicherung sind ungültig.");
    }

    private static LauncherProfile CopyProfile(LauncherProfile profile) => new()
    {
        Id = profile.Id,
        Name = profile.Name,
        MinecraftVersion = profile.MinecraftVersion,
        Loader = profile.Loader,
        MaximumRamMb = profile.MaximumRamMb,
        ForgeRedirectAcknowledged = profile.ForgeRedirectAcknowledged
    };

    private static void CopyLimited(Stream input, Stream output, long expectedLength)
    {
        byte[] buffer = new byte[81920];
        long copied = 0;
        int read;
        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            copied = checked(copied + read);
            if (copied > expectedLength || copied > MaximumExpandedBytes)
                throw new InvalidDataException("Eine Datei in der Sicherung ist größer als angegeben.");
            output.Write(buffer, 0, read);
        }
        if (copied != expectedLength)
            throw new InvalidDataException("Eine Datei in der Sicherung ist unvollständig.");
    }

    private static void RollBackSwaps(List<RestoreSwap> changes)
    {
        foreach (var change in changes.AsEnumerable().Reverse())
        {
            if (change.Installed)
            {
                if (Directory.Exists(change.Current)) Directory.Delete(change.Current, true);
                else if (File.Exists(change.Current)) File.Delete(change.Current);
            }
            if (change.HadOriginal)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(change.Current)!);
                if (Directory.Exists(change.Saved)) Directory.Move(change.Saved, change.Current);
                else if (File.Exists(change.Saved)) File.Move(change.Saved, change.Current);
            }
        }
    }

    private sealed class ProfileBackupManifest
    {
        public LauncherProfile Profile { get; set; } = new();
        public string Fingerprint { get; set; } = "";
        public DateTimeOffset CreatedUtc { get; set; }
    }

    private sealed class RestoreSwap(string current, string saved, bool hadOriginal)
    {
        public string Current { get; } = current;
        public string Saved { get; } = saved;
        public bool HadOriginal { get; } = hadOriginal;
        public bool Installed { get; set; }
    }
}
