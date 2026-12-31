using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Recipes
{
    /// <summary>
    ///     A recipe was created. Its values are revision 1.
    /// </summary>
    public readonly record struct RecipeCreated(
        string         Name,
        MlrbId         CartridgeId,
        RecipeValues   Values,
        Guid           CorrelationId,
        Guid           CausationId,
        DateTimeOffset OccurredUtc);

    /// <summary>
    ///     The load was changed, which adds a revision. The component products stay the same.
    /// </summary>
    /// <param name="Details">All the values that a revision can change, including those that stayed the same.</param>
    /// <param name="Reason">Why the load was changed, if the user said.</param>
    public readonly record struct RecipeRevised(
        RecipeDetails  Details,
        string?        Reason,
        Guid           CorrelationId,
        Guid           CausationId,
        DateTimeOffset OccurredUtc);

    /// <summary>
    ///     The current revision was recorded wrongly, and these are the right values. The load itself did not change, so
    ///     this does not add a revision.
    /// </summary>
    public readonly record struct RecipeCorrected(
        RecipeValues   Values,
        Guid           CorrelationId,
        Guid           CausationId,
        DateTimeOffset OccurredUtc);

    public readonly record struct RecipeRenamed(
        string         Name,
        Guid           CorrelationId,
        Guid           CausationId,
        DateTimeOffset OccurredUtc);

    public readonly record struct RecipeNoteAdded(
        string         Text,
        Guid           CorrelationId,
        Guid           CausationId,
        DateTimeOffset OccurredUtc);

    public readonly record struct RecipeArchived(
        Guid           CorrelationId,
        Guid           CausationId,
        DateTimeOffset OccurredUtc);

    public readonly record struct RecipeRestored(
        Guid           CorrelationId,
        Guid           CausationId,
        DateTimeOffset OccurredUtc);
}
