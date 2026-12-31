using FluentResults;
using Fisher;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Console;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Tests.CLI.Firearms
{
    public sealed class AddFirearmCommandTests
    {
        static readonly CartridgeCatalogItem Cartridge =
            new(new MlrbId(), "6x45mm", null, [], [], [], null, 0, 0, false, true, true);

        /// <summary>
        ///     The name, and both forms of the ID.
        /// </summary>
        public static TheoryData<string> CartridgeTexts =>
            [" 6X45MM ", Cartridge.Id.ToString(), Cartridge.Id.ToGuid().ToString()];

        [Theory]
        [MemberData(nameof(CartridgeTexts))]
        public async Task AddFirearm_ForwardsNameCartridgeAndTypeToEventWriter(string cartridge)
        {
            ICliDisplay display = Substitute.For<ICliDisplay>();
            ILogger logger = Substitute.For<ILogger>();
            IFirearmEventWriter writer = Substitute.For<IFirearmEventWriter>();
            MlrbId cartridgeId = Cartridge.Id;
            Guid firearmId = Guid.CreateVersion7();
            writer.CreateAsync("Glock 19", cartridgeId, FirearmType.Pistol, Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(Result.Ok(firearmId)));
            AddFirearmCommand command = new(logger, display, writer, Catalog());

            int result = await command.AddFirearm("Glock 19", cartridge, FirearmType.Pistol,
                TestContext.Current.CancellationToken);

            Assert.Equal(ReturnCodes.SUCCESS, result);
            await writer.Received(1).CreateAsync("Glock 19", cartridgeId, FirearmType.Pistol,
                Arg.Any<CancellationToken>());
            display.Received(1).PrintSuccess(Arg.Is<string>(message => message.Contains(firearmId.ToString())));
        }

        [Fact]
        public async Task AddFirearm_ReturnsTheFirearmFailureCodeWhenWriterRejectsDetails()
        {
            ICliDisplay display = Substitute.For<ICliDisplay>();
            IFirearmEventWriter writer = Substitute.For<IFirearmEventWriter>();
            writer.CreateAsync(Arg.Any<string>(), Arg.Any<MlrbId>(), Arg.Any<FirearmType>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(Result.Fail<Guid>("A firearm type is required.")));
            AddFirearmCommand command = new(Substitute.For<ILogger>(), display, writer, Catalog());

            int result = await command.AddFirearm("Glock 19", Cartridge.Name, FirearmType.Unknown,
                TestContext.Current.CancellationToken);

            Assert.Equal(ReturnCodes.FIREARM_ADD_FAILURE, result);
            display.Received(1).PrintFailure(Arg.Is<string>(message => message.Contains("type is required")));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public async Task AddFirearm_UsesSharedValidationForMissingName(string? firearmName)
        {
            ICliDisplay display = Substitute.For<ICliDisplay>();
            ILogger logger = Substitute.For<ILogger>();
            IDocumentSession session = Substitute.For<IDocumentSession>();
            ICartridgeCatalogService catalog = Catalog();
            IFirearmEventWriter writer = new FirearmEventWriter(session, catalog, logger);
            AddFirearmCommand command = new(logger, display, writer, catalog);

            int result = await command.AddFirearm(firearmName, Cartridge.Name,
                FirearmType.Rifle, TestContext.Current.CancellationToken);

            Assert.Equal(ReturnCodes.FIREARM_ADD_FAILURE, result);
            display.Received(1).PrintFailure(Arg.Is<string>(message =>
                message.Contains("A firearm name is required.")));
        }

        [Fact]
        public async Task AddFirearm_RefusesAnUnknownCartridge()
        {
            ICliDisplay display = Substitute.For<ICliDisplay>();
            IFirearmEventWriter writer = Substitute.For<IFirearmEventWriter>();
            AddFirearmCommand command = new(Substitute.For<ILogger>(), display, writer, Catalog());

            int result = await command.AddFirearm("Glock 19", "6x45", FirearmType.Rifle,
                TestContext.Current.CancellationToken);

            Assert.Equal(ReturnCodes.FIREARM_ADD_FAILURE, result);
            display.Received(1).PrintFailure(
                "Failed to add firearm: Cartridge '6x45' was not found. Similar cartridges: '6x45mm'.");
            Assert.Empty(writer.ReceivedCalls());
        }

        static ICartridgeCatalogService Catalog()
        {
            ICartridgeCatalogService catalog = Substitute.For<ICartridgeCatalogService>();
            catalog.GetAllAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>())
                   .Returns(Task.FromResult(Result.Ok<IReadOnlyList<CartridgeCatalogItem>>([Cartridge])));
            return catalog;
        }
    }
}