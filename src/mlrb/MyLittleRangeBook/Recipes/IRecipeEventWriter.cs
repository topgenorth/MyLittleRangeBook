using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Recipes
{
    /// <summary>
    ///     Creates and changes recipes.
    /// </summary>
    /// <remarks>
    ///     Every change takes the <see cref="Recipe.Version" /> that the caller read, and is refused if the recipe has
    ///     changed since. A change that would alter nothing succeeds without recording anything.
    /// </remarks>
    public interface IRecipeEventWriter
    {
        Task<Result<MlrbId>> CreateAsync(string?           name,
                                         MlrbId            cartridgeId,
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
}
