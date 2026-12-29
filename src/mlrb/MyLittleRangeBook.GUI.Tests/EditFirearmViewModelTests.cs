using FluentResults;
using Fisher;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.GUI;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.RangeSessions;
using NSubstitute;
using Serilog;
using SharedControls.Controls;
using SharedControls.Services;

namespace MyLittleRangeBook.GUI.Tests
{
    public class EditFirearmViewModelTests : TestBase
    {
        [Fact]
        public async Task CartridgeList_FiltersBySelectedFirearmTypeAndShowsAllWhenTypeIsUnselected()
        {
            CartridgeCatalogItem rifle = CreateCartridge("Rifle cartridge", CartridgeUseType.Rifle);
            CartridgeCatalogItem pistol = CreateCartridge("Pistol cartridge", CartridgeUseType.Handgun);
            CartridgeCatalogItem shotgun = CreateCartridge("Shotgun cartridge", CartridgeUseType.Shotgun);
            CartridgeCatalogItem dualUse = CreateCartridge("Dual-use cartridge",
                CartridgeUseType.Rifle, CartridgeUseType.Handgun);
            CartridgeCatalogItem[] cartridges = [rifle, pistol, shotgun, dualUse];
            ICartridgeCatalogService cartridgeService = Substitute.For<ICartridgeCatalogService>();
            cartridgeService.GetAllAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>())
                .Returns(Result.Ok<IReadOnlyList<CartridgeCatalogItem>>(cartridges));

            EditFirearmViewModel viewModel = new(new FirearmViewModel(),
                _ => Substitute.For<IDialogService>(),
                Substitute.For<IDocumentSession>(),
                Substitute.For<IImageAssetStore>(),
                Substitute.For<IFirearmEventWriter>(),
                cartridgeService,
                Substitute.For<ILogger>());
            await viewModel.InitialLoadTask;

            Assert.Equal(cartridges, viewModel.Cartridges);
            Assert.False(viewModel.IsRifleSelected);
            Assert.False(viewModel.IsPistolSelected);
            Assert.False(viewModel.IsShotgunSelected);

            viewModel.IsRifleSelected = true;

            Assert.Equal(new[] { rifle, dualUse }, viewModel.Cartridges);
            Assert.True(viewModel.IsRifleSelected);
            viewModel.SelectedCartridge = rifle;

            viewModel.IsPistolSelected = true;

            Assert.Equal(new[] { pistol, dualUse }, viewModel.Cartridges);
            Assert.True(viewModel.IsPistolSelected);
            Assert.Null(viewModel.SelectedCartridge);

            viewModel.IsShotgunSelected = true;

            Assert.Equal(new[] { shotgun }, viewModel.Cartridges);
            Assert.True(viewModel.IsShotgunSelected);

            viewModel.SelectedType = null;

            Assert.Equal(cartridges, viewModel.Cartridges);
            Assert.False(viewModel.IsRifleSelected);
            Assert.False(viewModel.IsPistolSelected);
            Assert.False(viewModel.IsShotgunSelected);
        }

        [Theory]
        [InlineData(FirearmStatus.Active)]
        [InlineData(FirearmStatus.Inactive)]
        public async Task Save_RecordsAToggledStatusWithItsNote(FirearmStatus status)
        {
            (EditFirearmViewModel viewModel, IFirearmEventWriter writer, IDialogService dialogs) =
                await CreateForExistingAsync(status);
            Assert.False(viewModel.IsStatusChanged);
            viewModel.IsActive = !viewModel.IsActive;
            viewModel.StatusNote = "Why";
            Assert.True(viewModel.IsStatusChanged);
            Assert.Equal(status, viewModel.Item.Status);

            await viewModel.SaveCommand.ExecuteAsync(null);

            bool deactivated = status == FirearmStatus.Active;
            await writer.Received(deactivated ? 1 : 0).DeactivateAsync("Rifle", "Why", Arg.Any<CancellationToken>());
            await writer.Received(deactivated ? 0 : 1).ActivateAsync("Rifle", "Why", Arg.Any<CancellationToken>());
            Assert.NotEqual(status, viewModel.Item.Status);
            dialogs.Received(1).ReturnResultFromOverlayDialog(viewModel.Item);
        }

        [Fact]
        public async Task TheStatus_IsNotRecordedWhenItIsUnchangedOrTheUserCancels()
        {
            (EditFirearmViewModel viewModel, IFirearmEventWriter writer, _) =
                await CreateForExistingAsync(FirearmStatus.Active);
            await viewModel.SaveCommand.ExecuteAsync(null);

            viewModel.IsActive = false;
            viewModel.CancelCommand.Execute(null);

            Assert.Equal(FirearmStatus.Active, viewModel.Item.Status);
            await writer.DidNotReceive().DeactivateAsync(Arg.Any<string?>(), Arg.Any<string?>(),
                                                         Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task Save_WhenTheStatusCannotBeRecorded_KeepsTheDialogOpen()
        {
            (EditFirearmViewModel viewModel, IFirearmEventWriter writer, IDialogService dialogs) =
                await CreateForExistingAsync(FirearmStatus.Active);
            writer.DeactivateAsync(Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
                .Returns(Result.Fail<FirearmStatusChange>("Database is locked."));
            viewModel.IsActive = false;

            await viewModel.SaveCommand.ExecuteAsync(null);

            Assert.Equal(FirearmStatus.Active, viewModel.Item.Status);
            await dialogs.Received(1).ShowOverlayDialogAsync<DialogResult>(
                Arg.Any<string>(), "Database is locked.", Arg.Any<DialogCommand[]>());
            dialogs.DidNotReceive().ReturnResultFromOverlayDialog(Arg.Any<object?>());
        }

        static async Task<(EditFirearmViewModel, IFirearmEventWriter, IDialogService)> CreateForExistingAsync(
            FirearmStatus status)
        {
            CartridgeCatalogItem cartridge = CreateCartridge("Rifle cartridge", CartridgeUseType.Rifle);
            ICartridgeCatalogService catalog = Substitute.For<ICartridgeCatalogService>();
            catalog.GetAllAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>())
                .Returns(Result.Ok<IReadOnlyList<CartridgeCatalogItem>>([cartridge]));
            Result<FirearmStatusChange> changed =
                Result.Ok(new FirearmStatusChange("Rifle", true, DateTimeOffset.UtcNow));
            IFirearmEventWriter writer = Substitute.For<IFirearmEventWriter>();
            writer.UpdateDetailsAsync(Arg.Any<Guid>(), Arg.Any<MlrbId>(), Arg.Any<FirearmType>(), Arg.Any<string?>(),
                                      Arg.Any<CancellationToken>())
                .Returns(Result.Ok(DateTimeOffset.UtcNow));
            writer.ActivateAsync(Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(changed);
            writer.DeactivateAsync(Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
                .Returns(changed);
            IDialogService dialogs = Substitute.For<IDialogService>();
            Firearm firearm = new()
            {
                Id = Guid.CreateVersion7(),
                Name = "Rifle",
                CartridgeId = cartridge.Id,
                Type = FirearmType.Rifle,
                Status = status
            };
            EditFirearmViewModel viewModel = new(new FirearmViewModel(firearm, 0), _ => dialogs,
                                                 Substitute.For<IDocumentSession>(), Substitute.For<IImageAssetStore>(),
                                                 writer, catalog, Substitute.For<ILogger>());
            await viewModel.InitialLoadTask;
            return (viewModel, writer, dialogs);
        }

        static CartridgeCatalogItem CreateCartridge(string name, params CartridgeUseType[] useTags) =>
            new(new MlrbId(Guid.CreateVersion7()), name, null, [], [], useTags, null, 0, 0, false, true, true);
    }
}