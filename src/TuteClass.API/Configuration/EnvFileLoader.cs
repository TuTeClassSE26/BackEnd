namespace TuteClass.API.Configuration;

public static class EnvFileLoader
{
    public static void Load(string fileName = ".env")
    {
        var filePath = FindFilePath(fileName);

        if (filePath is null)
        {
            return;
        }

        foreach (var rawLine in File.ReadAllLines(filePath))
        {
            var line = rawLine.Trim();

            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            var separatorIndex = line.IndexOf('=');
            if (separatorIndex <= 0)
            {
                continue;
            }

            var key = line[..separatorIndex].Trim();
            var value = line[(separatorIndex + 1)..].Trim().Trim('"');

            if (!string.IsNullOrWhiteSpace(key) && Environment.GetEnvironmentVariable(key) is null)
            {
                // Deployment-provided environment variables take precedence over local .env defaults.
                Environment.SetEnvironmentVariable(key, value);
            }
        }
    }

    private static string? FindFilePath(string fileName)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            var filePath = Path.Combine(directory.FullName, fileName);
            if (File.Exists(filePath))
            {
                return filePath;
            }

            directory = directory.Parent;
        }

        return null;
    }
}
