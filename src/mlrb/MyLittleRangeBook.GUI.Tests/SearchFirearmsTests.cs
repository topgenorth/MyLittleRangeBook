using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Fisher;
using FluentResults;
using JasperFx.Events;
using JasperFx.Events.Projections;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.ImageAssets;
using NSubstitute;
using Serilog;

namespace MyLittleRangeBook.GUI.Tests
{
    public class SearchFirearmsTests : TestBase
    {
        [AvaloniaFact]
        public Task TypingInTheSearchBox_ListsOnlyFirearmsWithMatchingNames() => WithViewModelAsync(async viewModel =>
        {
            FluentTheme theme = new();
            Application.Current!.Styles.Add(theme);
            Window window = new() { Content = new ManageFirearmsView { DataContext = viewModel } };
            try
            {
                window.Show();
                TextBox searchBox = window.GetVisualDescendants().OfType<TextBox>().Single();
                Assert.Equal(["Remington 700", "Tikka T3x"], Names(viewModel));

                searchBox.Text = "tikka";
                Assert.Equal(["Tikka T3x"], Names(viewModel));

                await viewModel.RefreshCommand.ExecuteAsync(null);
                Assert.Equal(["Tikka T3x"], Names(viewModel));

                searchBox.Text = "";
                Assert.Equal(["Remington 700", "Tikka T3x"], Names(viewModel));
            }
            finally
            {
                window.Close();
                Application.Current.Styles.Remove(theme);
            }
        });

        [AvaloniaFact]
        public Task InactiveFirearms_AreFoundOnlyWhenTheyAreShown() => WithViewModelAsync(viewModel =>
        {
            viewModel.FilterString = "TIKKA";
            Assert.Equal(["Tikka T3x"], Names(viewModel));

            viewModel.ShowInactive = true;
            Assert.Equal(["Tikka M55", "Tikka T3x"], Names(viewModel));

            viewModel.FilterString = "Sako";
            Assert.Empty(Names(viewModel));
            return Task.CompletedTask;
        });

        [AvaloniaFact]
        public Task Refreshing_DoesNotSelectAFirearmThatTheSearchHides() => WithViewModelAsync(async viewModel =>
        {
            viewModel.SelectedFirearm = viewModel.FirearmViewModels.Single(firearm => firearm.Name == "Tikka T3x");
            viewModel.FilterString    = "Remington";

            await viewModel.RefreshCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();

            Assert.Null(viewModel.SelectedFirearm);
        });

        static IEnumerable<string> Names(ManageFirearmsViewModel viewModel)
        {
            Dispatcher.UIThread.RunJobs();
            return viewModel.FirearmViewModels.Select(firearm => firearm.Name);
        }

        static async Task WithViewModelAsync(Func<ManageFirearmsViewModel, Task> test)
        {
            string databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-gui-{Guid.NewGuid():N}.db");
            DocumentStore store = DocumentStore.For(options =>
            {
                options.Connection($"Data Source={databasePath};Pooling=False");
                options.Schema.For<Firearm>().UniqueIndex(firearm => firearm.NameKey).UseNumericRevisions();
                options.Projections.Snapshot<Firearm>(SnapshotLifecycle.Inline);
            });
            try
            {
                await store.ApplyAllConfiguredChangesToDatabaseAsync(TestContext.Current.CancellationToken);
                await using (IDocumentSession seedSession = store.IdentitySession())
                {
                    DateTimeOffset now = DateTimeOffset.UtcNow;
                    seedSession.Events.StartStream<Firearm>(Guid.CreateVersion7(), new FirearmCreated("Tikka T3x", now));
                    seedSession.Events.StartStream<Firearm>(Guid.CreateVersion7(),
                                                            new FirearmCreated("Remington 700", now));
                    seedSession.Events.StartStream<Firearm>(Guid.CreateVersion7(), new FirearmCreated("Tikka M55", now),
                                                            new FirearmDeactivated("Tikka M55", now));
                    await seedSession.SaveChangesAsync(TestContext.Current.CancellationToken);
                }

                IFirearmRoundCountService roundCounts = Substitute.For<IFirearmRoundCountService>();
                roundCounts.GetRoundCountsAsync(Arg.Any<CancellationToken>())
                    .Returns(Result.Ok<IReadOnlyList<FirearmRoundCount>>([]));
                ICartridgeCatalogService catalog = Substitute.For<ICartridgeCatalogService>();
                catalog.GetAllAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>())
                    .Returns(Result.Ok<IReadOnlyList<CartridgeCatalogItem>>([]));

                await using IDocumentSession session = store.IdentitySession();
                ManageFirearmsViewModel viewModel = new(
                    _ => Substitute.For<IDialogService>(), Substitute.For<ILogger>(), session, roundCounts, catalog,
                    Substitute.For<IImageAssetStore>(), Substitute.For<IFirearmEventWriter>());
                await viewModel.InitialLoadTask;
                Dispatcher.UIThread.RunJobs();
                await test(viewModel);
            }
            finally
            {
                await store.DisposeAsync();
                await SqliteTestDatabase.DeleteAsync(databasePath);
            }
        }
    }
}
