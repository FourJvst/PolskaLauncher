using System.Security.Cryptography;
using System.Text.Json;

namespace MinecraftClient;

internal enum SkinModel
{
    Classic,
    Slim
}

internal sealed record SavedSkin(string Id, string Name, SkinModel Model, string Hash)
{
    public override string ToString() => $"{Name}  ·  {(Model == SkinModel.Slim ? "Alex" : "Steve")}";
}

internal sealed class SkinLibrary
{
    private readonly string _directory;

    public SkinLibrary() : this(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MinecraftClient", "Skins"))
    {
    }

    internal SkinLibrary(string directory) => _directory = directory;

    public IReadOnlyList<SavedSkin> Load()
    {
        if (!Directory.Exists(_directory))
        {
            return [];
        }

        var result = new List<SavedSkin>();
        foreach (string metadataPath in Directory.EnumerateFiles(_directory, "*.json"))
        {
            SavedSkin skin = JsonSerializer.Deserialize<SavedSkin>(File.ReadAllText(metadataPath)) ??
                throw new InvalidDataException($"Skin-Eintrag ist leer: {Path.GetFileName(metadataPath)}");
            if (!Guid.TryParseExact(skin.Id, "N", out _) ||
                !string.Equals(Path.GetFileNameWithoutExtension(metadataPath), skin.Id, StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(skin.Name) ||
                !Enum.IsDefined(skin.Model) ||
                skin.Hash is null || skin.Hash.Length != 64 || !skin.Hash.All(Uri.IsHexDigit))
            {
                throw new InvalidDataException($"Skin-Eintrag ist ungültig: {Path.GetFileName(metadataPath)}");
            }

            string skinPath = GetPath(skin);
            SkinUploader.ValidateSkinFile(skinPath);
            string actualHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(skinPath)));
            if (!string.Equals(skin.Hash, actualHash, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Die gespeicherte Skin-Datei für „{skin.Name}“ wurde verändert.");
            }
            result.Add(skin);
        }

        return result.OrderBy(skin => skin.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    public string GetPath(SavedSkin skin)
    {
        if (!Guid.TryParseExact(skin.Id, "N", out _))
        {
            throw new InvalidDataException("Der Skin hat eine ungültige Kennung.");
        }

        return Path.Combine(_directory, skin.Id + ".png");
    }

    public SavedSkin Save(string sourcePath, string name, SkinModel model)
    {
        SkinUploader.ValidateSkinFile(sourcePath);
        if (string.IsNullOrWhiteSpace(name) || !Enum.IsDefined(model))
        {
            throw new InvalidDataException("Skinname oder Modell ist ungültig.");
        }

        byte[] bytes = File.ReadAllBytes(sourcePath);
        string hash = Convert.ToHexString(SHA256.HashData(bytes));
        SavedSkin? existing = Load().FirstOrDefault(skin => skin.Model == model &&
            string.Equals(skin.Hash, hash, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            return existing;
        }

        Directory.CreateDirectory(_directory);
        var saved = new SavedSkin(Guid.NewGuid().ToString("N"), name.Trim(), model, hash);
        string pngPath = GetPath(saved);
        string metadataPath = Path.Combine(_directory, saved.Id + ".json");
        string temporaryPath = Path.Combine(_directory, saved.Id + ".json.tmp");
        bool pngCreated = false;
        bool temporaryCreated = false;
        try
        {
            using (var stream = new FileStream(pngPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                pngCreated = true;
                stream.Write(bytes);
            }
            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                temporaryCreated = true;
                JsonSerializer.Serialize(stream, saved);
            }
            File.Move(temporaryPath, metadataPath);
        }
        catch
        {
            if (pngCreated)
            {
                File.Delete(pngPath);
            }
            if (temporaryCreated)
            {
                File.Delete(temporaryPath);
            }
            throw;
        }

        return saved;
    }
}
