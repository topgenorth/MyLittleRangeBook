using System.Text.Json;
using System.Text.Json.Serialization;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Auth.OAuth2.Responses;
using Google.Apis.Http;
using Google.Apis.Util.Store;

namespace MyLittleRangeBook.RangeSessions.GoogleSheets
{
    public sealed record GoogleSheetsAuthorizationStatus(bool HasOAuthClient, bool IsSignedIn, bool UsesFallbackStore);

    public enum GoogleSignOutOutcome
    {
        NotSignedIn,
        Revoked,

        /// <summary>The local sign-in was deleted, but Google could not be told to revoke access.</summary>
        RemovedLocallyOnly
    }

    /// <summary>
    ///     Manages the OAuth client and the Google sign-in, which are both kept in the operating system's credential store.
    /// </summary>
    public interface IGoogleSheetsAuthorization
    {
        Task<Result<GoogleSheetsAuthorizationStatus>> GetStatusAsync(CancellationToken cancellationToken = default);

        /// <summary>Stores the OAuth client from the JSON file that Google Cloud provides for a desktop app.</summary>
        Task<Result> ImportOAuthClientAsync(Stream json, CancellationToken cancellationToken = default);

        /// <summary>
        ///     Returns a verified credential, opening the browser if there is no sign-in or it has expired.
        /// </summary>
        Task<Result<IConfigurableHttpClientInitializer>> AuthorizeAsync(CancellationToken cancellationToken = default);

        Task<Result<GoogleSignOutOutcome>> SignOutAsync(CancellationToken cancellationToken = default);

        /// <summary>Signs out, and then deletes the OAuth client.</summary>
        Task<Result<GoogleSignOutOutcome>> RemoveOAuthClientAsync(CancellationToken cancellationToken = default);
    }

    sealed class GoogleSheetsAuthorization : IGoogleSheetsAuthorization
    {
        internal const    string                   OAuthClientKey = "oauth-client";
        internal const    string                   SignInKey      = "google-sign-in";
        static readonly   TimeSpan                 RevokeTimeout  = TimeSpan.FromSeconds(15);
        readonly          IGoogleOAuthGateway      _gateway;
        readonly          SemaphoreSlim            _lock = new(1, 1);
        readonly          ILogger                  _logger;
        readonly          IGoogleSheetsSecretStore _secrets;
        readonly          TimeSpan                 _signInTimeout;

        public GoogleSheetsAuthorization(IGoogleSheetsSecretStore secrets, IGoogleOAuthGateway gateway, ILogger logger)
            : this(secrets, gateway, logger, TimeSpan.FromMinutes(2)) { }

        internal GoogleSheetsAuthorization(IGoogleSheetsSecretStore secrets,
                                           IGoogleOAuthGateway      gateway,
                                           ILogger                  logger,
                                           TimeSpan                 signInTimeout)
        {
            _secrets       = secrets;
            _gateway       = gateway;
            _logger        = logger;
            _signInTimeout = signInTimeout;
        }

        public Task<Result<GoogleSheetsAuthorizationStatus>> GetStatusAsync(
            CancellationToken cancellationToken = default) =>
            RunAsync("read Google Sheets credential status", async () =>
            {
                bool hasClient  = await LoadClientAsync(cancellationToken).ConfigureAwait(false) is not null;
                bool isSignedIn = await LoadTokenAsync(cancellationToken).ConfigureAwait(false) is not null;
                bool isFallback = await _secrets.IsUsingFallbackAsync(cancellationToken).ConfigureAwait(false);
                return Result.Ok(new GoogleSheetsAuthorizationStatus(hasClient, isSignedIn, isFallback));
            }, cancellationToken);

        public async Task<Result> ImportOAuthClientAsync(Stream json, CancellationToken cancellationToken = default)
        {
            Result<bool> result = await RunAsync("import the OAuth client", async () =>
            {
                StoredOAuthClient? client = await ParseClientAsync(json, cancellationToken).ConfigureAwait(false);
                if (client is null)
                {
                    _logger.Warning("OAuth client import failed: the file is not a valid desktop-app OAuth client");
                    return Result.Fail<bool>("The file is not a Google OAuth client for a desktop app. In Google Cloud, " +
                                             "create an OAuth client of type 'Desktop app' and download its JSON file.");
                }

                StoredOAuthClient? previous = await LoadClientAsync(cancellationToken).ConfigureAwait(false);
                if (previous is not null && previous.ClientId != client.ClientId)
                {
                    // A sign-in belongs to the client that requested it, so the new client can't use the old one.
                    await SignOutCoreAsync(previous, cancellationToken).ConfigureAwait(false);
                }

                await _secrets.SetAsync(OAuthClientKey,
                                        JsonSerializer.Serialize(client,
                                                                 GoogleSheetsJsonSerializerContext.Default
                                                                    .StoredOAuthClient),
                                        cancellationToken)
                              .ConfigureAwait(false);
                await WarnAboutFallbackAsync(cancellationToken).ConfigureAwait(false);
                if (previous is null)
                {
                    _logger.Information("OAuth client {OAuthClientId} imported", client.ClientId);
                }
                else
                {
                    _logger.Information("OAuth client {PreviousOAuthClientId} replaced with {OAuthClientId}",
                                        previous.ClientId, client.ClientId);
                }

                return Result.Ok(true);
            }, cancellationToken).ConfigureAwait(false);
            return result.ToResult();
        }

        public Task<Result<IConfigurableHttpClientInitializer>> AuthorizeAsync(
            CancellationToken cancellationToken = default) =>
            RunAsync("authorize with Google", async () =>
            {
                StoredOAuthClient? stored = await LoadClientAsync(cancellationToken).ConfigureAwait(false);
                if (stored is null)
                {
                    _logger.Warning("Google authorization failed: no OAuth client is configured (sync {GoogleSyncId})",
                                    GoogleSheetsAccessLog.SyncId);
                    return Result.Fail<IConfigurableHttpClientInitializer>(
                        "No Google OAuth client is configured. Import one in Settings, or run 'mlrb config set google-sheets'.");
                }

                await WarnAboutFallbackAsync(cancellationToken).ConfigureAwait(false);
                ClientSecrets   client    = stored.ToClientSecrets();
                SignInDataStore dataStore = new(_secrets);
                TokenResponse?  token     = await LoadTokenAsync(cancellationToken).ConfigureAwait(false);
                if (!string.IsNullOrEmpty(token?.RefreshToken))
                {
                    try
                    {
                        UserCredential refreshed = await _gateway
                                                        .RefreshAsync(client, token, dataStore, cancellationToken)
                                                        .ConfigureAwait(false);
                        _logger.Information("Google access token refreshed (sync {GoogleSyncId})",
                                            GoogleSheetsAccessLog.SyncId);
                        return Result.Ok<IConfigurableHttpClientInitializer>(refreshed);
                    }
                    catch (TokenResponseException ex) when (ex.Error?.Error == "invalid_grant")
                    {
                        _logger.Warning("Google sign-in has expired or was revoked; signing in again (sync {GoogleSyncId})",
                                        GoogleSheetsAccessLog.SyncId);
                    }
                }

                // The broker reuses any stored token without checking it, so remove an unusable one first.
                await _secrets.DeleteAsync(SignInKey, cancellationToken).ConfigureAwait(false);
                return await SignInAsync(client, dataStore, cancellationToken).ConfigureAwait(false);
            }, cancellationToken);

        public Task<Result<GoogleSignOutOutcome>> SignOutAsync(CancellationToken cancellationToken = default) =>
            RunAsync("sign out of Google", async () =>
                         Result.Ok(await SignOutCoreAsync(await LoadClientAsync(cancellationToken).ConfigureAwait(false),
                                                          cancellationToken).ConfigureAwait(false)),
                     cancellationToken);

        public Task<Result<GoogleSignOutOutcome>> RemoveOAuthClientAsync(CancellationToken cancellationToken = default) =>
            RunAsync("remove the OAuth client", async () =>
            {
                StoredOAuthClient? client = await LoadClientAsync(cancellationToken).ConfigureAwait(false);
                GoogleSignOutOutcome outcome = await SignOutCoreAsync(client, cancellationToken).ConfigureAwait(false);
                await _secrets.DeleteAsync(OAuthClientKey, cancellationToken).ConfigureAwait(false);
                _logger.Information("OAuth client {OAuthClientId} removed", client?.ClientId ?? "none");
                return Result.Ok(outcome);
            }, cancellationToken);

        async Task<Result<IConfigurableHttpClientInitializer>> SignInAsync(ClientSecrets     client,
                                                                          IDataStore        dataStore,
                                                                          CancellationToken cancellationToken)
        {
            using CancellationTokenSource timeout =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(_signInTimeout);
            _logger.Information("Google sign-in started in the browser (sync {GoogleSyncId})",
                                GoogleSheetsAccessLog.SyncId);
            try
            {
                UserCredential credential = await _gateway.SignInAsync(client, dataStore, timeout.Token)
                                                          .ConfigureAwait(false);
                _logger.Information("Google sign-in succeeded (sync {GoogleSyncId})", GoogleSheetsAccessLog.SyncId);
                return Result.Ok<IConfigurableHttpClientInitializer>(credential);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.Error("Google sign-in timed out (sync {GoogleSyncId})", GoogleSheetsAccessLog.SyncId);
                return Result.Fail<IConfigurableHttpClientInitializer>(
                    "Google sign-in was not completed in time. Try again, and finish signing in within the browser.");
            }
        }

        async Task<GoogleSignOutOutcome> SignOutCoreAsync(StoredOAuthClient? client,
                                                          CancellationToken  cancellationToken)
        {
            TokenResponse? token = await LoadTokenAsync(cancellationToken).ConfigureAwait(false);
            if (token is null)
            {
                // Also clears an entry that exists but can't be read.
                await _secrets.DeleteAsync(SignInKey, cancellationToken).ConfigureAwait(false);
                return GoogleSignOutOutcome.NotSignedIn;
            }

            bool revoked = client is not null &&
                           await TryRevokeAsync(client, token, cancellationToken).ConfigureAwait(false);
            await _secrets.DeleteAsync(SignInKey, cancellationToken).ConfigureAwait(false);
            _logger.Information("Google sign-in removed; access revoked at Google: {AccessRevoked}", revoked);
            return revoked ? GoogleSignOutOutcome.Revoked : GoogleSignOutOutcome.RemovedLocallyOnly;
        }

        async Task<bool> TryRevokeAsync(StoredOAuthClient client,
                                        TokenResponse     token,
                                        CancellationToken cancellationToken)
        {
            using CancellationTokenSource timeout =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(RevokeTimeout);
            try
            {
                await _gateway.RevokeAsync(client.ToClientSecrets(), token, timeout.Token).ConfigureAwait(false);
                return true;
            }
            catch (TokenResponseException ex) when (ex.Error?.Error == "invalid_token")
            {
                // Google no longer accepts the token, so there is no access left to revoke.
                return true;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.Warning("Google access could not be revoked: {Failure}", GoogleSheetsAccessLog.Describe(ex));
                return false;
            }
        }

        async Task WarnAboutFallbackAsync(CancellationToken cancellationToken)
        {
            if (await _secrets.IsUsingFallbackAsync(cancellationToken).ConfigureAwait(false))
            {
                _logger.Warning("The OS credential store is unavailable; Google secrets use the encrypted-file fallback");
            }
        }

        async Task<Result<T>> RunAsync<T>(string                operation,
                                          Func<Task<Result<T>>> action,
                                          CancellationToken     cancellationToken)
        {
            await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                return await action().ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                _logger.Information("Cancelled: {Operation} (sync {GoogleSyncId})",
                                    operation, GoogleSheetsAccessLog.SyncId);
                throw;
            }
            catch (Exception ex)
            {
                // The exception itself could quote a secret or a response body, so only its description is used.
                string failure = GoogleSheetsAccessLog.Describe(ex);
                _logger.Error("Could not {Operation}: {Failure} (sync {GoogleSyncId})",
                              operation, failure, GoogleSheetsAccessLog.SyncId);
                return Result.Fail<T>($"Could not {operation} ({failure}).");
            }
            finally
            {
                _lock.Release();
            }
        }

        async Task<StoredOAuthClient?> LoadClientAsync(CancellationToken cancellationToken)
        {
            string? json = await _secrets.GetAsync(OAuthClientKey, cancellationToken).ConfigureAwait(false);
            return Deserialize(json, GoogleSheetsJsonSerializerContext.Default.StoredOAuthClient);
        }

        async Task<TokenResponse?> LoadTokenAsync(CancellationToken cancellationToken)
        {
            string? json = await _secrets.GetAsync(SignInKey, cancellationToken).ConfigureAwait(false);
            return Deserialize(json, GoogleSheetsJsonSerializerContext.Default.TokenResponse);
        }

        // An unreadable entry counts as missing, so the user can recover by importing or signing in again.
        T? Deserialize<T>(string? json, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo)
            where T : class
        {
            if (json is null)
            {
                return null;
            }

            try
            {
                return JsonSerializer.Deserialize(json, typeInfo);
            }
            catch (JsonException)
            {
                _logger.Warning("A stored Google secret of type {SecretType} is unreadable and was ignored",
                                typeof(T).Name);
                return null;
            }
        }

        static async Task<StoredOAuthClient?> ParseClientAsync(Stream json, CancellationToken cancellationToken)
        {
            try
            {
                using JsonDocument document = await JsonDocument
                                                   .ParseAsync(json, cancellationToken: cancellationToken)
                                                   .ConfigureAwait(false);
                if (document.RootElement.ValueKind != JsonValueKind.Object                          ||
                    !document.RootElement.TryGetProperty("installed", out JsonElement installed)    ||
                    installed.ValueKind != JsonValueKind.Object                                     ||
                    !TryGetText(installed, "client_id",     out string clientId)                    ||
                    !TryGetText(installed, "client_secret", out string clientSecret))
                {
                    return null;
                }

                return new StoredOAuthClient(clientId, clientSecret);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        static bool TryGetText(JsonElement parent, string name, out string value)
        {
            value = parent.TryGetProperty(name, out JsonElement element) && element.ValueKind == JsonValueKind.String
                        ? element.GetString() ?? string.Empty
                        : string.Empty;
            return !string.IsNullOrWhiteSpace(value);
        }

        /// <summary>Lets the Google library save the sign-in to the secret store.</summary>
        sealed class SignInDataStore(IGoogleSheetsSecretStore secrets) : IDataStore
        {
            public Task StoreAsync<T>(string key, T value) =>
                value is TokenResponse token
                    ? secrets.SetAsync(SignInKey,
                                       JsonSerializer.Serialize(token,
                                                                GoogleSheetsJsonSerializerContext.Default.TokenResponse))
                    : throw new NotSupportedException($"OAuth credential type {typeof(T).Name} is not supported.");

            public async Task<T> GetAsync<T>(string key)
            {
                string? json = await secrets.GetAsync(SignInKey).ConfigureAwait(false);
                return json is null
                           ? default!
                           : (T)(object)JsonSerializer.Deserialize(json,
                                                                   GoogleSheetsJsonSerializerContext.Default
                                                                      .TokenResponse)!;
            }

            public Task DeleteAsync<T>(string key) => secrets.DeleteAsync(SignInKey);

            public Task ClearAsync() => secrets.DeleteAsync(SignInKey);
        }
    }

    sealed record StoredOAuthClient(string ClientId, string ClientSecret)
    {
        public ClientSecrets ToClientSecrets() => new() { ClientId = ClientId, ClientSecret = ClientSecret };

        // A record prints its properties by default, which would expose the secret.
        public override string ToString() => $"{nameof(StoredOAuthClient)} {ClientId}";
    }

    [JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
    [JsonSerializable(typeof(TokenResponse))]
    [JsonSerializable(typeof(StoredOAuthClient))]
    internal partial class GoogleSheetsJsonSerializerContext : JsonSerializerContext
    {
    }
}
