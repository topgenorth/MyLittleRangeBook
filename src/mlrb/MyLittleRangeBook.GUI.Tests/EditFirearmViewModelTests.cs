using FluentResults;
using Fisher;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.GUI;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.RangeSessions;
using NSubstitute;
using Serilog;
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

        static CartridgeCatalogItem CreateCartridge(string name, params CartridgeUseType[] useTags) =>
            new(new MlrbId(Guid.CreateVersion7()), name, null, [], [], useTags, null, 0, 0, false, true, true);
    }
}