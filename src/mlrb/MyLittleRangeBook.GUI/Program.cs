using MyLittleRangeBook.Config;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.GUI.ViewModels;
using SharedControls.Services;
using ConfigurationExtensions = MyLittleRangeBook.Config.ConfigurationExtensions;
using Avalonia;
using System;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MyLittleRangeBook.Sqlite;
using MyLittleRangeBook.RangeSessions;
using MyLittleRangeBook.RangeSessions.GoogleSheets;
using ListSimpleRangeSessionsViewModel = MyLittleRangeBook.GUI.listSimpleRangeSession.ListSimpleRangeSessionsViewModel;

namespace MyLittleRangeBook.GUI
{
    internal sealed class Program
    {
        // Initialization code. Don't use any Avalonia, third-party APIs or any
        // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
        // yet and stuff might break.
        [STAThread]
        public static void Main(string[] args)
        {
            if (GuiUpdateLauncher.TryRunUpdater(args))
            {
                return;
            }

            IAppSettingsBootstrapper bootstrapper = new AppSettingsJsonFileBootstrapper()
                                                   .AddBootStrapper(SerilogAppSettingsJsonFileBootstrap.SerilogSection)
                                                   .AddBootStrapper(SqliteHelperExtensions
                                                                       .SqliteConnectionStringBootStrapper);
            // NOTE: Do NOT use `async Task Main` here. On macOS the Avalonia UI/dispatcher must be
            // initialized on the process' main (entry) thread. An `await` (especially with
            // ConfigureAwait(false)) resumes the rest of Main on a thread-pool thread, causing
            // "IDispatcherImpl belongs to a different thread" when StartWithClassicDesktopLifetime
            // is reached. Run the async bootstrap synchronously so Avalonia stays on the main thread.
            bootstrapper
               .EnsureAppSettingsExistsAsync(ConfigurationExtensions.DefaultAppSettingsFile.FullName)
               .GetAwaiter()
               .GetResult();

            ConfigurationExtensions.DefaultLogDirectory.Create();

            ServiceCollection services = new();

            IConfigurationRoot configuration = services.AddMyLittleRangeBookConfig();
            services.AddSerilog((serviceProvider, loggerConfiguration) =>
                                {
                                    loggerConfiguration
                                       .ReadFrom.Configuration(configuration)
                                       .ReadFrom.Services(serviceProvider)
                                       .Enrich.WithEnvironmentName()
                                       .Enrich.FromLogContext();
                                });


            // Add global exception handlers to ensure uncaught errors are logged
            try
            {
                AppDomain.CurrentDomain.UnhandledException += (_, e) =>
                                                                  Log.Fatal(e.ExceptionObject as Exception,
                                                                            "[FATAL] Unhandled exception in AppDomain");

                TaskScheduler.UnobservedTaskException += (_, e) =>
                                                         {
                                                             Log.Error(e.Exception,
                                                                       "[ERROR] Unobserved task exception");
                                                             e.SetObserved(); // Prevents finalizer from re-raising the exception
                                                         };
            }
            catch
            {
                // Last resort: silently fail to avoid crashing the app if logging setup fails (e.g., under AOT)
            }

            // Route Avalonia's internal Trace output through Serilog for unified logs
            Trace.Listeners.Add(new SerilogTraceListener.SerilogTraceListener());

            services.AddSingleton<IConfiguration>(configuration);
            services.AddSingleton<IAppSettingsConfigurationWriter>(serviceProvider =>
                new AppSettingsConfigurationWriter(serviceProvider.GetRequiredService<IConfiguration>()));
            services.AddSingleton(new HttpClient());
            services.AddSingleton<IGuiUpdateLauncher, GuiUpdateLauncher>();
            services.AddSingleton<IGitHubGuiReleaseUpdater, GitHubGuiReleaseUpdater>();
            services.AddSingleton<Func<IDialogParticipant, IDialogService>>(_ => participant => new DialogService(participant));
            services.AddTransient<MainViewModel>();
            services.AddTransient<ListSimpleRangeSessionsViewModel>();
            services.AddTransient<ManageFirearmsViewModel>();
            services.AddTransient<RecipesViewModel>();
            services.AddTransient<SettingsViewModel>();
            services.AddGoogleSheetsSync();
            services.RegisterMyLittleRangeBookSqlite(configuration);
            services.RegisterFisherForMyLittleRangeBook(configuration);
            App.RegisterAppServices(services);


            try
            {
                var migrationResult = App.Services.GetRequiredService<ISqliteHelper>()
                                         .ApplyDbupMigrationsAsync()
                                         .GetAwaiter()
                                         .GetResult();
                if (migrationResult.IsFailed)
                {
                    string migrationError = migrationResult.Errors.FirstOrDefault()?.Message ??
                                            "No error details were returned.";
                    throw new InvalidOperationException($"Failed to apply DbUp migrations: {migrationError}");
                }

                // The repairs log their failures and don't stop the application from starting.
                App.Services.GetRequiredService<IFirearmNameKeyRepair>()
                   .RepairAsync()
                   .GetAwaiter()
                   .GetResult();
                App.Services.GetRequiredService<IGuiRangeSessionDateRepair>()
                   .RepairAsync()
                   .GetAwaiter()
                   .GetResult();

                Log.Information("Starting Avalonia Desktop app (AOT={AOT}), environment {Env}, OS {OperatingSystem}",
                                !RuntimeFeature.IsDynamicCodeCompiled,
                                Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT"),
                                Environment.OSVersion
                               );
                if (GuiUpdateLauncher.FindUpdateFailure(args) is { } updateFailure)
                {
                    Log.Error("The last GUI update could not be installed: {Reason}", updateFailure);
                }

                BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            }
            catch (Exception ex)
            {
                Log.Fatal(ex, "Application startup failed");

                throw;
            }
            finally
            {
                Log.CloseAndFlush();
                Log.Verbose("Application is shutting down");
            }
        }

        // Avalonia configuration, don't remove; also used by visual designer.
        // ReSharper disable once MemberCanBePrivate.Global
        public static AppBuilder BuildAvaloniaApp() =>
            AppBuilder.Configure<App>()
                      .UsePlatformDetect()
#if DEBUG
                      .WithDeveloperTools()
#endif
                      .WithInterFont()
                      .LogToTrace();
    }
}