using Microsoft.Extensions.DependencyInjection;

namespace MyLittleRangeBook.RangeSessions.GoogleSheets
{
    public static class GoogleSheetsServiceCollectionExtensions
    {
        public static IServiceCollection AddGoogleSheetsSync(this IServiceCollection services)
        {
            services.AddSingleton<IGoogleSheetsSecretStore>(_ => new NativeGoogleSheetsSecretStore());
            services.AddSingleton<IGoogleOAuthGateway, GoogleOAuthGateway>();
            services.AddSingleton<IGoogleSheetsAuthorization>(provider => new GoogleSheetsAuthorization(
                                                                  provider
                                                                     .GetRequiredService<IGoogleSheetsSecretStore>(),
                                                                  provider.GetRequiredService<IGoogleOAuthGateway>(),
                                                                  provider.GetRequiredService<ILogger>()));
            services.AddSingleton<IGoogleSheetsWorkbookSettings>(provider => new GoogleSheetsWorkbookSettings(
                                                                     provider.GetRequiredService<Microsoft.Extensions.
                                                                         Configuration.IConfiguration>(),
                                                                     provider.GetRequiredService<ILogger>()));
            services.AddTransient<IGoogleSheetsSyncClient, GoogleSheetsSyncClient>();
            services.AddTransient<IGoogleSheetsRangeSessionExporter, GoogleSheetsRangeSessionExporter>();
            services.AddTransient<IGoogleSheetsRangeSessionSyncService, GoogleSheetsRangeSessionSyncService>();
            return services;
        }
    }
}
