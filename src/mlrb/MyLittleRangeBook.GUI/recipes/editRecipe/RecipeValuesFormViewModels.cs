using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using FluentResults;
using Microsoft.Extensions.DependencyInjection;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.Recipes;
using SharedControls.Services;

namespace MyLittleRangeBook.GUI
{
    /// <summary>
    ///     A form with every value of a recipe.
    /// </summary>
    public abstract class RecipeValuesFormViewModel : RecipeFormViewModel
    {
        readonly RecipeTextInput                          _caseMake;
        readonly RecipeMeasurementInput<CaseCapacityUnit> _caseCapacity     = new("Capacity", "case capacity");
        readonly RecipeMeasurementInput<LengthUnit>       _caseLength       = new("Length", "case length");
        readonly RecipeMeasurementInput<LengthUnit>       _cbto             = new("CBTO", "CBTO");
        readonly RecipeMeasurementInput<WeightUnit>       _chargeWeight     = new("Charge weight", "charge weight", true);
        readonly RecipeMeasurementInput<LengthUnit>       _coal             = new("COAL", "COAL");
        readonly RecipeTextInput                          _headstamp        = new("Headstamp", "headstamp", false);
        readonly RecipeTextInput                          _powderMake;
        readonly RecipeTextInput                          _powderType;
        readonly RecipeTextInput                          _primerMake;
        readonly RecipeTextInput                          _primerType;
        readonly RecipeMeasurementInput<LengthUnit>       _projectileLength = new("Length", "projectile length");
        readonly RecipeTextInput                          _projectileMake;
        readonly RecipeTextInput                          _projectileModel;
        readonly RecipeMeasurementInput<WeightUnit>       _projectileWeight;
        readonly RecipeTextInput                          _uniqueTek        = new("UniqueTek", "UniqueTek setting", false);

        protected RecipeValuesFormViewModel(RecipeWithCartridge?                     item,
                                            RecipeSuggestions                        suggestions,
                                            IServiceScopeFactory                     scopes,
                                            Func<IDialogParticipant, IDialogService> dialogServiceFactory,
                                            bool                                     hasName,
                                            bool                                     canChangeProducts = true)
            : base(item, scopes, dialogServiceFactory)
        {
            _projectileMake   = Product("Make", "projectile make");
            _projectileModel  = Product("Model", "projectile model");
            _projectileWeight = new("Weight", "projectile weight", true) { IsEditable = canChangeProducts };
            _powderMake       = Product("Make", "powder make");
            _powderType       = Product("Type", "powder type");
            _primerMake       = Product("Make", "primer make");
            _primerType       = Product("Type", "primer type");
            _caseMake         = new("Make", "case make", false) { Suggestions = suggestions.CaseMakes };

            _projectileMake.Suggestions = suggestions.ProjectileMakes;
            _powderMake.Suggestions     = suggestions.PowderMakes;
            _primerMake.Suggestions     = suggestions.PrimerMakes;
            SuggestForMake(_projectileMake, _projectileModel, suggestions.ProjectileModels);
            SuggestForMake(_powderMake, _powderType, suggestions.PowderTypes);
            SuggestForMake(_primerMake, _primerType, suggestions.PrimerTypes);

            RecipeInputGroup[] values =
            [
                new("Projectile", [_projectileMake, _projectileModel, _projectileWeight, _projectileLength]),
                new("Powder", [_powderMake, _powderType, _chargeWeight, _uniqueTek]),
                new("Primer", [_primerMake, _primerType]),
                new("Loaded round", [_coal, _cbto]),
                new("Case", [_caseMake, _headstamp, _caseCapacity, _caseLength])
            ];
            Groups = hasName ? [new RecipeInputGroup("Recipe", [NameInput]), .. values] : values;

            RecipeTextInput Product(string label, string name) => new(label, name) { IsEditable = canChangeProducts };
        }

        protected RecipeTextInput NameInput { get; } = new("Name", "recipe name");

        protected abstract Task<Result<MlrbId>> SaveAsync(IRecipeEventWriter writer, RecipeValues values);

        /// <summary>
        ///     Checks everything that can be checked before saving, so that all the reasons are shown together.
        /// </summary>
        protected abstract Result Validate(RecipeValues values);

        protected sealed override async Task<Result<MlrbId>> SaveAsync(IRecipeEventWriter writer)
        {
            List<string> errors = [];
            RecipeValues values = ReadValues(errors).Normalize();
            errors.AddRange(Validate(values).Errors.Select(error => error.Message));
            return errors.Count > 0 ? Result.Fail<MlrbId>(errors) : await SaveAsync(writer, values);
        }

        protected void Fill(RecipeValues values)
        {
            RecipeComponents components = values.Components;
            RecipeDetails    details    = values.Details;
            _projectileMake.Text  = components.Projectile.Make;
            _projectileModel.Text = components.Projectile.Model;
            _projectileWeight.Fill(components.Projectile.Weight);
            _projectileLength.Fill(details.ProjectileLength);
            _powderMake.Text = components.Powder.Make;
            _powderType.Text = components.Powder.Type;
            _chargeWeight.Fill(details.ChargeWeight);
            _uniqueTek.Text  = details.UniqueTekSetting?.ToString(CultureInfo.InvariantCulture);
            _primerMake.Text = components.Primer.Make;
            _primerType.Text = components.Primer.Type;
            _coal.Fill(details.Coal);
            _cbto.Fill(details.Cbto);
            _caseMake.Text  = details.CaseMake;
            _headstamp.Text = details.Headstamp;
            _caseCapacity.Fill(details.CaseCapacity);
            _caseLength.Fill(details.CaseLength);
        }

        RecipeValues ReadValues(List<string> errors) => new(
            new RecipeComponents(
                new ProjectileProduct(_projectileMake.Entry, _projectileModel.Entry, _projectileWeight.ReadRequired(errors)),
                new PowderProduct(_powderMake.Entry, _powderType.Entry),
                new PrimerProduct(_primerMake.Entry, _primerType.Entry)),
            new RecipeDetails(_chargeWeight.ReadRequired(errors))
            {
                UniqueTekSetting = _uniqueTek.ReadInteger(errors),
                Coal             = _coal.Read(errors),
                Cbto             = _cbto.Read(errors),
                ProjectileLength = _projectileLength.Read(errors),
                CaseMake         = _caseMake.Text,
                Headstamp        = _headstamp.Text,
                CaseCapacity     = _caseCapacity.Read(errors),
                CaseLength       = _caseLength.Read(errors)
            });

        /// <summary>
        ///     Suggests only products of the make that is entered.
        /// </summary>
        static void SuggestForMake(RecipeTextInput                      make,
                                   RecipeTextInput                      product,
                                   Func<string?, IReadOnlyList<string>> suggest)
        {
            product.Suggestions = suggest(make.Text);
            make.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(RecipeInput.Text))
                {
                    product.Suggestions = suggest(make.Text);
                }
            };
        }
    }

    public sealed class NewRecipeViewModel : RecipeValuesFormViewModel
    {
        /// <param name="cartridgeId">The cartridge to start with, or null to let the user pick one.</param>
        public NewRecipeViewModel(IEnumerable<CartridgeCatalogItem>        cartridges,
                                  MlrbId?                                  cartridgeId,
                                  RecipeSuggestions                        suggestions,
                                  IServiceScopeFactory                     scopes,
                                  Func<IDialogParticipant, IDialogService> dialogServiceFactory)
            : base(null, suggestions, scopes, dialogServiceFactory, true)
        {
            Cartridge = new RecipeCartridgePicker(cartridges, cartridgeId);
            Start();
        }

        public override string Title => "New recipe";
        public override RecipeCartridgePicker Cartridge { get; }
        public override string CommentLabel => "Note (optional)";

        protected override void Fill()
        {
        }

        protected override Result Validate(RecipeValues values) =>
            string.IsNullOrWhiteSpace(Cartridge.Text) || Cartridge.Find() is not null
                ? RecipeValidator.ValidateNew(NameInput.Text, CartridgeId, values)
                : Result.Merge(RecipeValidator.ValidateName(NameInput.Text),
                               Result.Fail($"'{Cartridge.Text.Trim()}' is not the name of exactly one cartridge. Pick " +
                                           "one from the list."),
                               RecipeValidator.Validate(values));

        MlrbId CartridgeId => Cartridge.Find()?.Id ?? MlrbId.Empty;

        protected override Task<Result<MlrbId>> SaveAsync(IRecipeEventWriter writer, RecipeValues values) =>
            writer.CreateAsync(NameInput.Text, CartridgeId, values, Comment);
    }

    public sealed class ReviseRecipeViewModel : RecipeValuesFormViewModel
    {
        public ReviseRecipeViewModel(RecipeWithCartridge                      item,
                                     RecipeSuggestions                        suggestions,
                                     IServiceScopeFactory                     scopes,
                                     Func<IDialogParticipant, IDialogService> dialogServiceFactory)
            : base(item, suggestions, scopes, dialogServiceFactory, false, false)
        {
            Start();
        }

        public override string Title => "Revise recipe";

        public override string Explanation =>
            $"This adds revision {Recipe.CurrentRevision.Number + 1}. To use a different projectile, powder or primer, " +
            "create a variant instead.";

        public override string CommentLabel => "Reason (optional)";

        protected override void Fill() => Fill(Recipe.CurrentRevision.Values);

        protected override Result Validate(RecipeValues values) =>
            RecipeValidator.ValidateRevision(Recipe.CurrentRevision.Values, values);

        protected override async Task<Result<MlrbId>> SaveAsync(IRecipeEventWriter writer, RecipeValues values) =>
            RequireChange(await writer.ReviseAsync(Recipe.Id, Recipe.Version, values, Comment));
    }

    public sealed class CorrectRecipeViewModel : RecipeValuesFormViewModel
    {
        public CorrectRecipeViewModel(RecipeWithCartridge                      item,
                                      RecipeSuggestions                        suggestions,
                                      IServiceScopeFactory                     scopes,
                                      Func<IDialogParticipant, IDialogService> dialogServiceFactory)
            : base(item, suggestions, scopes, dialogServiceFactory, false)
        {
            Start();
        }

        public override string Title => "Correct recipe";

        public override string Explanation =>
            $"This replaces the values of revision {Recipe.CurrentRevision.Number}. Use it to fix values that were " +
            "recorded wrongly. If the load itself changed, revise the recipe instead.";

        protected override void Fill() => Fill(Recipe.CurrentRevision.Values);

        protected override Result Validate(RecipeValues values) => RecipeValidator.Validate(values);

        protected override async Task<Result<MlrbId>> SaveAsync(IRecipeEventWriter writer, RecipeValues values) =>
            RequireChange(await writer.CorrectAsync(Recipe.Id, Recipe.Version, values));
    }

    public sealed class RecipeVariantViewModel : RecipeValuesFormViewModel
    {
        readonly int _revisionNumber;

        /// <param name="revisionNumber">The revision to copy the values from.</param>
        public RecipeVariantViewModel(RecipeWithCartridge                      item,
                                      int                                      revisionNumber,
                                      RecipeSuggestions                        suggestions,
                                      IServiceScopeFactory                     scopes,
                                      Func<IDialogParticipant, IDialogService> dialogServiceFactory)
            : base(item, suggestions, scopes, dialogServiceFactory, true)
        {
            _revisionNumber = revisionNumber;
            Start();
        }

        public override string Title => "Create variant";

        public override string Explanation =>
            $"This adds a new recipe, with values copied from revision {_revisionNumber}. Change the projectile, powder " +
            "or primer, then recheck the charge weight, COAL and CBTO: the copied values may be unsafe with a " +
            "different component.";

        public override string CommentLabel => "Note (optional)";

        protected override void Fill()
        {
            NameInput.Text = null;
            Fill(ParentRevision.Values);
        }

        RecipeRevision ParentRevision => Recipe.Revisions.Single(revision => revision.Number == _revisionNumber);

        protected override Result Validate(RecipeValues values) =>
            Result.Merge(RecipeValidator.ValidateName(NameInput.Text),
                         RecipeValidator.ValidateVariantProducts(Recipe, ParentRevision, values.Components),
                         RecipeValidator.Validate(values));

        protected override Task<Result<MlrbId>> SaveAsync(IRecipeEventWriter writer, RecipeValues values) =>
            writer.CreateVariantAsync(Recipe.Id, Recipe.Version, _revisionNumber, NameInput.Text, values, Comment);
    }
}
