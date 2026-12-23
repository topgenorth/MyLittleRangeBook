using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;

namespace MyLittleRangeBook.GUI
{
    public sealed class AppSettingsConfigurationWriter : IAppSettingsConfigurationWriter
    {
        readonly IConfiguration _configuration;
        readonly SemaphoreSlim _writeLock = new(1, 1);
        readonly string _settingsFilePath;

        public AppSettingsConfigurationWriter(IConfiguration configuration) :
            this(configuration, MyLittleRangeBook.Config.ConfigurationExtensions.DefaultAppSettingsFile.FullName) { }

        public AppSettingsConfigurationWriter(IConfiguration configuration, string settingsFilePath)
        {
            _configuration    = configuration;
            _settingsFilePath = Path.GetFullPath(settingsFilePath);
        }

        public async Task SaveDatabasePathAsync(string databasePath)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
            string fullDatabasePath = Path.GetFullPath(databasePath);
            string? databaseDirectory = Path.GetDirectoryName(fullDatabasePath);
            if (!string.IsNullOrEmpty(databaseDirectory))
            {
                Directory.CreateDirectory(databaseDirectory);
            }

            await UpdateSettingsAsync(root =>
            {
                JsonObject connectionStrings = GetOrCreateObject(root, "ConnectionStrings");
                string? currentConnectionString = connectionStrings["SqliteConnection"]?.GetValue<string>()
                                                   ?? _configuration.GetConnectionString("SqliteConnection");
                if (string.IsNullOrWhiteSpace(currentConnectionString))
                {
                    throw new InvalidOperationException("The SQLite connection string is not configured.");
                }

                SqliteConnectionStringBuilder connectionString = new(currentConnectionString)
                                                                   { DataSource = fullDatabasePath };
                connectionStrings["SqliteConnection"] = connectionString.ConnectionString;
            });
        }

        public async Task SaveLogsDirectoryAsync(string logsDirectory)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(logsDirectory);
            string fullLogsDirectory = Path.GetFullPath(logsDirectory);

            await UpdateSettingsAsync(root =>
            {
                JsonArray? sinks = root["Serilog"]?["WriteTo"] as JsonArray;
                JsonObject? fileSink = sinks?
                    .OfType<JsonObject>()
                    .FirstOrDefault(sink => string.Equals(sink["Name"]?.GetValue<string>(), "File",
                                                          StringComparison.OrdinalIgnoreCase));
                if (fileSink is null)
                {
                    throw new InvalidOperationException("The Serilog file sink is not configured.");
                }

                JsonObject args = GetOrCreateObject(fileSink, "Args");
                string? configuredLogPath = args["path"]?.GetValue<string>()
                                            ?? _configuration["Serilog:WriteTo:2:Args:path"];
                string logFileName = Path.GetFileName(configuredLogPath ?? string.Empty);
                if (string.IsNullOrWhiteSpace(logFileName))
                {
                    throw new InvalidOperationException("The Serilog file name is not configured.");
                }

                Directory.CreateDirectory(fullLogsDirectory);
                args["path"] = Path.Combine(fullLogsDirectory, logFileName);
            });
        }

        async Task UpdateSettingsAsync(Action<JsonObject> update)
        {
            await _writeLock.WaitAsync();
            string? temporaryFilePath = null;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_settingsFilePath)!);
                JsonObject root = await ReadSettingsAsync();
                update(root);

                temporaryFilePath = $"{_settingsFilePath}.{Guid.NewGuid():N}.tmp";
                string json = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
                await File.WriteAllTextAsync(temporaryFilePath, json);
                File.Move(temporaryFilePath, _settingsFilePath, overwrite: true);
                temporaryFilePath = null;

                if (_configuration is IConfigurationRoot configurationRoot)
                {
                    configurationRoot.Reload();
                }
            }
            finally
            {
                if (temporaryFilePath is not null && File.Exists(temporaryFilePath))
                {
                    File.Delete(temporaryFilePath);
                }

                _writeLock.Release();
            }
        }

        async Task<JsonObject> ReadSettingsAsync()
        {
            if (!File.Exists(_settingsFilePath))
            {
                return new JsonObject();
            }

            JsonNode? root = JsonNode.Parse(await File.ReadAllTextAsync(_settingsFilePath));
            return root as JsonObject
                   ?? throw new InvalidOperationException("The appsettings.json root must be a JSON object.");
        }

        static JsonObject GetOrCreateObject(JsonObject parent, string propertyName)
        {
            if (parent[propertyName] is null)
            {
                parent[propertyName] = new JsonObject();
            }

            return parent[propertyName] as JsonObject
                   ?? throw new InvalidOperationException($"The '{propertyName}' appsettings section must be an object.");
        }
    }
}