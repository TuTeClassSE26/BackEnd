using Microsoft.Extensions.Configuration;
using Npgsql;

namespace TuteClass.Application.UnitTests.TestHelpers;

/// <summary>Reuse local API configuration without copying credentials into test source.</summary>
internal static class LocalIntegrationSettings
{
    public static string ApplicationConnection
    {
        get
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "TuteClass.sln")))
                directory = directory.Parent;
            if (directory is null) throw new InvalidOperationException("Backend repository root not found.");
            var root = directory.FullName;
            var defaults = new Dictionary<string, string?>();
            var envFile = Path.Combine(root, ".env");
            if (File.Exists(envFile))
                foreach (var rawLine in File.ReadLines(envFile))
                {
                    var line = rawLine.Trim();
                    var separator = line.IndexOf('=');
                    if (line.StartsWith('#') || separator <= 0) continue;
                    defaults[line[..separator].Trim().Replace("__", ":")] = line[(separator + 1)..].Trim().Trim('"');
                }
            var configuration = new ConfigurationBuilder()
                .AddJsonFile(Path.Combine(root, "src/TuteClass.API/appsettings.json"), optional: true)
                .AddJsonFile(Path.Combine(root, "src/TuteClass.API/appsettings.Development.json"), optional: true)
                .AddInMemoryCollection(defaults)
                .AddEnvironmentVariables()
                .Build();
            return configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("Configure the API's DefaultConnection for integration tests.");
        }
    }

    public static string AntiCheatConnection => Environment.GetEnvironmentVariable("ANTICHEAT_TEST_CONNECTION")
        ?? new NpgsqlConnectionStringBuilder(ApplicationConnection) { Database = "anticheat_test" }.ConnectionString;

    public static string ClassesConnection => Environment.GetEnvironmentVariable("CLASSES_E2E_CONNECTION") ?? ApplicationConnection;
    public static string ClassesApiUrl => Environment.GetEnvironmentVariable("CLASSES_E2E_API_URL") ?? "http://localhost:8080";
}
