using Avalonia;
using Avalonia.Controls;

namespace MyLittleRangeBook.GUI
{
    // ReSharper disable once PartialTypeWithSinglePart
    public partial class RecipesView : UserControl
    {
        const double NarrowWidth = 700;

        public RecipesView()
        {
            InitializeComponent();
        }

        /// <summary>
        ///     Loads the recipes each time the screen is opened, because other screens can change what it shows.
        /// </summary>
        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            if (DataContext is RecipesViewModel viewModel && viewModel.RefreshCommand.CanExecute(null))
            {
                viewModel.RefreshCommand.Execute(null);
            }
        }

        protected override void OnSizeChanged(SizeChangedEventArgs e)
        {
            base.OnSizeChanged(e);
            if (DataContext is RecipesViewModel viewModel)
            {
                viewModel.IsNarrow = e.NewSize.Width < NarrowWidth;
            }
        }
    }
}
