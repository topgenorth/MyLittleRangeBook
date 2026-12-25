using FluentResults;
using Fisher;
using MyLittleRangeBook.Console;
using MyLittleRangeBook.Recipes;

namespace MyLittleRangeBook.Tests.CLI.Recipes
{
    public sealed class RecipeCartridgeCatalogLinkCommandTests
    {
        [Fact]
        public async Task Backfill_command_reports_link_and_review_counts()
        {
            ICliDisplay display = Substitute.For<ICliDisplay>();
            ILogger logger = Substitute.For<ILogger>();
            IDocumentSession session = Substitute.For<IDocumentSession>();
            IRecipeCartridgeCatalogLinker linker = Substitute.For<IRecipeCartridgeCatalogLinker>();
            linker.BackfillAsync(Arg.Any<CancellationToken>())
                  .Returns(Task.FromResult(Result.Ok(new RecipeCartridgeCatalogLinkResult(1, 2, 3, 4))));
            AddReloadingRecipeToFirearmCommand command = new(display, logger, session, linker);

            int result = await command.BackfillCartridgeCatalogIds(TestContext.Current.CancellationToken);

            result.ShouldBe(ReturnCodes.SUCCESS);
            display.Received(1).PrintSuccess(Arg.Is<string>(message =>
                message.Contains("Linked 1", StringComparison.Ordinal) &&
                message.Contains("ambiguous 3", StringComparison.Ordinal) &&
                message.Contains("unmatched 4", StringComparison.Ordinal)));
            await linker.Received(1).BackfillAsync(TestContext.Current.CancellationToken);
        }
    }
}