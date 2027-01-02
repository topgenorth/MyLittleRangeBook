using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentResults;
using Microsoft.Extensions.DependencyInjection;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.Recipes;
using SharedControls.Services;

namespace MyLittleRangeBook.GUI
{
    public sealed class LinkFirearmViewModel : RecipeFormViewModel
    {
        readonly RecipeChoiceInput   _firearm = new("Name", "firearm");
        IReadOnlyList<FirearmChoice> _choices;

        /// <param name="choices">The firearms of the recipe. Linked ones are not offered.</param>
        public LinkFirearmViewModel(RecipeWithCartridge                      item,
                                    IReadOnlyList<FirearmChoice>             choices,
                                    IServiceScopeFactory                     scopes,
                                    Func<IDialogParticipant, IDialogService> dialogServiceFactory)
            : base(item, scopes, dialogServiceFactory)
        {
            _choices = choices;
            Groups   = [new RecipeInputGroup("Firearm", [_firearm])];
            Start();
        }

        public override string Title => "Link firearm";

        public override string Explanation =>
            "This records that the recipe is used in a firearm. Only firearms with exactly the same cartridge are listed.";

        protected override void Fill() => _firearm.Fill(
            _choices.Where(choice => choice.Link is null)
                    .Select(choice => new RecipeChoice(RecipeText.NameAndStatus(choice.Firearm), choice.Firearm))
                    .ToArray());

        protected override async Task<Result> ReloadAsync(IRecipeReader reader, Recipe recipe)
        {
            Result<IReadOnlyList<FirearmChoice>> choices = await reader.FindFirearmChoicesAsync(recipe);
            if (choices.IsSuccess)
            {
                _choices = choices.Value;
            }

            return choices.ToResult();
        }

        protected override async Task<Result<MlrbId>> SaveAsync(IRecipeEventWriter writer) =>
            _firearm.Selected?.Value is Firearm firearm
                ? RequireChange(await writer.LinkFirearmAsync(Recipe.Id, Recipe.Version, firearm.Id))
                : Result.Fail<MlrbId>("A firearm is required.");
    }
}
