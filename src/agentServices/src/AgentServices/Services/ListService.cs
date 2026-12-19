using System.Text.RegularExpressions;
using AgentServices.Models;

namespace AgentServices.Services;

public class ListService
{
    private readonly ILogger<ListService> _logger;

    public string DataDirectory { get; }

    public ListService(IConfiguration config, ILogger<ListService> logger)
    {
        DataDirectory = config["DataDirectory"] ?? "./Data";
        _logger = logger;
    }

    private static readonly Regex ValidName = new("^[a-z0-9_-]+$", RegexOptions.Compiled);

    // Trims and lowercases a classification name; rejects anything that isn't [a-z0-9_-]+
    public static bool TryNormalizeName(string? raw, out string name)
    {
        name = raw?.Trim().ToLowerInvariant() ?? string.Empty;
        return ValidName.IsMatch(name);
    }

    private static readonly Regex ValidDomain = new(@"^([a-z0-9-]+\.)+[a-z0-9-]+$", RegexOptions.Compiled);

    // Trims and lowercases a domain; rejects anything without at least two dot-separated parts
    public static bool TryNormalizeDomain(string? raw, out string domain)
    {
        domain = raw?.Trim().ToLowerInvariant() ?? string.Empty;
        return ValidDomain.IsMatch(domain);
    }

    public bool? Search(string listName, string value)
    {
        if (!Directory.Exists(DataDirectory))
            throw new DirectoryNotFoundException($"DataDirectory '{DataDirectory}' does not exist or is not accessible.");

        var filePath = Path.Combine(DataDirectory, $"{listName}.txt");
        if (!File.Exists(filePath))
            return null;

        return File.ReadLines(filePath)
            .Any(line => line.Equals(value, StringComparison.OrdinalIgnoreCase));
    }

    public string? Classify(string value)
    {
        if (!Directory.Exists(DataDirectory))
            throw new DirectoryNotFoundException($"DataDirectory '{DataDirectory}' does not exist or is not accessible.");

        foreach (var file in Directory.GetFiles(DataDirectory, "*.txt"))
        {
            var listName = Path.GetFileNameWithoutExtension(file);
            if (Search(listName, value) == true)
                return listName;
        }

        return null;
    }

    public void AddToClassification(string classification, string value)
    {
        if (!Directory.Exists(DataDirectory))
            throw new DirectoryNotFoundException($"DataDirectory '{DataDirectory}' does not exist or is not accessible.");

        var filePath = Path.Combine(DataDirectory, $"{classification}.txt");

        try
        {
            if (!File.Exists(filePath))
            {
                using (File.Create(filePath))
                {
                }
            }

            EnsureTrailingNewLine(filePath);
            File.AppendAllText(filePath, $"{value}{Environment.NewLine}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to add value to classification {Classification} in data directory {DataDirectory}", classification, DataDirectory);
            throw new InvalidOperationException($"Unable to add value to classification '{classification}'.", ex);
        }
    }

    // Returns false when the classification already exists (its file is left untouched)
    public bool AddClassification(string name)
    {
        var filePath = ClassificationPath(name);
        if (File.Exists(filePath))
            return false;

        using (File.Create(filePath))
        {
        }
        return true;
    }

    public IReadOnlyList<string> GetClassifications() =>
        Directory.GetFiles(EnsureDataDirectory(), "*.txt")
            .Select(Path.GetFileNameWithoutExtension)
            .OfType<string>()
            .Order(StringComparer.Ordinal)
            .ToList();

    // Returns null when the classification doesn't exist
    public IReadOnlyList<string>? GetClassificationList(string name)
    {
        var filePath = ClassificationPath(name);
        if (!File.Exists(filePath))
            return null;

        return File.ReadLines(filePath)
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .ToList();
    }

    // Returns false when the classification doesn't exist
    public bool DeleteClassification(string name)
    {
        var filePath = ClassificationPath(name);
        if (!File.Exists(filePath))
            return false;

        File.Delete(filePath);
        return true;
    }

    // Returns the entries in domains/*.txt that are the domain or a parent of it, most specific first
    public IReadOnlyList<DomainMatch> MatchDomain(string domain)
    {
        var domainsDirectory = Path.Combine(EnsureDataDirectory(), "domains");
        if (!Directory.Exists(domainsDirectory))
            return [];

        return Directory.GetFiles(domainsDirectory, "*.txt")
            .SelectMany(file => ReadDomains(file)
                .Where(entry => domain == entry || domain.EndsWith($".{entry}", StringComparison.Ordinal))
                .Select(entry => new DomainMatch(entry, Path.GetFileNameWithoutExtension(file))))
            .Distinct()
            .OrderByDescending(match => match.Domain.Length)
            .ThenBy(match => match.Classification, StringComparer.Ordinal)
            .ToList();
    }

    private IEnumerable<string> ReadDomains(string filePath)
    {
        foreach (var line in File.ReadLines(filePath).Where(line => !string.IsNullOrWhiteSpace(line)))
        {
            if (TryNormalizeDomain(line, out var entry))
                yield return entry;
            else
                _logger.LogWarning("Skipped invalid domain {Domain} in {File}", line, filePath);
        }
    }

    private string ClassificationPath(string name) => Path.Combine(EnsureDataDirectory(), $"{name}.txt");

    private string EnsureDataDirectory()
    {
        if (!Directory.Exists(DataDirectory))
            throw new DirectoryNotFoundException($"DataDirectory '{DataDirectory}' does not exist or is not accessible.");
        return DataDirectory;
    }

    private static void EnsureTrailingNewLine(string filePath)
    {
        var fileInfo = new FileInfo(filePath);
        if (fileInfo.Length == 0)
            return;

        using var stream = new FileStream(filePath, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
        stream.Seek(-1, SeekOrigin.End);
        var lastByte = stream.ReadByte();

        var isLineFeed = lastByte == '\n';
        var isCarriageReturn = lastByte == '\r';

        if (!isLineFeed && !isCarriageReturn)
        {
            stream.Seek(0, SeekOrigin.End);
            var newlineBytes = System.Text.Encoding.UTF8.GetBytes(Environment.NewLine);
            stream.Write(newlineBytes, 0, newlineBytes.Length);
        }
    }
}
