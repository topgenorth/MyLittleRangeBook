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
        [Fact]
        public async Task AddFirearm_ForwardsNameCartridgeAndTypeToEventWriter()
        {
            ICliDisplay display = Substitute.For<ICliDisplay>();
            ILogger logger = Substitute.For<ILogger>();
            IFirearmEventWriter writer = Substitute.For<IFirearmEventWriter>();
            MlrbId cartridgeId = new(Guid.CreateVersion7());
            Guid firearmId = Guid.CreateVersion7();
            writer.CreateAsync("Glock 19", cartridgeId, FirearmType.Pistol, Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(Result.Ok(firearmId)));
            AddFirearmCommand command = new(logger, display, writer);

            int result = await command.AddFirearm("Glock 19", cartridgeId, FirearmType.Pistol,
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
            MlrbId cartridgeId = new(Guid.CreateVersion7());
            writer.CreateAsync(Arg.Any<string>(), Arg.Any<MlrbId>(), Arg.Any<FirearmType>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(Result.Fail<Guid>("A firearm type is required.")));
            AddFirearmCommand command = new(Substitute.For<ILogger>(), display, writer);

            int result = await command.AddFirearm("Glock 19", cartridgeId, FirearmType.Unknown,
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
            ICartridgeCatalogService catalog = Substitute.For<ICartridgeCatalogService>();
            IFirearmEventWriter writer = new FirearmEventWriter(session, catalog, logger);
            AddFirearmCommand command = new(logger, display, writer);

            int result = await command.AddFirearm(firearmName, new MlrbId(Guid.CreateVersion7()),
                FirearmType.Rifle, TestContext.Current.CancellationToken);

            Assert.Equal(ReturnCodes.FIREARM_ADD_FAILURE, result);
            display.Received(1).PrintFailure(Arg.Is<string>(message =>
                message.Contains("A firearm name is required.")));
        }
    }
}