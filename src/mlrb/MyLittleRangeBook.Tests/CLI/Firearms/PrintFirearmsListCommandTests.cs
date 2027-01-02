using Fisher;
using FluentResults;
using JasperFx.Events.Projections;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Console;
using MyLittleRangeBook.Firearms;
using Spectre.Console;

namespace MyLittleRangeBook.Tests.CLI.Firearms
{
    public sealed class PrintFirearmsListCommandTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task InactiveFirearmsAndTheStatusColumn_AreOnlyListedOnRequest(bool includeInactive)
        {
            CancellationToken cancellationToken = TestContext.Current.CancellationToken;
            string databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-{Guid.CreateVersion7():N}.db");
            DocumentStore store = DocumentStore.For(options =>
            {
                options.Connection($"Data Source={databasePath};Pooling=False");
                options.Projections.Snapshot<Firearm>(SnapshotLifecycle.Inline);
            });
            try
            {
                await store.ApplyAllConfiguredChangesToDatabaseAsync(cancellationToken);
                await using (IDocumentSession seedSession = store.IdentitySession())
                {
                    DateTimeOffset now = DateTimeOffset.UtcNow;
                    seedSession.Events.StartStream<Firearm>(Guid.CreateVersion7(), new FirearmCreated("Kept", now));
                    seedSession.Events.StartStream<Firearm>(Guid.CreateVersion7(), new FirearmCreated("Sold", now),
                                                            new FirearmDeactivated("Sold", now));
                    await seedSession.SaveChangesAsync(cancellationToken);
                }

                IFirearmRoundCountService roundCounts = Substitute.For<IFirearmRoundCountService>();
                roundCounts.GetRoundCountsAsync(Arg.Any<CancellationToken>())
                    .Returns(Result.Ok<IReadOnlyList<FirearmRoundCount>>([new("sold", 4321)]));
                ICartridgeCatalogService catalog = Substitute.For<ICartridgeCatalogService>();
                catalog.GetAllAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>())
                    .Returns(Result.Ok<IReadOnlyList<CartridgeCatalogItem>>([]));
                StringWriter output = new();
                ICliDisplay display = Substitute.For<ICliDisplay>();
                IAnsiConsole console = AnsiConsole.Create(new AnsiConsoleSettings
                {
                    Out = new AnsiConsoleOutput(output)
                });
                // The default width depends on the terminal, and a narrow table cuts off the names.
                console.Profile.Width = 200;
                display.Console.Returns(console);
                await using IQuerySession session = store.QuerySession();
                PrintFirearmsListCommand command = new(Substitute.For<ILogger>(), display, roundCounts, session,
                                                       catalog);

                int result = await command.PrintFirearmsToConsole(includeInactive, cancellationToken);

                result.ShouldBe(ReturnCodes.SUCCESS);
                string text = output.ToString();
                text.ShouldContain("Kept");
                text.Contains("Sold").ShouldBe(includeInactive);
                text.Contains("4321").ShouldBe(includeInactive);
                text.Contains("Status").ShouldBe(includeInactive);
                text.Contains("Inactive").ShouldBe(includeInactive);
            }
            finally
            {
                await store.DisposeAsync();
                await SqliteTestDatabase.DeleteAsync(databasePath);
            }
        }
    }
}
