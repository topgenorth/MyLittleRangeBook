using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace MyLittleRangeBook.GUI
{
    // ReSharper disable once PartialTypeWithSinglePart
    public partial class RecipeFormView : UserControl
    {
        public RecipeFormView()
        {
            InitializeComponent();
        }

        public static AutoCompleteFilterPredicate<object?> CartridgeFilter { get; } = RecipeCartridgePicker.Matches;

        /// <summary>
        ///     Takes the keyboard from the button that opened the form, which would otherwise still have it.
        /// </summary>
        protected override void OnLoaded(RoutedEventArgs e)
        {
            base.OnLoaded(e);
            this.GetVisualDescendants().OfType<Control>()
                .FirstOrDefault(control => control is TextBox or ComboBox &&
                                           control is { IsEffectivelyEnabled: true, IsEffectivelyVisible: true })?.Focus();
        }
    }
}
