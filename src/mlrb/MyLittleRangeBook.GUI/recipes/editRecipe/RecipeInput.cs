using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.GUI
{
    /// <param name="Title">What the inputs describe, such as the powder.</param>
    public sealed record RecipeInputGroup(string Title, IReadOnlyList<RecipeInput> Inputs);

    /// <summary>
    ///     One labeled value in a recipe form.
    /// </summary>
    /// <param name="label">The label beside the input, which can rely on the title of its group.</param>
    /// <param name="name">What the value is called on its own, such as in an error.</param>
    public abstract partial class RecipeInput(string label, string name, bool isRequired) : ObservableObject
    {
        public string Label => label;
        public string Name => name;
        public string Placeholder => isRequired ? string.Empty : "Optional";

        /// <summary>
        ///     False if the value is shown but can't be changed.
        /// </summary>
        public bool IsEditable { get; init; } = true;

        /// <summary>
        ///     The text that was entered, valid or not.
        /// </summary>
        [ObservableProperty]
        public partial string? Text { get; set; }

        /// <summary>
        ///     Everything that was entered, to compare with what the form started with.
        /// </summary>
        public virtual string Entry => Text ?? string.Empty;
    }

    public sealed partial class RecipeTextInput(string label, string name, bool isRequired = true)
        : RecipeInput(label, name, isRequired)
    {
        /// <summary>
        ///     Values to choose from. Any other text is accepted too.
        /// </summary>
        [ObservableProperty]
        public partial IReadOnlyList<string> Suggestions { get; set; } = [];

        /// <summary>
        ///     Reads the text as a whole number, or adds an error if it isn't one.
        /// </summary>
        public int? ReadInteger(List<string> errors)
        {
            if (string.IsNullOrWhiteSpace(Text))
            {
                return null;
            }

            if (int.TryParse(Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
            {
                return value;
            }

            errors.Add($"The {Name} must be a whole number.");
            return null;
        }
    }

    public abstract partial class RecipeMeasurementInput(
        string                label,
        string                name,
        bool                  isRequired,
        IReadOnlyList<string> units) : RecipeInput(label, name, isRequired)
    {
        public IReadOnlyList<string> Units => units;

        /// <summary>
        ///     The symbol of the unit that the value is in. Changing it doesn't convert the value.
        /// </summary>
        [ObservableProperty]
        public partial string Unit { get; set; } = units[0];

        public override string Entry => $"{Text} {Unit}";
    }

    /// <summary>
    ///     A measurement in a unit that the user chooses. The first unit is the default.
    /// </summary>
    public sealed class RecipeMeasurementInput<TUnit>(string label, string name, bool isRequired = false)
        : RecipeMeasurementInput(label, name, isRequired, Enum.GetValues<TUnit>().Select(MeasurementUnits.Symbol).ToArray())
        where TUnit : struct, Enum
    {
        // No thousands separators, because "2,260" could then be read as 2260.
        const NumberStyles Styles =
            NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign | NumberStyles.AllowLeadingWhite |
            NumberStyles.AllowTrailingWhite;

        public void Fill(Measurement<TUnit>? measurement)
        {
            Text = measurement?.Value.ToString(CultureInfo.InvariantCulture);
            Unit = MeasurementUnits.Symbol(measurement?.Unit ?? default);
        }

        /// <summary>
        ///     Reads the measurement, or adds an error if the text isn't a number.
        /// </summary>
        public Measurement<TUnit>? Read(List<string> errors)
        {
            if (string.IsNullOrWhiteSpace(Text))
            {
                return null;
            }

            if (decimal.TryParse(Text, Styles, CultureInfo.InvariantCulture, out decimal value) ||
                decimal.TryParse(Text, Styles, CultureInfo.CurrentCulture, out value))
            {
                return new Measurement<TUnit>(value, Enum.GetValues<TUnit>()[Units.ToList().IndexOf(Unit)]);
            }

            errors.Add($"The {Name} must be a number.");
            return null;
        }

        /// <summary>
        ///     Like <see cref="Read" />, but a missing value becomes zero, which a recipe refuses. Text that isn't a
        ///     number becomes a valid value, so that it isn't reported twice.
        /// </summary>
        public Measurement<TUnit> ReadRequired(List<string> errors) =>
            Read(errors) ?? new Measurement<TUnit>(string.IsNullOrWhiteSpace(Text) ? 0 : 1, default);
    }
}
