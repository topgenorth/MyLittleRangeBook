using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using SharedControls.Controls;
using SharedControls.Services;
using Shouldly;

namespace MyLittleRangeBook.GUI.Tests
{
    public class UpdateFailureDialogTests
    {
        [AvaloniaFact]
        public void ShowUpdateFailureAsync_ShowsTheReasonWhenTheMainWindowOpens()
        {
            MainViewModel viewModel = new(null!, null!, null!, null!, participant => new DialogService(participant));
            Window window = new() { Content = new MainView(), DataContext = viewModel };
            // The theme supplies the layer that dialogs are shown in.
            window.Styles.Add(new FluentTheme());
            Task? dialog = null;
            window.Opened += (_, _) => dialog = viewModel.ShowUpdateFailureAsync("The file is locked.");

            window.Show();
            Dispatcher.UIThread.RunJobs();

            dialog.ShouldNotBeNull().IsFaulted.ShouldBeFalse(dialog.Exception?.ToString());
            OverlayDialog shown = OverlayLayer.GetOverlayLayer(window)!.Children
                                              .OfType<OverlayDialog>().ShouldHaveSingleItem();
            shown.Content.ShouldBeOfType<string>().ShouldContain("The file is locked.");
            window.Close();
        }
    }
}
