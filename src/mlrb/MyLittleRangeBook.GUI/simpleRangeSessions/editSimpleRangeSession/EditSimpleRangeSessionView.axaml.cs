using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using MyLittleRangeBook.GUI;

namespace MyLittleRangeBook.GUI
{
    // ReSharper disable once PartialTypeWithSinglePart
    public partial class EditSimpleRangeSessionView : UserControl
    {
        public EditSimpleRangeSessionView()
        {
            InitializeComponent();
        }

        async void Image_OnDoubleTapped(object? sender, TappedEventArgs e)
        {
            if (DataContext is not EditSimpleRangeSessionViewModel viewModel
                || e.Source is not Control { DataContext: SimpleRangeSessionImageViewModel image })
            {
                return;
            }

            Bitmap? bitmap = await viewModel.LoadImageForDisplayAsync(image);
            if (bitmap is null || TopLevel.GetTopLevel(this) is not Window owner)
            {
                bitmap?.Dispose();
                return;
            }

            Window imageWindow = new()
            {
                Title = image.OriginalFileName,
                Width = 900,
                Height = 700,
                Content = new Image { Source = bitmap, Stretch = Avalonia.Media.Stretch.Uniform }
            };
            await imageWindow.ShowDialog(owner);
            bitmap.Dispose();
        }

    }
}
