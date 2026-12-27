using System.Text;
using FluentResults;
using Google.Apis.Auth.OAuth2.Responses;
using Google.Apis.Http;
using MyLittleRangeBook.RangeSessions.GoogleSheets;
using NativeSecrets.Abstractions;
using Serilog.Events;

namespace MyLittleRangeBook.Tests.RangeSessions
{
    public sealed class GoogleSheetsAuthorizationTests
    {
        const    string              Secret   = "CLIENT-SECRET-VALUE";
        readonly FakeOAuthGateway    _gateway = new();
        readonly CapturedLog         _log     = new();
        readonly InMemorySecretStore _secrets = new();

        static CancellationToken Token => TestContext.Current.CancellationToken;

        GoogleSheetsAuthorization Create(TimeSpan? signInTimeout = null, InMemorySecretStore? secrets = null) =>
            new(secrets ?? _secrets, _gateway, _log.Logger, signInTimeout ?? TimeSpan.FromMinutes(2));

        static Stream ClientJson(string clientId = "client-1", string type = "installed") =>
            Json($$$"""{"{{{type}}}":{"client_id":"{{{clientId}}}","client_secret":"{{{Secret}}}"}}""");

        static Stream Json(string json) => new MemoryStream(Encoding.UTF8.GetBytes(json));

        async Task<GoogleSheetsAuthorization> CreateSignedInAsync()
        {
            GoogleSheetsAuthorization authorization = Create();
            (await authorization.ImportOAuthClientAsync(ClientJson(), Token)).IsSuccess.ShouldBeTrue();
            (await authorization.AuthorizeAsync(Token)).IsSuccess.ShouldBeTrue();
            _gateway.Calls.Clear();
            return authorization;
        }

        [Fact]
        public async Task Import_StoresOnlyTheClientIdAndSecret()
        {
            GoogleSheetsAuthorization authorization = Create();

            (await authorization.ImportOAuthClientAsync(
                 Json($$$"""{"installed":{"client_id":"client-1","client_secret":"{{{Secret}}}","project_id":"my-project"}}"""),
                 Token)).IsSuccess.ShouldBeTrue();

            _secrets.Values.Keys.ShouldBe([GoogleSheetsAuthorization.OAuthClientKey]);
            _secrets.Values.Values.Single().ShouldContain(Secret);
            _secrets.Values.Values.Single().ShouldNotContain("my-project");
            (await authorization.GetStatusAsync(Token)).Value
                                                       .ShouldBe(new GoogleSheetsAuthorizationStatus(true, false, false));
            _log.Text.ShouldContain("client-1");
        }

        [Theory]
        [InlineData("not json CLIENT-SECRET-VALUE")]
        [InlineData("[]")]
        [InlineData("""{"installed":{"client_id":"client-1"}}""")]
        [InlineData("""{"installed":{"client_id":1,"client_secret":"CLIENT-SECRET-VALUE"}}""")]
        [InlineData("""{"web":{"client_id":"client-1","client_secret":"CLIENT-SECRET-VALUE"}}""")]
        public async Task Import_RejectsOtherFilesAndKeepsTheExistingClient(string json)
        {
            GoogleSheetsAuthorization authorization = Create();
            await authorization.ImportOAuthClientAsync(ClientJson("existing"), Token);
            string stored = _secrets.Values[GoogleSheetsAuthorization.OAuthClientKey];

            (await authorization.ImportOAuthClientAsync(Json(json), Token)).IsFailed.ShouldBeTrue();

            _secrets.Values[GoogleSheetsAuthorization.OAuthClientKey].ShouldBe(stored);
            _log.Events.ShouldContain(e => e.Level == LogEventLevel.Warning);
            _log.Text.ShouldNotContain(Secret);
        }

        [Fact]
        public async Task Import_OfADifferentClient_ClearsTheOldSignIn()
        {
            GoogleSheetsAuthorization authorization = await CreateSignedInAsync();

            await authorization.ImportOAuthClientAsync(ClientJson("client-2"), Token);

            _gateway.Calls.ShouldBe(["revoke client-1"]);
            (await authorization.GetStatusAsync(Token)).Value.IsSignedIn.ShouldBeFalse();
        }

        [Fact]
        public async Task Import_OfTheSameClient_KeepsTheSignIn()
        {
            GoogleSheetsAuthorization authorization = await CreateSignedInAsync();

            await authorization.ImportOAuthClientAsync(ClientJson(), Token);

            _gateway.Calls.ShouldBeEmpty();
            (await authorization.GetStatusAsync(Token)).Value.IsSignedIn.ShouldBeTrue();
        }

        [Fact]
        public async Task Authorize_WithoutAClient_FailsWithoutOpeningTheBrowser()
        {
            (await Create().AuthorizeAsync(Token)).IsFailed.ShouldBeTrue();
            _gateway.Calls.ShouldBeEmpty();
        }

        [Fact]
        public async Task Authorize_WithAValidSignIn_RefreshesWithoutTheBrowser()
        {
            GoogleSheetsAuthorization authorization = await CreateSignedInAsync();

            (await authorization.AuthorizeAsync(Token)).IsSuccess.ShouldBeTrue();

            _gateway.Calls.ShouldBe(["refresh"]);
        }

        [Fact]
        public async Task Authorize_WithAnExpiredSignIn_OpensTheBrowserOnce()
        {
            GoogleSheetsAuthorization authorization = await CreateSignedInAsync();
            _gateway.RefreshFailure = TokenError("invalid_grant");

            (await authorization.AuthorizeAsync(Token)).IsSuccess.ShouldBeTrue();

            _gateway.Calls.ShouldBe(["refresh", "sign-in"]);
        }

        [Fact]
        public async Task Authorize_WhenGoogleIsUnreachable_KeepsTheSignInAndFails()
        {
            GoogleSheetsAuthorization authorization = await CreateSignedInAsync();
            _gateway.RefreshFailure = new HttpRequestException(FakeOAuthGateway.RefreshToken);

            Result<IConfigurableHttpClientInitializer> result = await authorization.AuthorizeAsync(Token);

            result.IsFailed.ShouldBeTrue();
            result.Errors.Single().Message.ShouldNotContain(FakeOAuthGateway.RefreshToken);
            _gateway.Calls.ShouldBe(["refresh"]);
            (await authorization.GetStatusAsync(Token)).Value.IsSignedIn.ShouldBeTrue();
        }

        [Fact]
        public async Task Authorize_WhenSignInIsAbandoned_TimesOut()
        {
            GoogleSheetsAuthorization authorization = Create(TimeSpan.FromMilliseconds(50));
            await authorization.ImportOAuthClientAsync(ClientJson(), Token);
            _gateway.SignIn = token => Task.Delay(Timeout.Infinite, token);

            Result<IConfigurableHttpClientInitializer> result = await authorization.AuthorizeAsync(Token);

            result.IsFailed.ShouldBeTrue();
            result.Errors.Single().Message.ShouldContain("not completed in time");
        }

        [Fact]
        public async Task Authorize_WhenCancelled_Throws()
        {
            GoogleSheetsAuthorization authorization = Create();
            await authorization.ImportOAuthClientAsync(ClientJson(), Token);
            using CancellationTokenSource cancellation = new();
            _gateway.SignIn = token =>
            {
                cancellation.Cancel();
                return Task.Delay(Timeout.Infinite, token);
            };

            await Should.ThrowAsync<OperationCanceledException>(() => authorization.AuthorizeAsync(cancellation.Token));
        }

        [Fact]
        public async Task SignOut_RevokesAccessAndKeepsTheClient()
        {
            GoogleSheetsAuthorization authorization = await CreateSignedInAsync();

            (await authorization.SignOutAsync(Token)).Value.ShouldBe(GoogleSignOutOutcome.Revoked);

            _gateway.Calls.ShouldBe(["revoke client-1"]);
            _secrets.Values.Keys.ShouldBe([GoogleSheetsAuthorization.OAuthClientKey]);
            (await authorization.SignOutAsync(Token)).Value.ShouldBe(GoogleSignOutOutcome.NotSignedIn);
        }

        [Fact]
        public async Task RemoveClient_WhenGoogleIsUnreachable_StillDeletesEverythingAndSaysSo()
        {
            GoogleSheetsAuthorization authorization = await CreateSignedInAsync();
            _gateway.RevokeFailure = new HttpRequestException("offline");

            (await authorization.RemoveOAuthClientAsync(Token)).Value.ShouldBe(GoogleSignOutOutcome.RemovedLocallyOnly);

            _secrets.Values.ShouldBeEmpty();
        }

        [Fact]
        public async Task SignOut_WhenGoogleNoLongerKnowsTheToken_CountsAsRevoked()
        {
            GoogleSheetsAuthorization authorization = await CreateSignedInAsync();
            _gateway.RevokeFailure = TokenError("invalid_token");

            (await authorization.SignOutAsync(Token)).Value.ShouldBe(GoogleSignOutOutcome.Revoked);
        }

        [Fact]
        public async Task UnreadableEntries_CountAsMissing()
        {
            _secrets.Values[GoogleSheetsAuthorization.OAuthClientKey] = $"broken {Secret}";
            _secrets.Values[GoogleSheetsAuthorization.SignInKey]      = $"broken {FakeOAuthGateway.RefreshToken}";

            (await Create().GetStatusAsync(Token)).Value
                                                  .ShouldBe(new GoogleSheetsAuthorizationStatus(false, false, false));

            AssertNoSecretsLogged();
        }

        [Fact]
        public async Task FallbackStorage_IsReportedAndLogged()
        {
            GoogleSheetsAuthorization authorization = Create(secrets: new InMemorySecretStore { IsFallback = true });

            await authorization.ImportOAuthClientAsync(ClientJson(), Token);

            (await authorization.GetStatusAsync(Token)).Value.UsesFallbackStore.ShouldBeTrue();
            _log.Events.ShouldContain(e => e.Level == LogEventLevel.Warning &&
                                           e.RenderMessage().Contains("credential store is unavailable"));
        }

        [Fact]
        public async Task Secrets_AreNeverLogged()
        {
            GoogleSheetsAuthorization authorization = await CreateSignedInAsync();
            await authorization.AuthorizeAsync(Token);
            _gateway.RefreshFailure = TokenError("invalid_grant");
            await authorization.AuthorizeAsync(Token);
            _gateway.RevokeFailure = new InvalidOperationException($"{Secret} {FakeOAuthGateway.RefreshToken}");
            await authorization.SignOutAsync(Token);
            _secrets.SetFailure = new InvalidOperationException($"could not store {Secret}");
            Result failedImport = await authorization.ImportOAuthClientAsync(ClientJson("client-3"), Token);
            _secrets.SetFailure = null;
            await authorization.RemoveOAuthClientAsync(Token);

            failedImport.IsFailed.ShouldBeTrue();
            failedImport.Errors.Single().Message.ShouldNotContain(Secret);
            _log.Events.Count.ShouldBeGreaterThan(8);
            AssertNoSecretsLogged();
        }

        [Fact]
        public async Task Environments_HaveSeparateEntries()
        {
            Dictionary<(string, string, string), string> entries = [];
            IKeychainStore keychain = Substitute.For<IKeychainStore>();
            keychain.When(k => k.SetPassword(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>()))
                    .Do(call => entries[(call.ArgAt<string>(0), call.ArgAt<string>(1), call.ArgAt<string>(2))] =
                                    call.ArgAt<string>(3));
            keychain.GetPassword(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
                    .Returns(call => entries.GetValueOrDefault((call.ArgAt<string>(0), call.ArgAt<string>(1),
                                                                call.ArgAt<string>(2))));
            NativeGoogleSheetsSecretStore production  = new(() => keychain, null);
            NativeGoogleSheetsSecretStore development = new(() => keychain, "Development");

            await production.SetAsync("key", "production value", Token);

            (await development.GetAsync("key", Token)).ShouldBeNull();
            (await new NativeGoogleSheetsSecretStore(() => keychain, "Production").GetAsync("key", Token))
               .ShouldBe("production value");
        }

        void AssertNoSecretsLogged()
        {
            _log.Text.ShouldNotContain(Secret);
            _log.Text.ShouldNotContain(FakeOAuthGateway.AccessToken);
            _log.Text.ShouldNotContain(FakeOAuthGateway.RefreshToken);
        }

        static TokenResponseException TokenError(string code) =>
            new(new TokenErrorResponse { Error = code, ErrorDescription = $"about {FakeOAuthGateway.RefreshToken}" });
    }
}
