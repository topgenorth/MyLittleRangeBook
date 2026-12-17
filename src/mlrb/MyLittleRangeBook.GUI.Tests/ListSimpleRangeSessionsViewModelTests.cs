using Fisher;
using MyLittleRangeBook.GUI.listSimpleRangeSession;
using MyLittleRangeBook.RangeSessions;
using NSubstitute;
using Serilog;
using SharedControls.Services;

namespace MyLittleRangeBook.GUI.Tests
{
    public class ListSimpleRangeSessionsViewModelTests : TestBase
    {
        [Fact]
        public async Task InitialLoad_DisplaysRangeSessionsMostRecentFirst()
        {
            string databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-gui-{Guid.NewGuid():N}.db");

            try
            {
                await using DocumentStore store = DocumentStore.For(options =>
                                                                    {
                                                                        options.Connection(
                                                                            $"Data Source={databasePath};Pooling=False");
                                                                        options.Schema.For<SimpleRangeSession>();
                                                                    });
                await store.ApplyAllConfiguredChangesToDatabaseAsync(TestContext.Current.CancellationToken);

                SimpleRangeSession olderSession =
                    new(new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero));
                SimpleRangeSession newerSession =
                    new(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
                SimpleRangeSession deletedSession = new(new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero))
                {
                    IsActive = false
                };
                await using (IDocumentSession seedSession = store.IdentitySession())
                {
                    seedSession.Store(olderSession);
                    seedSession.Store(newerSession);
                    seedSession.Store(deletedSession);
                    await seedSession.SaveChangesAsync(TestContext.Current.CancellationToken);
                }

                await using IDocumentSession session = store.IdentitySession();
                SynchronizationContext.SetSynchronizationContext(new ImmediateSynchronizationContext());
                ListSimpleRangeSessionsViewModel viewModel = new(
                    Substitute.For<ILogger>(),
                    _ => Substitute.For<IDialogService>(),
                    session,
                    Substitute.For<IRangeSessionEventWriter>(),
                    Substitute.For<IImageAssetStore>());

                await viewModel.InitialLoadTask;

                Assert.Equal(
                    new[] { newerSession.Id, olderSession.Id },
                    viewModel.SimpleRangeSessions.Select(x => x.Id));
                Assert.DoesNotContain(deletedSession.Id, viewModel.SimpleRangeSessions.Select(x => x.Id));
            }
            finally
            {
                if (File.Exists(databasePath))
                {
                    File.Delete(databasePath);
                }
            }
        }

        sealed class ImmediateSynchronizationContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback callback, object? state) => callback(state);
        }
    }
}
