using NativeSecrets.Abstractions;
using NativeSecrets.Core;

namespace MyLittleRangeBook.RangeSessions.GoogleSheets
{
    interface IGoogleSheetsSecretStore
    {
        Task<string?> GetAsync(string    key, CancellationToken cancellationToken = default);
        Task          SetAsync(string    key, string            value, CancellationToken cancellationToken = default);
        Task          DeleteAsync(string key, CancellationToken cancellationToken = default);

        /// <summary>
        ///     True when the operating system's credential store is unavailable and an encrypted file is used instead.
        /// </summary>
        Task<bool> IsUsingFallbackAsync(CancellationToken cancellationToken = default);
    }

    /// <summary>
    ///     Keeps Google secrets in the operating system's credential store, with separate entries per environment.
    /// </summary>
    sealed class NativeGoogleSheetsSecretStore : IGoogleSheetsSecretStore
    {
        const    string               Package = "com.mylittlerangebook.app";
        readonly Func<IKeychainStore> _getKeychain;
        readonly string               _service;

        public NativeGoogleSheetsSecretStore() : this(() => KeychainFactory.Instance,
                                                      Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")) { }

        public NativeGoogleSheetsSecretStore(Func<IKeychainStore> getKeychain, string? environmentName)
        {
            _getKeychain = getKeychain;
            string environment = string.IsNullOrWhiteSpace(environmentName)
                                     ? "production"
                                     : environmentName.Trim().ToLowerInvariant();
            _service = $"GoogleSheets.{environment}";
        }

        // The first use of the keychain probes the operating system and can take seconds, so keep it off the UI thread.
        public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default) =>
            Task.Run(() => _getKeychain().GetPassword(Package, _service, key), cancellationToken);

        public Task SetAsync(string key, string value, CancellationToken cancellationToken = default) =>
            Task.Run(() => _getKeychain().SetPassword(Package, _service, key, value), cancellationToken);

        public Task DeleteAsync(string key, CancellationToken cancellationToken = default) =>
            Task.Run(() => { _getKeychain().DeletePassword(Package, _service, key); }, cancellationToken);

        public Task<bool> IsUsingFallbackAsync(CancellationToken cancellationToken = default) =>
            Task.Run(() => _getKeychain() is KeychainStoreProvider { IsUsingFallback: true }, cancellationToken);
    }
}
