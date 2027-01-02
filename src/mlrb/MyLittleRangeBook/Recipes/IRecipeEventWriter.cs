using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Recipes
{
    /// <summary>
    ///     Creates and changes recipes.
    /// </summary>
    /// <remarks>
    ///     Every change takes the <see cref="Recipe.Version" /> that the caller read, and is refused with a
    ///     <see cref="StaleRecipeError" /> if the recipe has changed since. A change that would alter nothing succeeds without recording anything.
    /// </remarks>
    public interface IRecipeEventWriter
    {
        Task<Result<MlrbId>> CreateAsync(string?           name,
                                         MlrbId            cartridgeId,
                                         RecipeValues      values,
                                         string?           note              = null,
                                         CancellationToken cancellationToken = default);

        /// <summary>
        ///     Create a recipe together with the file that it was read from and a predicted velocity, which both belong
        ///     to revision 1. Everything is saved, or nothing is.
        /// </summary>
        /// <param name="velocity">The velocity, or null for none. If there is a file, it is recorded as the source.</param>
        /// <param name="file">The file to attach, or null for none.</param>
        Task<Result<MlrbId>> CreateAsync(string?              name,
                                         MlrbId               cartridgeId,
                                         RecipeValues         values,
                                         string?              note,
                                         PredictedVelocity?   velocity,
                                         NewRecipeAttachment? file,
                                         CancellationToken    cancellationToken = default);

        /// <summary>
        ///     Create a recipe from a revision of another one, for the same cartridge. Refused unless a component product
        ///     differs from that revision. The parent can be archived, and is not changed.
        /// </summary>
        /// <param name="parentId">The recipe to create the variant from.</param>
        /// <param name="expectedParentVersion">The <see cref="Recipe.Version" /> of the parent that the caller read.</param>
        /// <param name="parentRevisionNumber">The revision that the values were copied from.</param>
        /// <param name="name">The name of the variant.</param>
        /// <param name="values">All the values of the variant, including the copied ones.</param>
        /// <param name="note">A note about the variant. The parent's notes are not copied.</param>
        /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
        Task<Result<MlrbId>> CreateVariantAsync(MlrbId            parentId,
                                                int               expectedParentVersion,
                                                int               parentRevisionNumber,
                                                string?           name,
                                                RecipeValues      values,
                                                string?           note              = null,
                                                CancellationToken cancellationToken = default);

        /// <summary>
        ///     Record a change to the load as a new revision. Refused if a component product differs, because that makes
        ///     a variant.
        /// </summary>
        Task<Result<RecipeChange>> ReviseAsync(MlrbId            recipeId,
                                               int               expectedVersion,
                                               RecipeValues      values,
                                               string?           reason            = null,
                                               CancellationToken cancellationToken = default);

        /// <summary>
        ///     Record a new revision together with its predicted velocity. Refused if there is a velocity but the load is
        ///     unchanged, because there is no new revision for it.
        /// </summary>
        /// <param name="velocity">The velocity, or null for none.</param>
        Task<Result<RecipeChange>> ReviseAsync(MlrbId             recipeId,
                                               int                expectedVersion,
                                               RecipeValues       values,
                                               string?            reason,
                                               PredictedVelocity? velocity,
                                               CancellationToken  cancellationToken = default);

        /// <summary>
        ///     Fix values that were recorded wrongly in the current revision.
        /// </summary>
        Task<Result<RecipeChange>> CorrectAsync(MlrbId            recipeId,
                                                int               expectedVersion,
                                                RecipeValues      values,
                                                CancellationToken cancellationToken = default);

        Task<Result<RecipeChange>> RenameAsync(MlrbId            recipeId,
                                               int               expectedVersion,
                                               string?           name,
                                               CancellationToken cancellationToken = default);

        Task<Result<RecipeChange>> AddNoteAsync(MlrbId            recipeId,
                                                int               expectedVersion,
                                                string?           text,
                                                CancellationToken cancellationToken = default);

        /// <summary>
        ///     Record that a recipe is used in a firearm, active or not. Refused unless the firearm is chambered in
        ///     exactly the same catalog cartridge.
        /// </summary>
        Task<Result<RecipeChange>> LinkFirearmAsync(MlrbId            recipeId,
                                                    int               expectedVersion,
                                                    Guid              firearmId,
                                                    CancellationToken cancellationToken = default);

        Task<Result<RecipeChange>> UnlinkFirearmAsync(MlrbId            recipeId,
                                                      int               expectedVersion,
                                                      Guid              firearmId,
                                                      CancellationToken cancellationToken = default);

        /// <summary>
        ///     Record a velocity that reloading software calculated.
        /// </summary>
        /// <param name="revisionNumber">The revision it belongs to, or null for the current one.</param>
        Task<Result<RecipeChange>> AddPredictedVelocityAsync(MlrbId            recipeId,
                                                             int               expectedVersion,
                                                             PredictedVelocity velocity,
                                                             int?              revisionNumber    = null,
                                                             CancellationToken cancellationToken = default);

        /// <summary>
        ///     Record a velocity that was measured at the range. This also links the firearm if it isn't linked yet,
        ///     under the same rule as <see cref="LinkFirearmAsync" />. A range session must be for the same firearm.
        /// </summary>
        /// <param name="revisionNumber">The revision it belongs to, or null for the current one.</param>
        Task<Result<RecipeChange>> AddActualVelocityAsync(MlrbId            recipeId,
                                                          int               expectedVersion,
                                                          ActualVelocity    velocity,
                                                          int?              revisionNumber    = null,
                                                          CancellationToken cancellationToken = default);

        /// <summary>
        ///     Remove a predicted or actual velocity. Refused if the recipe has no velocity with that number.
        /// </summary>
        Task<Result<RecipeChange>> RemoveVelocityAsync(MlrbId            recipeId,
                                                       int               expectedVersion,
                                                       int               velocityNumber,
                                                       CancellationToken cancellationToken = default);

        /// <summary>
        ///     Attach files to any revision, or to the whole recipe. If one of them is refused, such as when the same
        ///     contents are already attached there, then none is attached.
        /// </summary>
        /// <param name="revisionNumber">The revision it belongs to, or null for the whole recipe.</param>
        Task<Result<RecipeChange>> AddAttachmentsAsync(MlrbId                             recipeId,
                                                       int                                expectedVersion,
                                                       IReadOnlyList<NewRecipeAttachment> attachments,
                                                       int?                               revisionNumber,
                                                       CancellationToken                  cancellationToken = default);

        /// <summary>
        ///     Remove an attachment from the recipe. Its stored file is kept. Refused if the recipe has no attachment
        ///     with that number.
        /// </summary>
        Task<Result<RecipeChange>> RemoveAttachmentAsync(MlrbId            recipeId,
                                                         int               expectedVersion,
                                                         int               attachmentNumber,
                                                         CancellationToken cancellationToken = default);

        /// <summary>
        ///     Take a recipe out of use. It refuses every other change until it is restored.
        /// </summary>
        Task<Result<RecipeChange>> ArchiveAsync(MlrbId            recipeId,
                                                int               expectedVersion,
                                                CancellationToken cancellationToken = default);

        Task<Result<RecipeChange>> RestoreAsync(MlrbId            recipeId,
                                                int               expectedVersion,
                                                CancellationToken cancellationToken = default);
    }

    /// <param name="Changed">False if there was nothing to record.</param>
    /// <param name="RevisionNumber">The current revision after the change.</param>
    public sealed record RecipeChange(bool Changed, int RevisionNumber);

    /// <summary>
    ///     Nothing was saved, because the recipe is no longer the version that the caller read.
    /// </summary>
    public sealed class StaleRecipeError() : Error(
        "The recipe was changed after you opened it, so nothing was saved. Open it again and repeat your change.");
}
