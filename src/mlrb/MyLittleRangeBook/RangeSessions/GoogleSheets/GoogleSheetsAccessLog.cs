using Google;
using Google.Apis.Auth.OAuth2.Responses;

namespace MyLittleRangeBook.RangeSessions.GoogleSheets
{
    /// <summary>
    ///     Identifies the sync that log entries belong to, and describes failures without exposing secrets, cell
    ///     contents, or Google's request and response bodies.
    /// </summary>
    static class GoogleSheetsAccessLog
    {
        static readonly AsyncLocal<string?> CurrentSyncId = new();

        public static bool IsSyncing => CurrentSyncId.Value is not null;

        /// <summary>The ID of the current sync, or "none" when the operation isn't part of one.</summary>
        public static string SyncId => CurrentSyncId.Value ?? "none";

        /// <summary>Starts a sync. The ID flows to everything the calling async method awaits.</summary>
        public static void BeginSync() => CurrentSyncId.Value = Guid.NewGuid().ToString("N")[..12];

        public static string Describe(Exception exception) => exception switch
        {
            GoogleApiException google => $"{nameof(GoogleApiException)} HTTP {(int)google.HttpStatusCode}",
            TokenResponseException { Error.Error: { Length: > 0 } code } =>
                $"{nameof(TokenResponseException)} {code}",
            HttpRequestException http => $"{nameof(HttpRequestException)} {http.HttpRequestError}",
            _ => exception.GetType().Name
        };
    }

    /// <summary>An error whose message may quote sheet contents, so it can be displayed but not logged.</summary>
    sealed class SheetContentError(string message) : Error(message);
}
