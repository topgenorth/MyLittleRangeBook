using Avalonia.Headless.XUnit;
using Avalonia.Platform.Storage;
using Fisher;
using FluentResults;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.GUI;
using MyLittleRangeBook.GUI.Helper;
using MyLittleRangeBook.ImageAssets;
using MyLittleRangeBook.RangeSessions;
using NSubstitute;
using Serilog;
using SharedControls.Controls;
using SharedControls.Services;

namespace MyLittleRangeBook.GUI.Tests
{
    public class EditSimpleRangeSessionViewModelTests : TestBase
    {
        [Fact]
        public async Task InitialLoad_IncludesFirearmAndRangeNamesOnlyOnce()
        {
            string databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-gui-{Guid.NewGuid():N}.db");

            try
            {
                await using DocumentStore store = DocumentStore.For(options =>
                                                                    {
                                                                        options.Connection(
                                                                            $"Data Source={databasePath};Pooling=False");
                                                                        options.Schema.For<Firearm>();
                                                                        options.Schema.For<SimpleRangeSession>();
                                                                    });
                await store.ApplyAllConfiguredChangesToDatabaseAsync(TestContext.Current.CancellationToken);

                await using (IDocumentSession seedSession = store.IdentitySession())
                {
                    seedSession.Store(new Firearm { Name = "Shared" });
                    seedSession.Store(new Firearm { Name = "Record only" });
                    seedSession.Store(new Firearm { Name = "Inactive record", Status = FirearmStatus.Inactive });
                    seedSession.Store(new SimpleRangeSession { FirearmName = "inactive RECORD" });
                    seedSession.Store(new SimpleRangeSession
                    {
                        FirearmName = " Shared ",
                        RangeName = "Range One"
                    });
                    seedSession.Store(new SimpleRangeSession
                    {
                        FirearmName = "shared",
                        RangeName = " range one "
                    });
                    seedSession.Store(new SimpleRangeSession
                    {
                        FirearmName = "History only",
                        RangeName = "Outdoor Range"
                    });
                    seedSession.Store(new SimpleRangeSession
                    {
                        FirearmName = "History only",
                        RangeName = " "
                    });
                    await seedSession.SaveChangesAsync(TestContext.Current.CancellationToken);
                }

                await using IDocumentSession session = store.IdentitySession();
                SimpleRangeSessionViewModel item = NewRangeSession();
                EditSimpleRangeSessionViewModel viewModel = new(
                    _ => Substitute.For<IDialogService>(),
                    Substitute.For<ILogger>(),
                    session,
                    Substitute.For<IRangeSessionEventWriter>(),
                    Substitute.For<IImageAssetStore>(),
                    item);

                await viewModel.InitialLoadTask;

                Assert.Equal(
                    new[] { "History only", "Record only", "Shared" },
                    viewModel.FirearmNames);
                Assert.Equal(new[] { "Outdoor Range", "Range One" }, viewModel.RangeNames);
            }
            finally
            {
                await SqliteTestDatabase.DeleteAsync(databasePath);
            }
        }

        [Fact]
        public async Task SaveAsync_WhenCreateSucceeds_ReturnsItemAndUsesDateOnlyEvent()
        {
            SimpleRangeSessionViewModel item = NewRangeSession();
            IRangeSessionEventWriter eventWriter = Substitute.For<IRangeSessionEventWriter>();
            eventWriter.CreateAsync(
                    Arg.Any<SimpleRangeSessionCreatedFromGui>(),
                    Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(Result.Ok()));
            IDialogService dialogService = Substitute.For<IDialogService>();
            EditSimpleRangeSessionViewModel viewModel =
                CreateViewModel(item, eventWriter, dialogService);

            await viewModel.SaveCommand.ExecuteAsync(null);

            await eventWriter.Received(1).CreateAsync(
                Arg.Is<SimpleRangeSessionCreatedFromGui>(rangeSessionEvent =>
                    rangeSessionEvent.EventDate == new DateOnly(2026, 12, 13)
                    && rangeSessionEvent.FirearmName == "Rifle"
                    && rangeSessionEvent.RangeName == string.Empty
                    && rangeSessionEvent.RoundsFired == 0),
                Arg.Any<CancellationToken>());
            dialogService.Received(1).ReturnResultFromOverlayDialog(item);
        }

        [Fact]
        public async Task SaveAsync_WhenReopeningNewlyCreatedSessionWithoutChanges_DoesNotCreateItAgain()
        {
            SimpleRangeSessionViewModel item = NewRangeSession();
            IRangeSessionEventWriter eventWriter = Substitute.For<IRangeSessionEventWriter>();
            eventWriter.CreateAsync(
                    Arg.Any<SimpleRangeSessionCreatedFromGui>(),
                    Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(Result.Ok()));
            IDialogService dialogService = Substitute.For<IDialogService>();
            EditSimpleRangeSessionViewModel createViewModel =
                CreateViewModel(item, eventWriter, dialogService);

            await createViewModel.SaveCommand.ExecuteAsync(null);

            EditSimpleRangeSessionViewModel editViewModel =
                CreateViewModel(item, eventWriter, dialogService);
            await editViewModel.SaveCommand.ExecuteAsync(null);

            await eventWriter.Received(1).CreateAsync(
                Arg.Any<SimpleRangeSessionCreatedFromGui>(),
                Arg.Any<CancellationToken>());
            await eventWriter.DidNotReceive().UpdateAsync(
                Arg.Any<SimpleRangeSessionModifiedFromGui>(),
                Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task SaveAsync_WhenCreateFails_ShowsErrorAndKeepsDialogOpen()
        {
            SimpleRangeSessionViewModel item = NewRangeSession();
            IRangeSessionEventWriter eventWriter = Substitute.For<IRangeSessionEventWriter>();
            eventWriter.CreateAsync(
                    Arg.Any<SimpleRangeSessionCreatedFromGui>(),
                    Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(Result.Fail("The event could not be stored.")));
            IDialogService dialogService = Substitute.For<IDialogService>();
            dialogService.ShowOverlayDialogAsync<DialogResult>(
                    Arg.Any<string>(),
                    Arg.Any<object?>(),
                    Arg.Any<DialogCommand[]>())
                .Returns(Task.FromResult(DialogResult.Ok));
            EditSimpleRangeSessionViewModel viewModel =
                CreateViewModel(item, eventWriter, dialogService);

            await viewModel.SaveCommand.ExecuteAsync(null);

            await dialogService.Received(1).ShowOverlayDialogAsync<DialogResult>(
                "Error",
                "The event could not be stored.",
                DialogCommands.Ok);
            dialogService.DidNotReceive().ReturnResultFromOverlayDialog(Arg.Any<object>());
        }

        [Fact]
        public async Task SaveAsync_WhenEditing_UpdatesEventStreamAndReturnsItem()
        {
            SimpleRangeSessionViewModel item = new(new SimpleRangeSession(new DateTime(2026, 12, 13))
            {
                Id = Guid.CreateVersion7(),
                FirearmName = "Rifle",
                RangeName = "North Range",
                RoundsFired = 12
            })
            {
                RangeName = "South Range",
                RoundsFired = 18
            };
            DateTimeOffset beforeSave = DateTimeOffset.UtcNow;
            IRangeSessionEventWriter eventWriter = Substitute.For<IRangeSessionEventWriter>();
            eventWriter.UpdateAsync(
                    Arg.Any<SimpleRangeSessionModifiedFromGui>(),
                    Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(Result.Ok()));
            IDialogService dialogService = Substitute.For<IDialogService>();
            EditSimpleRangeSessionViewModel viewModel =
                CreateViewModel(item, eventWriter, dialogService);

            await viewModel.SaveCommand.ExecuteAsync(null);
            DateTimeOffset afterSave = DateTimeOffset.UtcNow;

            await eventWriter.Received(1).UpdateAsync(
                Arg.Is<SimpleRangeSessionModifiedFromGui>(rangeSessionEvent =>
                    rangeSessionEvent.Id == item.Id
                    && rangeSessionEvent.PreviousRangeName == "North Range"
                    && rangeSessionEvent.PreviousRoundsFired == 12
                    && rangeSessionEvent.RangeName == "South Range"
                    && rangeSessionEvent.RoundsFired == 18
                    && rangeSessionEvent.OccurredUtc >= beforeSave
                    && rangeSessionEvent.OccurredUtc <= afterSave),
                Arg.Any<CancellationToken>());
            Assert.InRange(item.Modified, beforeSave, afterSave);
            dialogService.Received(1).ReturnResultFromOverlayDialog(item);
        }

        [Fact]
        public async Task SaveAsync_WhenNothingChanged_ReturnsItemWithoutWritingEvents()
        {
            SimpleRangeSessionViewModel item = new(new SimpleRangeSession(new DateTime(2026, 12, 13))
            {
                Id = Guid.CreateVersion7(),
                FirearmName = "Rifle",
                RangeName = "North Range",
                RoundsFired = 12
            });
            IRangeSessionEventWriter eventWriter = Substitute.For<IRangeSessionEventWriter>();
            IDialogService dialogService = Substitute.For<IDialogService>();
            EditSimpleRangeSessionViewModel viewModel =
                CreateViewModel(item, eventWriter, dialogService);

            await viewModel.SaveCommand.ExecuteAsync(null);

            await eventWriter.DidNotReceive().CreateAsync(
                Arg.Any<SimpleRangeSessionCreatedFromGui>(),
                Arg.Any<CancellationToken>());
            await eventWriter.DidNotReceive().UpdateAsync(
                Arg.Any<SimpleRangeSessionModifiedFromGui>(),
                Arg.Any<CancellationToken>());
            dialogService.Received(1).ReturnResultFromOverlayDialog(item);
        }

        [Fact]
        public async Task SaveAsync_WhenOnlyImageWasAdded_ReturnsItemWithoutUpdatingSessionEventStream()
        {
            SimpleRangeSessionViewModel item = new(new SimpleRangeSession(new DateTime(2026, 12, 13))
            {
                Id = Guid.CreateVersion7(),
                FirearmName = "Rifle",
                RangeName = "North Range",
                RoundsFired = 12
            });
            IRangeSessionEventWriter eventWriter = Substitute.For<IRangeSessionEventWriter>();
            IDialogService dialogService = Substitute.For<IDialogService>();
            EditSimpleRangeSessionViewModel viewModel =
                CreateViewModel(item, eventWriter, dialogService);
            item.Images.Add(new SimpleRangeSessionImage(Guid.CreateVersion7(),
                                                        "target.png",
                                                        "image/png",
                                                        128,
                                                        "content-hash"));

            await viewModel.SaveCommand.ExecuteAsync(null);

            await eventWriter.DidNotReceive().UpdateAsync(
                Arg.Any<SimpleRangeSessionModifiedFromGui>(),
                Arg.Any<CancellationToken>());
            dialogService.Received(1).ReturnResultFromOverlayDialog(item);
        }

        [Fact]
        public async Task CancelAsync_WhenNewItemHasNoChanges_ClosesWithoutConfirmation()
        {
            SimpleRangeSessionViewModel item = new();
            IRangeSessionEventWriter eventWriter = Substitute.For<IRangeSessionEventWriter>();
            IDialogService dialogService = Substitute.For<IDialogService>();
            dialogService.ShowOverlayDialogAsync<DialogResult>(
                    Arg.Any<string>(),
                    Arg.Any<object?>(),
                    Arg.Any<DialogCommand[]>())
                .Returns(Task.FromResult(DialogResult.No));
            EditSimpleRangeSessionViewModel viewModel =
                CreateViewModel(item, eventWriter, dialogService);

            await viewModel.CancelCommand.ExecuteAsync(null);

            await dialogService.DidNotReceive().ShowOverlayDialogAsync<DialogResult>(
                Arg.Any<string>(),
                Arg.Any<object?>(),
                Arg.Any<DialogCommand[]>());
            dialogService.Received(1).ReturnResultFromOverlayDialog(null);
        }

        [Fact]
        public async Task CancelAsync_WhenExistingItemHasNoChanges_ClosesWithoutConfirmation()
        {
            SimpleRangeSessionViewModel item = new(new SimpleRangeSession(new DateTime(2026, 12, 13))
            {
                Id = Guid.CreateVersion7(),
                FirearmName = "Rifle",
                RangeName = "North Range",
                RoundsFired = 12
            });
            IRangeSessionEventWriter eventWriter = Substitute.For<IRangeSessionEventWriter>();
            IDialogService dialogService = Substitute.For<IDialogService>();
            dialogService.ShowOverlayDialogAsync<DialogResult>(
                    Arg.Any<string>(),
                    Arg.Any<object?>(),
                    Arg.Any<DialogCommand[]>())
                .Returns(Task.FromResult(DialogResult.No));
            EditSimpleRangeSessionViewModel viewModel =
                CreateViewModel(item, eventWriter, dialogService);

            await viewModel.CancelCommand.ExecuteAsync(null);

            await dialogService.DidNotReceive().ShowOverlayDialogAsync<DialogResult>(
                Arg.Any<string>(),
                Arg.Any<object?>(),
                Arg.Any<DialogCommand[]>());
            dialogService.Received(1).ReturnResultFromOverlayDialog(null);
        }

        [Fact]
        public async Task CancelAsync_WhenItemHasChanges_ShowsDiscardConfirmation()
        {
            SimpleRangeSessionViewModel item = new(new SimpleRangeSession(new DateTime(2026, 12, 13))
            {
                Id = Guid.CreateVersion7(),
                FirearmName = "Rifle",
                RangeName = "North Range",
                RoundsFired = 12
            })
            {
                Notes = "Unsaved notes"
            };
            IRangeSessionEventWriter eventWriter = Substitute.For<IRangeSessionEventWriter>();
            IDialogService dialogService = Substitute.For<IDialogService>();
            dialogService.ShowOverlayDialogAsync<DialogResult>(
                    Arg.Any<string>(),
                    Arg.Any<object?>(),
                    Arg.Any<DialogCommand[]>())
                .Returns(Task.FromResult(DialogResult.No));
            EditSimpleRangeSessionViewModel viewModel =
                CreateViewModel(item, eventWriter, dialogService);

            await viewModel.CancelCommand.ExecuteAsync(null);

            await dialogService.Received(1).ShowOverlayDialogAsync<DialogResult>(
                "Cancel editing?",
                "Do you want to discard your changes?",
                Arg.Any<DialogCommand[]>());
            dialogService.DidNotReceive().ReturnResultFromOverlayDialog(Arg.Any<object?>());
        }

        [Fact]
        public void NewRangeSession_AllowsNoRangeAndEnforcesRoundBounds()
        {
            SimpleRangeSessionViewModel item = NewRangeSession();

            item.Validate();

            Assert.False(item.HasErrors);

            item.RoundsFired = -1;
            item.Validate();

            Assert.True(item.HasErrors);

            item.RoundsFired = 10001;
            item.Validate();

            Assert.True(item.HasErrors);
        }

        [AvaloniaFact]
        public async Task AddImageFiles_AddsWebpImageToNewRangeSession()
        {
            byte[] bytes = Convert.FromBase64String(
                "UklGRjwAAABXRUJQVlA4IDAAAADQAQCdASoCAAIAAUAmJaACdLoB+AADsAD+8ut//NgVzXPv9//S4P0uD9Lg/9KQAAA=");
            SimpleRangeSessionViewModel item = NewRangeSession();
            EditSimpleRangeSessionViewModel viewModel = CreateViewModel(
                item, Substitute.For<IRangeSessionEventWriter>(), Substitute.For<IDialogService>());
            IStorageFile file = Substitute.For<IStorageFile>();
            file.Name.Returns("target.webp");
            file.OpenReadAsync().Returns(Task.FromResult<Stream>(new MemoryStream(bytes)));

            await viewModel.AddImageFilesAsync([file]);

            SimpleRangeSessionImageViewModel image = Assert.Single(viewModel.Images);
            Assert.Equal("target.webp", image.OriginalFileName);
            Assert.Equal("image/webp", image.MediaType);
            Assert.Equal(bytes, image.ImageBytes);
        }

        [Fact]
        public void ImagePicker_OffersWebpFiles()
        {
            Assert.Contains("*.webp", FileHelper.ImageFileType.Patterns!);
            Assert.Contains("image/webp", FileHelper.ImageFileType.MimeTypes!);
        }

        static SimpleRangeSessionViewModel NewRangeSession() =>
            new()
            {
                EventDate = new DateTime(2026, 12, 13),
                FirearmName = "Rifle",
                RangeName = string.Empty,
                RoundsFired = 0
            };

        static EditSimpleRangeSessionViewModel CreateViewModel(
            SimpleRangeSessionViewModel item,
            IRangeSessionEventWriter eventWriter,
            IDialogService dialogService) =>
            new(
                _ => dialogService,
                Substitute.For<ILogger>(),
                Substitute.For<IDocumentSession>(),
                eventWriter,
                Substitute.For<IImageAssetStore>(),
                item);
    }
}
