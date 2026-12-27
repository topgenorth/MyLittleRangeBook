using System.Net;
using System.Text;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Auth.OAuth2.Flows;
using Google.Apis.Auth.OAuth2.Responses;
using Google.Apis.Http;
using Google.Apis.Util.Store;
using MyLittleRangeBook.RangeSessions.GoogleSheets;
using Serilog.Core;
using Serilog.Events;

namespace MyLittleRangeBook.Tests.RangeSessions
{
    /// <summary>Captures everything a sink could write: message, properties, and exception.</summary>
    sealed class CapturedLog : ILogEventSink
    {
        public CapturedLog() =>
            Logger = new LoggerConfiguration().MinimumLevel.Verbose().WriteTo.Sink(this).CreateLogger();

        public Logger         Logger { get; }
        public List<LogEvent> Events { get; } = [];

        public string Text => string.Join('\n', Events.Select(e =>
            $"{e.Level} {e.RenderMessage()} {string.Join(' ', e.Properties)} {e.Exception}"));

        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }

    sealed class InMemorySecretStore : IGoogleSheetsSecretStore
    {
        public Dictionary<string, string> Values { get; } = [];
        public bool                       IsFallback { get; init; }
        public Exception?                 SetFailure { get; set; }

        public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default) =>
            Task.FromResult(Values.GetValueOrDefault(key));

        public Task SetAsync(string key, string value, CancellationToken cancellationToken = default)
        {
            if (SetFailure is not null)
            {
                throw SetFailure;
            }

            Values[key] = value;
            return Task.CompletedTask;
        }

        public Task DeleteAsync(string key, CancellationToken cancellationToken = default)
        {
            Values.Remove(key);
            return Task.CompletedTask;
        }

        public Task<bool> IsUsingFallbackAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(IsFallback);
    }

    sealed class FakeOAuthGateway : IGoogleOAuthGateway
    {
        public const string AccessToken  = "ACCESS-TOKEN-VALUE";
        public const string RefreshToken = "REFRESH-TOKEN-VALUE";

        public List<string>                  Calls  { get; } = [];
        public Func<CancellationToken, Task> SignIn { get; set; } = _ => Task.CompletedTask;
        public Exception?                    RefreshFailure { get; set; }
        public Exception?                    RevokeFailure  { get; set; }

        public async Task<UserCredential> SignInAsync(ClientSecrets     client,
                                                      IDataStore        dataStore,
                                                      CancellationToken cancellationToken)
        {
            Calls.Add("sign-in");
            await SignIn(cancellationToken);
            TokenResponse token = new() { AccessToken = AccessToken, RefreshToken = RefreshToken };
            await dataStore.StoreAsync("user", token);
            return Credential(client, token);
        }

        public Task<UserCredential> RefreshAsync(ClientSecrets     client,
                                                 TokenResponse     token,
                                                 IDataStore        dataStore,
                                                 CancellationToken cancellationToken)
        {
            Calls.Add("refresh");
            return RefreshFailure is null
                       ? Task.FromResult(Credential(client, token))
                       : Task.FromException<UserCredential>(RefreshFailure);
        }

        public Task RevokeAsync(ClientSecrets client, TokenResponse token, CancellationToken cancellationToken)
        {
            Calls.Add($"revoke {client.ClientId}");
            return RevokeFailure is null ? Task.CompletedTask : Task.FromException(RevokeFailure);
        }

        static UserCredential Credential(ClientSecrets client, TokenResponse token)
        {
            token.ExpiresInSeconds = 3600;
            token.IssuedUtc        = DateTime.UtcNow;
            return new UserCredential(new GoogleAuthorizationCodeFlow(new GoogleAuthorizationCodeFlow.Initializer
                                                                      {
                                                                          ClientSecrets = client
                                                                      }), "user", token);
        }
    }

    sealed class StubGoogleHttp(Func<HttpRequestMessage, (HttpStatusCode Status, string Json)> respond) : HttpClientFactory
    {
        protected override HttpMessageHandler CreateHandler(CreateHttpClientArgs args) => new Handler(respond);

        sealed class Handler(Func<HttpRequestMessage, (HttpStatusCode Status, string Json)> respond) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                                                                   CancellationToken  cancellationToken)
            {
                (HttpStatusCode status, string json) = respond(request);
                return Task.FromResult(new HttpResponseMessage(status)
                                       {
                                           RequestMessage = request,
                                           Content = new StringContent(json, Encoding.UTF8, "application/json")
                                       });
            }
        }
    }
}
