using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using FluentResults;
using Microsoft.Extensions.DependencyInjection;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.RangeSessions;
using MyLittleRangeBook.Recipes;
using SharedControls.Services;

namespace MyLittleRangeBook.GUI
{
    public sealed class AddPredictedVelocityViewModel : RecipeFormViewModel
    {
        readonly RecipeMeasurementInput<LengthUnit>   _barrelLength = new("Barrel length", "barrel length", true);
        readonly int                                  _revisionNumber;
        readonly RecipeTextInput                      _source;
        readonly RecipeMeasurementInput<VelocityUnit> _velocity = new("Velocity", "velocity", true);

        public AddPredictedVelocityViewModel(RecipeWithCartridge                      item,
                                             int                                      revisionNumber,
                                             RecipeSuggestions                        suggestions,
                                             IServiceScopeFactory                     scopes,
                                             Func<IDialogParticipant, IDialogService> dialogServiceFactory)
            : base(item, scopes, dialogServiceFactory)
        {
            _revisionNumber = revisionNumber;
            _source         = new("Source", "source") { Suggestions = suggestions.VelocitySources };
            Groups          = [new RecipeInputGroup("Predicted velocity", [_velocity, _source, _barrelLength])];
            Start();
        }

        public override string Title => "Add predicted velocity";

        public override string Explanation =>
            $"This is for revision {_revisionNumber}. The source is what calculated the velocity, such as QuickLOAD.";

        public override string CommentLabel => "Note (optional)";

        protected override void Fill()
        {
            _velocity.Fill(null);
            _source.Text = null;
            _barrelLength.Fill(null);
        }

        protected override async Task<Result<MlrbId>> SaveAsync(IRecipeEventWriter writer)
        {
            List<string> errors = [];
            PredictedVelocity velocity = new(_velocity.ReadRequired(errors), _source.Entry,
                                             _barrelLength.ReadRequired(errors)) { Note = Comment };
            errors.AddRange(RecipeValidator.Validate(velocity).Errors.Select(error => error.Message));
            return errors.Count > 0
                ? Result.Fail<MlrbId>(errors)
                : RequireChange(await writer.AddPredictedVelocityAsync(Recipe.Id, Recipe.Version, velocity,
                                                                       _revisionNumber));
        }
    }

    public sealed class AddActualVelocityViewModel : RecipeFormViewModel
    {
        static readonly RecipeChoice NoRangeSession = new("None", null);

        readonly RecipeMeasurementInput<AltitudeUnit>    _altitude          = new("Altitude", "altitude");
        readonly RecipeMeasurementInput<VelocityUnit>    _average           = new("Average", "velocity", true);
        readonly RecipeMeasurementInput<LengthUnit>      _barrelLength      = new("Barrel length", "barrel length");
        readonly RecipeDateInput                         _date              = new("Date", "date");
        readonly RecipeTextInput                         _extremeSpread     = new("Extreme spread", "extreme spread", false);
        readonly RecipeChoiceInput                       _firearm           = new("Firearm", "firearm");
        readonly RecipeTextInput                         _humidity          = new("Humidity (%)", "humidity", false);
        readonly RecipeChoiceInput                       _rangeSession      = new("Range session", "range session");
        readonly int                                     _revisionNumber;
        readonly RecipeTextInput                         _shotCount         = new("Shots", "shot count", false);
        readonly RecipeTextInput                         _standardDeviation = new("Std. deviation", "standard deviation", false);
        readonly RecipeMeasurementInput<TemperatureUnit> _temperature       = new("Temperature", "temperature");

        IReadOnlyList<FirearmChoice> _choices;

        // The date to go back to when a range session no longer decides it.
        DateTime? _ownDate;

        /// <param name="choices">The firearms to choose from, linked ones first.</param>
        public AddActualVelocityViewModel(RecipeWithCartridge                      item,
                                          int                                      revisionNumber,
                                          IReadOnlyList<FirearmChoice>             choices,
                                          IServiceScopeFactory                     scopes,
                                          Func<IDialogParticipant, IDialogService> dialogServiceFactory)
            : base(item, scopes, dialogServiceFactory)
        {
            _revisionNumber = revisionNumber;
            _choices        = choices;
            Groups =
            [
                new RecipeInputGroup("Shot with", [_firearm, _rangeSession, _date, _barrelLength]),
                new RecipeInputGroup("Velocity", [_average, _standardDeviation, _extremeSpread, _shotCount]),
                new RecipeInputGroup("Conditions", [_altitude, _temperature, _humidity])
            ];
            _firearm.PropertyChanged      += OnFirearmChanged;
            _rangeSession.PropertyChanged += OnRangeSessionChanged;
            Start();
        }

        public override string Title => "Add actual velocity";

        public override string Explanation =>
            $"This is for revision {_revisionNumber}. If the firearm isn't linked to the recipe yet, saving also links " +
            "it. The standard deviation and extreme spread are in the same unit as the average.";

        public override string CommentLabel => "Note (optional)";

        FirearmChoice? Firearm => _firearm.Selected?.Value as FirearmChoice;

        SimpleRangeSession? RangeSession => _rangeSession.Selected?.Value as SimpleRangeSession;

        protected override void Fill()
        {
            _firearm.Fill(_choices.Select(choice => new RecipeChoice(RecipeText.Describe(choice), choice)).ToArray());
            FillRangeSessions();
            _date.Date = DateTime.Today;
            _barrelLength.Fill(null);
            _average.Fill(null);
            _standardDeviation.Text = null;
            _extremeSpread.Text     = null;
            _shotCount.Text         = null;
            _altitude.Fill(null);
            _temperature.Fill(null);
            _humidity.Text = null;
        }

        protected override async Task<Result> ReloadAsync(IRecipeReader reader, Recipe recipe)
        {
            Result<IReadOnlyList<FirearmChoice>> choices = await reader.FindFirearmChoicesAsync(recipe);
            if (choices.IsSuccess)
            {
                _choices = choices.Value;
            }

            return choices.ToResult();
        }

        protected override async Task<Result<MlrbId>> SaveAsync(IRecipeEventWriter writer)
        {
            List<string> errors = [];
            if (Firearm is null)
            {
                errors.Add("A firearm is required.");
            }

            if (_date.Date is null)
            {
                errors.Add("A date is required.");
            }

            ActualVelocity velocity = new(_average.ReadRequired(errors), Firearm?.Firearm.Id ?? Guid.Empty)
            {
                ShotDate          = _date.Date is { } date ? DateOnly.FromDateTime(date) : null,
                ShotCount         = _shotCount.ReadInteger(errors),
                StandardDeviation = _standardDeviation.ReadNumber(errors),
                ExtremeSpread     = _extremeSpread.ReadNumber(errors),
                BarrelLength      = _barrelLength.Read(errors),
                Altitude          = _altitude.Read(errors),
                Temperature       = _temperature.Read(errors),
                Humidity          = _humidity.ReadNumber(errors),
                RangeSessionId    = RangeSession?.Id,
                Note              = Comment
            };
            errors.AddRange(RecipeValidator.Validate(velocity, DateOnly.FromDateTime(DateTime.Now))
                                           .Errors.Select(error => error.Message));
            return errors.Count > 0
                ? Result.Fail<MlrbId>(errors)
                : RequireChange(await writer.AddActualVelocityAsync(Recipe.Id, Recipe.Version, velocity, _revisionNumber));
        }

        void OnFirearmChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(RecipeChoiceInput.Selected))
            {
                FillRangeSessions();
            }
        }

        /// <summary>
        ///     Offers only the range sessions of the chosen firearm.
        /// </summary>
        void FillRangeSessions()
        {
            _rangeSession.Fill(
            [
                NoRangeSession,
                .. (Firearm?.RangeSessions ?? []).Select(
                    rangeSession => new RecipeChoice(RecipeText.Describe(rangeSession), rangeSession))
            ], NoRangeSession);
        }

        /// <summary>
        ///     Takes the date from the range session, and locks it.
        /// </summary>
        void OnRangeSessionChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(RecipeChoiceInput.Selected))
            {
                return;
            }

            if (RangeSession is { } rangeSession)
            {
                if (_date.IsEditable)
                {
                    _ownDate = _date.Date;
                }

                // Lock it first: a date box that loses the focus reads its text again, and would undo the new date.
                _date.IsEditable = false;
                _date.Date       = rangeSession.EventDate.Date;
            }
            else if (!_date.IsEditable)
            {
                _date.Date       = _ownDate;
                _date.IsEditable = true;
            }
        }
    }
}
