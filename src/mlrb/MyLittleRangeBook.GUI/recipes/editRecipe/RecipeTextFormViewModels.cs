using System.Threading.Tasks;
using FluentResults;
using Microsoft.Extensions.DependencyInjection;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.Recipes;
using SharedControls.Services;

namespace MyLittleRangeBook.GUI
{
    public sealed class RenameRecipeViewModel : RecipeFormViewModel
    {
        readonly RecipeTextInput _name = new("Name", "recipe name");

        public RenameRecipeViewModel(RecipeWithCartridge                      item,
                                     IServiceScopeFactory                     scopes,
                                     Func<IDialogParticipant, IDialogService> dialogServiceFactory)
            : base(item, scopes, dialogServiceFactory)
        {
            Groups = [new RecipeInputGroup("Recipe", [_name])];
            Start();
        }

        public override string Title => "Rename recipe";

        protected override void Fill() => _name.Text = Recipe.Name;

        protected override async Task<Result<MlrbId>> SaveAsync(IRecipeEventWriter writer) =>
            RequireChange(await writer.RenameAsync(Recipe.Id, Recipe.Version, _name.Text));
    }

    public sealed class AddRecipeNoteViewModel : RecipeFormViewModel
    {
        public AddRecipeNoteViewModel(RecipeWithCartridge                      item,
                                      IServiceScopeFactory                     scopes,
                                      Func<IDialogParticipant, IDialogService> dialogServiceFactory)
            : base(item, scopes, dialogServiceFactory)
        {
            Start();
        }

        public override string Title => "Add note";
        public override string CommentLabel => "Note";

        protected override void Fill()
        {
        }

        protected override async Task<Result<MlrbId>> SaveAsync(IRecipeEventWriter writer) =>
            RequireChange(await writer.AddNoteAsync(Recipe.Id, Recipe.Version, Comment));
    }
}
