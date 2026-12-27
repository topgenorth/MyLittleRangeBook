using System.Text.Json;
using System.Text.Json.Nodes;

namespace MyLittleRangeBook.Config
{
    /// <summary>
    ///     Applies changes to an appsettings file, keeping unrelated settings and replacing the file atomically.
    /// </summary>
    public sealed class AppSettingsFileEditor
    {
        // Shared by every instance, so that two editors in one process can't overwrite each other's changes.
        static readonly SemaphoreSlim WriteLock = new(1, 1);
        readonly        string        _settingsFilePath;

        public AppSettingsFileEditor(string settingsFilePath)
        {
            _settingsFilePath = Path.GetFullPath(settingsFilePath);
        }

        public async Task UpdateAsync(Action<JsonObject> update, CancellationToken cancellationToken = default)
        {
            await WriteLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            string? temporaryFilePath = null;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_settingsFilePath)!);
                JsonObject root = await ReadAsync(cancellationToken).ConfigureAwait(false);
                update(root);

                temporaryFilePath = $"{_settingsFilePath}.{Guid.NewGuid():N}.tmp";
                string json = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
                await File.WriteAllTextAsync(temporaryFilePath, json, cancellationToken).ConfigureAwait(false);
                File.Move(temporaryFilePath, _settingsFilePath, overwrite: true);
                temporaryFilePath = null;
            }
            finally
            {
                if (temporaryFilePath is not null && File.Exists(temporaryFilePath))
                {
                    File.Delete(temporaryFilePath);
                }

                WriteLock.Release();
            }
        }

        public static JsonObject GetOrCreateObject(JsonObject parent, string propertyName)
        {
            if (parent[propertyName] is null)
            {
                parent[propertyName] = new JsonObject();
            }

            return parent[propertyName] as JsonObject
                   ?? throw new InvalidOperationException($"The '{propertyName}' appsettings section must be an object.");
        }

        async Task<JsonObject> ReadAsync(CancellationToken cancellationToken)
        {
            if (!File.Exists(_settingsFilePath))
            {
                return new JsonObject();
            }

            JsonNode? root = JsonNode.Parse(await File.ReadAllTextAsync(_settingsFilePath, cancellationToken)
                                                      .ConfigureAwait(false));
            return root as JsonObject
                   ?? throw new InvalidOperationException("The appsettings.json root must be a JSON object.");
        }
    }
}
