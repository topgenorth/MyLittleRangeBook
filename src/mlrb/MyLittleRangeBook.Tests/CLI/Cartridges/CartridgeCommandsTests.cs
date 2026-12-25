using FluentResults;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Console;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Tests.CLI.Cartridges
{
    public sealed class CartridgeCommandsTests
    {
        [Fact]
        public async Task AddCartridge_forwards_measurement_use_tags_and_duplicate_confirmation()
        {
            ICliDisplay display = Substitute.For<ICliDisplay>();
            ILogger logger = Substitute.For<ILogger>();
            ICartridgeCatalogService catalogService = Substitute.For<ICartridgeCatalogService>();
            MlrbId cartridgeId = new();
            catalogService.AddCustomAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<decimal?>(),
                                          Arg.Any<CartridgeDiameterUnit?>(), Arg.Any<IReadOnlyList<CartridgeUseType>>(),
                                          Arg.Any<bool>(), Arg.Any<CancellationToken>())
                          .Returns(Task.FromResult(Result.Ok(cartridgeId)));
            CartridgeCommands command = new(logger, display, catalogService);

            int result = await command.AddCartridge(".357 Magnum", "357", 9.07m, CartridgeDiameterUnit.Millimeter,
                                                    handgun: true, rifle: true, confirmDistinct: true,
                                                    cancellationToken: TestContext.Current.CancellationToken);

            result.ShouldBe(ReturnCodes.SUCCESS);
            await catalogService.Received(1).AddCustomAsync(
                ".357 Magnum",
                "357",
                9.07m,
                CartridgeDiameterUnit.Millimeter,
                Arg.Is<IReadOnlyList<CartridgeUseType>>(useTags =>
                    useTags.SequenceEqual(new[] { CartridgeUseType.Handgun, CartridgeUseType.Rifle })),
                true,
                Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task AddCartridge_reports_duplicate_candidates_without_creating_a_custom_entry()
        {
            ICliDisplay display = Substitute.For<ICliDisplay>();
            ILogger logger = Substitute.For<ILogger>();
            ICartridgeCatalogService catalogService = Substitute.For<ICartridgeCatalogService>();
            catalogService.AddCustomAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<decimal?>(),
                                          Arg.Any<CartridgeDiameterUnit?>(), Arg.Any<IReadOnlyList<CartridgeUseType>>(),
                                          false, Arg.Any<CancellationToken>())
                          .Returns(Task.FromResult(Result.Fail<MlrbId>("Possible cartridge matches require manual review.")));
            CartridgeCommands command = new(logger, display, catalogService);

            int result = await command.AddCartridge(".357 Magnum",
                                                    cancellationToken: TestContext.Current.CancellationToken);

            result.ShouldBe(ReturnCodes.FAILURE);
            display.Received(1).PrintFailure(Arg.Is<string>(message => message.Contains("manual review", StringComparison.Ordinal)));
        }

        [Fact]
        public async Task CorrectCartridge_forwards_the_explicit_duplicate_review_decision()
        {
            ICliDisplay display = Substitute.For<ICliDisplay>();
            ILogger logger = Substitute.For<ILogger>();
            ICartridgeCatalogService catalogService = Substitute.For<ICartridgeCatalogService>();
            MlrbId cartridgeId = new();
            catalogService.CorrectCustomAsync(Arg.Any<MlrbId>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<decimal?>(),
                                             Arg.Any<CartridgeDiameterUnit?>(), Arg.Any<IReadOnlyList<CartridgeUseType>>(),
                                             true, false, false, Arg.Any<CancellationToken>())
                          .Returns(Task.FromResult(Result.Ok()));
            CartridgeCommands command = new(logger, display, catalogService);

            int result = await command.CorrectCartridge(cartridgeId,
                                                       "New name",
                                                       confirmDistinct: true,
                                                       cancellationToken: TestContext.Current.CancellationToken);

            result.ShouldBe(ReturnCodes.SUCCESS);
            await catalogService.Received(1).CorrectCustomAsync(
                cartridgeId,
                "New name",
                null,
                null,
                null,
                Arg.Is<IReadOnlyList<CartridgeUseType>>(useTags => useTags.Count == 0),
                true,
                false,
                false,
                Arg.Any<CancellationToken>());
        }
    }
}