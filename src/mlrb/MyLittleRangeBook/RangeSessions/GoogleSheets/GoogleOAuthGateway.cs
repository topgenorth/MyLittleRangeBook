using Google.Apis.Auth.OAuth2;
using Google.Apis.Auth.OAuth2.Flows;
using Google.Apis.Auth.OAuth2.Responses;
using Google.Apis.Sheets.v4;
using Google.Apis.Util.Store;

namespace MyLittleRangeBook.RangeSessions.GoogleSheets
{
    /// <summary>The OAuth operations that need a browser or Google's servers.</summary>
    interface IGoogleOAuthGateway
    {
        Task<UserCredential> SignInAsync(ClientSecrets     client,
                                         IDataStore        dataStore,
                                         CancellationToken cancellationToken);

        /// <summary>Gets a new access token, which proves that the sign-in is still valid.</summary>
        Task<UserCredential> RefreshAsync(ClientSecrets     client,
                                          TokenResponse     token,
                                          IDataStore        dataStore,
                                          CancellationToken cancellationToken);

        Task RevokeAsync(ClientSecrets client, TokenResponse token, CancellationToken cancellationToken);
    }

    sealed class GoogleOAuthGateway : IGoogleOAuthGateway
    {
        internal const  string   UserId = "mlrb-user";
        static readonly string[] Scopes = [SheetsService.Scope.Spreadsheets];

        public Task<UserCredential> SignInAsync(ClientSecrets     client,
                                                IDataStore        dataStore,
                                                CancellationToken cancellationToken) =>
            GoogleWebAuthorizationBroker.AuthorizeAsync(client, Scopes, UserId, cancellationToken, dataStore);

        public async Task<UserCredential> RefreshAsync(ClientSecrets     client,
                                                       TokenResponse     token,
                                                       IDataStore        dataStore,
                                                       CancellationToken cancellationToken)
        {
            UserCredential credential = new(CreateFlow(client, dataStore), UserId, token);
            if (!await credential.RefreshTokenAsync(cancellationToken).ConfigureAwait(false))
            {
                throw new InvalidOperationException("Google did not refresh the access token.");
            }

            return credential;
        }

        public async Task RevokeAsync(ClientSecrets     client,
                                      TokenResponse     token,
                                      CancellationToken cancellationToken)
        {
            using GoogleAuthorizationCodeFlow flow = CreateFlow(client, new NullDataStore());
            await flow.RevokeTokenAsync(UserId, token.RefreshToken ?? token.AccessToken, cancellationToken)
                      .ConfigureAwait(false);
        }

        static GoogleAuthorizationCodeFlow CreateFlow(ClientSecrets client, IDataStore dataStore) =>
            new(new GoogleAuthorizationCodeFlow.Initializer
                {
                    ClientSecrets = client,
                    Scopes        = Scopes,
                    DataStore     = dataStore
                });
    }
}
