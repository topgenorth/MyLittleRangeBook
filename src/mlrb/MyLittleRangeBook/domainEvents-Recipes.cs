using MyLittleRangeBook.Models;
using MyLittleRangeBook.Recipes;

namespace MyLittleRangeBook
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
    ///     A recipe was created from a revision of another recipe, with a different component product. This is the first
    ///     event of the new recipe, and its values are revision 1.
    /// </summary>
    /// <param name="Values">All the values of the variant, including those that were copied from the parent.</param>
    public readonly record struct RecipeVariantCreated(
        string         Name,
        MlrbId         CartridgeId,
        MlrbId         ParentRecipeId,
        int            ParentRevisionNumber,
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

    /// <summary>
    ///     The recipe is used in a firearm that was chambered in the same cartridge at the time. The link applies to the
    ///     whole recipe, not to one revision.
    /// </summary>
    public readonly record struct RecipeLinkedToFirearm(
        Guid           FirearmId,
        Guid           CorrelationId,
        Guid           CausationId,
        DateTimeOffset OccurredUtc);

    public readonly record struct RecipeUnlinkedFromFirearm(
        Guid           FirearmId,
        Guid           CorrelationId,
        Guid           CausationId,
        DateTimeOffset OccurredUtc);

    /// <summary>
    ///     A velocity that reloading software calculated was recorded for a revision, which doesn't have to be the
    ///     current one.
    /// </summary>
    public readonly record struct RecipePredictedVelocityAdded(
        int               RevisionNumber,
        PredictedVelocity Velocity,
        Guid              CorrelationId,
        Guid              CausationId,
        DateTimeOffset    OccurredUtc);

    /// <summary>
    ///     A velocity that was measured at the range was recorded for a revision, which doesn't have to be the current
    ///     one.
    /// </summary>
    public readonly record struct RecipeActualVelocityAdded(
        int            RevisionNumber,
        ActualVelocity Velocity,
        Guid           CorrelationId,
        Guid           CausationId,
        DateTimeOffset OccurredUtc);

    /// <param name="VelocityNumber">The number of the predicted or actual velocity, which is not used again.</param>
    public readonly record struct RecipeVelocityRemoved(
        int            VelocityNumber,
        Guid           CorrelationId,
        Guid           CausationId,
        DateTimeOffset OccurredUtc);

    /// <summary>
    ///     A file was attached. The event has its details, and the contents are stored apart, under
    ///     <paramref name="MediaAssetId" />.
    /// </summary>
    /// <param name="RevisionNumber">The revision it belongs to, or null if it belongs to the whole recipe.</param>
    /// <param name="ContentHash">The SHA-256 hash of the file, in uppercase hexadecimal.</param>
    public readonly record struct RecipeAttachmentAdded(
        int                  AttachmentNumber,
        int?                 RevisionNumber,
        RecipeAttachmentKind Kind,
        string               FileName,
        string               MediaType,
        long                 ByteLength,
        string               ContentHash,
        Guid                 MediaAssetId,
        string?              Note,
        Guid                 CorrelationId,
        Guid                 CausationId,
        DateTimeOffset       OccurredUtc);

    /// <summary>
    ///     An attachment was taken off the recipe. Its stored file is kept.
    /// </summary>
    /// <param name="AttachmentNumber">The number of the attachment, which is not used again.</param>
    public readonly record struct RecipeAttachmentRemoved(
        int            AttachmentNumber,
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
