using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using MyLittleRangeBook.Config;

namespace MyLittleRangeBook.GUI
{
    public sealed class AppSettingsConfigurationWriter : IAppSettingsConfigurationWriter
    {
        readonly IConfiguration _configuration;
        readonly AppSettingsFileEditor _editor;

        public AppSettingsConfigurationWriter(IConfiguration configuration) :
            this(configuration, MyLittleRangeBook.Config.ConfigurationExtensions.DefaultAppSettingsFile.FullName) { }

        public AppSettingsConfigurationWriter(IConfiguration configuration, string settingsFilePath)
        {
            _configuration = configuration;
            _editor        = new AppSettingsFileEditor(settingsFilePath);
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
                JsonObject connectionStrings = AppSettingsFileEditor.GetOrCreateObject(root, "ConnectionStrings");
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

                JsonObject args = AppSettingsFileEditor.GetOrCreateObject(fileSink, "Args");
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
            await _editor.UpdateAsync(update);
            if (_configuration is IConfigurationRoot configurationRoot)
            {
                configurationRoot.Reload();
            }
        }
    }
}
