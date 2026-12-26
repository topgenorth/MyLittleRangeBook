using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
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
                SimpleRangeSession middleSession =
                    new(new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero));
                SimpleRangeSession newerSession =
                    new(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
                SimpleRangeSession deletedSession = new(new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero))
                {
                    IsActive = false
                };
                await using (IDocumentSession seedSession = store.IdentitySession())
                {
                    seedSession.Store(olderSession);
                    seedSession.Store(middleSession);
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
                    new[] { newerSession.Id, middleSession.Id, olderSession.Id },
                    viewModel.SimpleRangeSessions.Select(x => x.Id));
                Assert.DoesNotContain(deletedSession.Id, viewModel.SimpleRangeSessions.Select(x => x.Id));
                Assert.Equal(2, viewModel.SimpleRangeSessionRows.Count);
                Assert.Equal(newerSession.Id, viewModel.SimpleRangeSessionRows[0].LeftSession?.Id);
                Assert.Equal(middleSession.Id, viewModel.SimpleRangeSessionRows[0].RightSession?.Id);
                Assert.Equal(olderSession.Id, viewModel.SimpleRangeSessionRows[1].LeftSession?.Id);
                Assert.Null(viewModel.SimpleRangeSessionRows[1].RightSession);

                viewModel.SortExpression1 = new(x => x.EventDate, "Event Date");
                Assert.Equal(
                    new[] { olderSession.Id, middleSession.Id, newerSession.Id },
                    viewModel.SimpleRangeSessions.Select(x => x.Id));
                Assert.Equal(olderSession.Id, viewModel.SimpleRangeSessionRows[0].LeftSession?.Id);
                Assert.Equal(middleSession.Id, viewModel.SimpleRangeSessionRows[0].RightSession?.Id);
                Assert.Equal(newerSession.Id, viewModel.SimpleRangeSessionRows[1].LeftSession?.Id);
                Assert.Null(viewModel.SimpleRangeSessionRows[1].RightSession);

                viewModel.SelectedSimpleRangeSession = viewModel.SimpleRangeSessions[0];
                Assert.True(viewModel.SimpleRangeSessions[0].IsSelected);
                viewModel.SelectedSimpleRangeSession = viewModel.SimpleRangeSessions[1];
                Assert.False(viewModel.SimpleRangeSessions[0].IsSelected);
                Assert.True(viewModel.SimpleRangeSessions[1].IsSelected);
            }
            finally
            {
                if (File.Exists(databasePath))
                {
                    File.Delete(databasePath);
                }
            }
        }

        [AvaloniaFact]
        public async Task RefreshButton_ExecutesRefreshCommandThroughCompiledBinding()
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

                await using IDocumentSession session = store.IdentitySession();
                SynchronizationContext.SetSynchronizationContext(new ImmediateSynchronizationContext());
                ListSimpleRangeSessionsViewModel viewModel = new(
                    Substitute.For<ILogger>(),
                    _ => Substitute.For<IDialogService>(),
                    session,
                    Substitute.For<IRangeSessionEventWriter>(),
                    Substitute.For<IImageAssetStore>());
                await viewModel.InitialLoadTask;

                ListSimpleRangeSessionView view = new() { DataContext = viewModel };
                Window window = new() { Content = view };
                window.Show();
                try
                {
                    Button refreshButton = window.GetVisualDescendants().OfType<Button>().First();

                    refreshButton.Command!.Execute(null);
                    await viewModel.RefreshSimpleRangeSessionsListCommand.ExecutionTask!;
                }
                finally
                {
                    window.Close();
                }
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
