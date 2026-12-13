using System.Text.RegularExpressions;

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

    public static string SanitizeListName(string listName) =>
        Regex.Replace(listName, @"[./\\]", string.Empty);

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
