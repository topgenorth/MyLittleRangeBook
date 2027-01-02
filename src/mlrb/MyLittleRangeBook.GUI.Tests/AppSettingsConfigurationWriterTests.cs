using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Shouldly;

namespace MyLittleRangeBook.GUI.Tests
{
    public class AppSettingsConfigurationWriterTests
    {
        [Fact]
        public async Task SaveDatabasePathAsync_UpdatesConnectionStringAndPreservesOtherSettings()
        {
            string settingsDirectory = Path.Combine(Path.GetTempPath(), $"mlrb-settings-{Guid.NewGuid():N}");
            Directory.CreateDirectory(settingsDirectory);
            string settingsFile = Path.Combine(settingsDirectory, "appsettings.json");
            await File.WriteAllTextAsync(settingsFile, CreateSettingsJson(), TestContext.Current.CancellationToken);
            IConfigurationRoot configuration = new ConfigurationBuilder()
                .AddJsonFile(settingsFile, optional: false, reloadOnChange: false)
                .Build();
            AppSettingsConfigurationWriter writer = new(configuration, settingsFile);
            string newDatabasePath = Path.Combine(settingsDirectory, "new", "mlrb.db");

            try
            {
                await writer.SaveDatabasePathAsync(newDatabasePath);

                SqliteConnectionStringBuilder connectionString =
                    new(configuration.GetConnectionString("SqliteConnection")!);
                connectionString.DataSource.ShouldBe(Path.GetFullPath(newDatabasePath));
                connectionString.Mode.ShouldBe(SqliteOpenMode.ReadWriteCreate);
                connectionString.Cache.ShouldBe(SqliteCacheMode.Shared);
                JsonObject root = JsonNode.Parse(await File.ReadAllTextAsync(settingsFile,
                    TestContext.Current.CancellationToken))!.AsObject();
                root["Logging"]?["LogLevel"]?["Default"]?.GetValue<string>().ShouldBe("Information");
            }
            finally
            {
                Directory.Delete(settingsDirectory, recursive: true);
            }
        }

        [Fact]
        public async Task SaveLogsDirectoryAsync_UpdatesFileSinkAndPreservesOtherSettings()
        {
            string settingsDirectory = Path.Combine(Path.GetTempPath(), $"mlrb-settings-{Guid.NewGuid():N}");
            Directory.CreateDirectory(settingsDirectory);
            string settingsFile = Path.Combine(settingsDirectory, "appsettings.json");
            await File.WriteAllTextAsync(settingsFile, CreateSettingsJson(), TestContext.Current.CancellationToken);
            IConfigurationRoot configuration = new ConfigurationBuilder()
                .AddJsonFile(settingsFile, optional: false, reloadOnChange: false)
                .Build();
            AppSettingsConfigurationWriter writer = new(configuration, settingsFile);
            string newLogsDirectory = Path.Combine(settingsDirectory, "New Logs");

            try
            {
                await writer.SaveLogsDirectoryAsync(newLogsDirectory);

                Directory.Exists(newLogsDirectory).ShouldBeTrue();
                string? updatedLogPath = configuration["Serilog:WriteTo:2:Args:path"];
                updatedLogPath.ShouldBe(Path.Combine(Path.GetFullPath(newLogsDirectory), "mlrb-.log"));
                JsonObject root = JsonNode.Parse(await File.ReadAllTextAsync(settingsFile,
                    TestContext.Current.CancellationToken))!.AsObject();
                root["ConnectionStrings"]?["SqliteConnection"]?.GetValue<string>()
                    .ShouldBe("Data Source=original.db;Mode=ReadWriteCreate;Cache=Shared");
            }
            finally
            {
                Directory.Delete(settingsDirectory, recursive: true);
            }
        }

        static string CreateSettingsJson() => $$"""
            {
              "ConnectionStrings": {
                "SqliteConnection": "Data Source=original.db;Mode=ReadWriteCreate;Cache=Shared"
              },
              "Logging": {
                "LogLevel": {
                  "Default": "Information"
                }
              },
              "Serilog": {
                "WriteTo": [
                  { "Name": "Console" },
                  { "Name": "Debug" },
                  { "Name": "File", "Args": { "path": {{JsonSerializer.Serialize(Path.Combine("OldLogs", "mlrb-.log"))}} } }
                ]
              }
            }
            """;
    }
}