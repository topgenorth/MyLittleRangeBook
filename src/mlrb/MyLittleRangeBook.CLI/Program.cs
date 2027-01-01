using System.Text;
using ConsoleAppFramework;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using MyLittleRangeBook;
using MyLittleRangeBook.Config;
using MyLittleRangeBook.Console;
using MyLittleRangeBook.FIT;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.IO;
using MyLittleRangeBook.RangeSessions;
using MyLittleRangeBook.RangeSessions.GoogleSheets;
using MyLittleRangeBook.Sqlite;
using Serilog.Exceptions;
using static MyLittleRangeBook.Config.ConfigurationExtensions;

// [TO20260510] For Spectre.Console - force UTF8
if (Console.OutputEncoding.CodePage == 437) // DOS/OEM encoding
{
    Console.OutputEncoding = Encoding.UTF8;
}

IAppSettingsBootstrapper bootstrapper = new AppSettingsJsonFileBootstrapper()
                                       .AddBootStrapper(SerilogAppSettingsJsonFileBootstrap.SerilogSection)
                                       .AddBootStrapper(SqliteHelperExtensions.SqliteConnectionStringBootStrapper);
await bootstrapper.EnsureAppSettingsExistsAsync(DefaultAppSettingsFile.FullName).ConfigureAwait(false);

HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

builder.AddMyLittleRangeBookConfig();
builder.Services.AddSerilog((services, loggerConfiguration) =>
                            {
                                loggerConfiguration
                                   .ReadFrom.Configuration(builder.Configuration)
                                   .Enrich.WithEnvironmentName()
                                   .Enrich.WithExceptionDetails()
                                   .Enrich.FromLogContext();
                            });

#region Spectre.Console dependencies
builder.Services.TryAddSingleton(AnsiConsole.Console);
builder.Services.AddTransient<ICliDisplay, CliDisplay>();
builder.Services.AddTransient<SimpleAppHeader>();
builder.Services.AddTransient<ICommandHeaderPrinter, SimpleAppHeaderWithLogging>();
builder.Services.AddTransient<ISimpleRangeSessionPrinter, SimpleRangeSessionPrinter>();
builder.Services.AddTransient<ISimpleRangeSessionListPrinter, SimpleRangeSessionListPrinter>();
#endregion

builder.Services.AddGoogleSheetsSync();

builder.Services.AddTransient<IXeroShotSessionParser, XeroShotSessionParser>();
builder.Services.AddTransient<IXeroCsvShotSessionParser, XeroCsvShotSessionParser>();
builder.Services.RegisterMyLittleRangeBookSqlite(builder.Configuration);
builder.Services.RegisterFisherForMyLittleRangeBook(builder.Configuration);

using IHost         host  = builder.Build();
using IServiceScope scope = host.Services.CreateScope();

ConsoleApp.ServiceProvider = scope.ServiceProvider;
ConsoleApp.ConsoleAppBuilder app = ConsoleApp.Create();

ILogger logger = host.Services.GetRequiredService<ILogger>();
logger.Debug("MyLittleRangeBook CLI v{AppVersion}", typeof(ReturnCodes).Assembly.GetAssemblyVersionInformation());

// The repairs log their failures and don't stop the command from running.
await host.Services.GetRequiredService<IFirearmNameKeyRepair>().RepairAsync().ConfigureAwait(false);
await host.Services.GetRequiredService<IGuiRangeSessionDateRepair>().RepairAsync().ConfigureAwait(false);

await app.RunAsync(args).ConfigureAwait(false);

await Log.CloseAndFlushAsync().ConfigureAwait(false);