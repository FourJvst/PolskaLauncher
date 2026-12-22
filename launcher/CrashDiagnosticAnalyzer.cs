using System.Text;
using System.Text.RegularExpressions;

namespace MinecraftClient;

internal static class CrashDiagnosticAnalyzer
{
    private const long MaximumLogBytes = 2 * 1024 * 1024;
    private static readonly Regex ModSectionPattern = new(
        @"^-- MOD (?<id>[A-Za-z0-9_.-]+) --(?<body>.*?)(?=^-- |\z)",
        RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.CultureInvariant);
    private static readonly Regex FailurePattern = new(
        @"(?m)^\s*Failure message:\s*(?<message>\S.*)$",
        RegexOptions.CultureInvariant);
    private static readonly Regex CausePattern = new(
        @"(?m)^\s*Caused by:\s*(?<cause>.+)$",
        RegexOptions.CultureInvariant);
    private static readonly Regex ExceptionPattern = new(
        @"(?m)^\s*(?<cause>(?:[\w$]+\.)*[\w$]*(?:Exception|Error)(?::.*)?)$",
        RegexOptions.CultureInvariant);
    private static readonly Regex JarPattern = new(
        @"(?<![\w.-])(?<file>[A-Za-z0-9_.+-]+\.jar)(?![\w.-])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static string Analyze(string instanceDirectory)
    {
        string crashDirectory = Path.Combine(instanceDirectory, "crash-reports");
        string? reportPath = Directory.Exists(crashDirectory)
            ? new DirectoryInfo(crashDirectory).EnumerateFiles("*.txt")
                .OrderByDescending(file => file.LastWriteTimeUtc)
                .Select(file => file.FullName)
                .FirstOrDefault()
            : null;
        string? logPath = Path.Combine(instanceDirectory, "logs", "latest.log");
        if (!File.Exists(logPath))
            logPath = null;

        string? path = reportPath ?? logPath;
        if (path is null)
            return "Für dieses Profil wurde noch kein Crash-Report oder Spiel-Log gefunden.";

        string content = ReadTail(path);
        var output = new StringBuilder();
        output.AppendLine(reportPath is null
            ? "Quelle: letztes Minecraft-Log (latest.log)"
            : $"Quelle: letzter Crash-Report ({Path.GetFileName(reportPath)})");

        MatchCollection causes = CausePattern.Matches(content);
        Match cause = causes.Count > 0 ? causes[^1] : ExceptionPattern.Match(content);
        if (cause.Success)
            output.AppendLine("Fehler: " + Limit(cause.Groups["cause"].Value.Trim(), 220));

        var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match section in ModSectionPattern.Matches(content))
        {
            string id = section.Groups["id"].Value;
            string message = FailurePattern.Match(section.Groups["body"].Value)
                .Groups["message"].Value.Trim();
            if (message.Length > 0 && !message.Equals("<none>", StringComparison.OrdinalIgnoreCase))
                candidates.Add(id);
        }

        if (candidates.Count == 0)
        {
            string modsDirectory = Path.Combine(instanceDirectory, "mods");
            if (Directory.Exists(modsDirectory))
            {
                var installedJars = Directory.EnumerateFiles(modsDirectory, "*.jar")
                    .Select(Path.GetFileName)
                    .Where(name => name is not null)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (Match match in JarPattern.Matches(content))
                {
                    string fileName = match.Groups["file"].Value;
                    if (installedJars.Contains(fileName))
                        candidates.Add(Path.GetFileNameWithoutExtension(fileName));
                }
            }
        }

        if (candidates.Count > 0)
            output.AppendLine("Mögliche Mod-Kandidaten: " + string.Join(", ", candidates.Take(5)));
        else
            output.AppendLine("Keine einzelne Mod ließ sich zuverlässig zuordnen.");

        if (reportPath is null)
        {
            string[] errors = Regex.Split(content, @"\r?\n")
                .Where(line => line.Contains("ERROR", StringComparison.OrdinalIgnoreCase) ||
                               line.Contains("Exception", StringComparison.OrdinalIgnoreCase) ||
                               line.Contains("Caused by:", StringComparison.OrdinalIgnoreCase))
                .TakeLast(3)
                .Select(line => Limit(line.Trim(), 180))
                .ToArray();
            if (errors.Length > 0)
                output.AppendLine("Letzte auffällige Logzeilen:\n" + string.Join("\n", errors));
        }

        output.Append("Hinweis: Die Zuordnung ist eine lokale Heuristik; Logs werden nicht hochgeladen.");
        return output.ToString();
    }

    private static string ReadTail(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        long start = Math.Max(0, stream.Length - MaximumLogBytes);
        stream.Seek(start, SeekOrigin.Begin);
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    private static string Limit(string value, int maximumLength) =>
        value.Length <= maximumLength ? value : value[..(maximumLength - 3)] + "...";
}
