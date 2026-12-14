using FluentResults;
using Fisher;
using MyLittleRangeBook;
using MyLittleRangeBook.Console;
using MyLittleRangeBook.RangeSessions;
using NSubstitute;

namespace MyLittleRangeBook.Tests.CLI.RangeSessions
{
    public sealed class AddNewSimpleRangeSessionCommandTests
    {
        [Fact]
        public async Task AddSimpleRangeSessionAsync_DefaultsRoundsToZero()
        {
            ICliDisplay display = Substitute.For<ICliDisplay>();
            ILogger logger = Substitute.For<ILogger>();
            IRangeSessionEventWriter writer = Substitute.For<IRangeSessionEventWriter>();
            writer.CreateAsync(Arg.Any<SimpleRangeSessionCreatedFromCli>(), Arg.Any<CancellationToken>())
                  .Returns(Task.FromResult(Result.Ok()));
            AddNewSimpleRangeSessionCommand command = new(display, logger, writer);
            DateOnly occurredOn = new(2026, 12, 13);

            int result = await command.AddSimpleRangeSessionAsync("  Test Rifle  ", eventDate: occurredOn);

            result.ShouldBe(ReturnCodes.SUCCESS);
            await writer.Received(1).CreateAsync(
                Arg.Is<SimpleRangeSessionCreatedFromCli>(rangeSession =>
                    rangeSession.FirearmName == "Test Rifle" &&
                    rangeSession.RoundsFired == 0 &&
                    rangeSession.EventDate == occurredOn),
                Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task AddSimpleRangeSessionAsync_RejectsMissingFirearmName()
        {
            ICliDisplay display = Substitute.For<ICliDisplay>();
            ILogger logger = Substitute.For<ILogger>();
            IRangeSessionEventWriter writer = Substitute.For<IRangeSessionEventWriter>();
            AddNewSimpleRangeSessionCommand command = new(display, logger, writer);

            int result = await command.AddSimpleRangeSessionAsync(" ");

            result.ShouldBe(ReturnCodes.FAILURE);
            await writer.DidNotReceive().CreateAsync(
                Arg.Any<SimpleRangeSessionCreatedFromCli>(),
                Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task AddSimpleRangeSessionAsync_PropagatesCancellation()
        {
            using CancellationTokenSource cancellationTokenSource = new();
            cancellationTokenSource.Cancel();
            CancellationToken cancellationToken = cancellationTokenSource.Token;
            ICliDisplay display = Substitute.For<ICliDisplay>();
            ILogger logger = Substitute.For<ILogger>();
            IRangeSessionEventWriter writer = Substitute.For<IRangeSessionEventWriter>();
            writer.CreateAsync(Arg.Any<SimpleRangeSessionCreatedFromCli>(), cancellationToken)
                  .Returns(Task.FromCanceled<Result>(cancellationToken));
            AddNewSimpleRangeSessionCommand command = new(display, logger, writer);

            await Should.ThrowAsync<OperationCanceledException>(() =>
                command.AddSimpleRangeSessionAsync("Test Rifle", cancellationToken: cancellationToken));
        }
    }
}
