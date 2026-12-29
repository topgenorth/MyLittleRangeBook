using FluentResults;
using MyLittleRangeBook.Console;
using MyLittleRangeBook.Firearms;

namespace MyLittleRangeBook.Tests.CLI.Firearms
{
    public sealed class ChangeFirearmStatusCommandsTests
    {
        readonly ICliDisplay         _display = Substitute.For<ICliDisplay>();
        readonly IFirearmEventWriter _writer  = Substitute.For<IFirearmEventWriter>();

        ChangeFirearmStatusCommands Commands => new(Substitute.For<ILogger>(), _display, _writer);

        [Fact]
        public async Task Deactivate_ForwardsTheNameAndNote()
        {
            _writer.DeactivateAsync("rifle", "Sold", Arg.Any<CancellationToken>()).Returns(Change(changed: true));

            int result = await Commands.Deactivate("rifle", "Sold", TestContext.Current.CancellationToken);

            result.ShouldBe(ReturnCodes.SUCCESS);
            _display.Received(1).PrintSuccess("Firearm 'Rifle' is now inactive.");
        }

        [Fact]
        public async Task Activate_ForwardsTheNameAndNote()
        {
            _writer.ActivateAsync("rifle", "Repaired", Arg.Any<CancellationToken>()).Returns(Change(changed: true));

            int result = await Commands.Activate("rifle", "Repaired", TestContext.Current.CancellationToken);

            result.ShouldBe(ReturnCodes.SUCCESS);
            _display.Received(1).PrintSuccess("Firearm 'Rifle' is now active.");
        }

        [Fact]
        public async Task Deactivate_WhenAlreadyInactive_SaysThatTheNoteWasNotSaved()
        {
            _writer.DeactivateAsync("rifle", "Sold", Arg.Any<CancellationToken>()).Returns(Change(changed: false));

            int result = await Commands.Deactivate("rifle", "Sold", TestContext.Current.CancellationToken);

            result.ShouldBe(ReturnCodes.SUCCESS);
            _display.Received(1).PrintSuccess(
                "Firearm 'Rifle' is already inactive. Nothing was changed. The note was not saved.");
        }

        [Fact]
        public async Task Deactivate_WhenTheWriterFails_ReturnsTheStatusFailureCode()
        {
            _writer.DeactivateAsync("rifle", null, Arg.Any<CancellationToken>())
                .Returns(Result.Fail<FirearmStatusChange>("Not found."));

            int result = await Commands.Deactivate("rifle", cancellationToken: TestContext.Current.CancellationToken);

            result.ShouldBe(ReturnCodes.FIREARM_STATUS_CHANGE_FAILURE);
            _display.Received(1).PrintFailure("Failed to deactivate firearm: Not found.");
        }

        static Result<FirearmStatusChange> Change(bool changed) =>
            Result.Ok(new FirearmStatusChange("Rifle", changed, DateTimeOffset.UtcNow));
    }
}
