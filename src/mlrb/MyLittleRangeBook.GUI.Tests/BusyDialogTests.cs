using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using SharedControls.Controls;
using SharedControls.Services;

namespace MyLittleRangeBook.GUI.Tests
{
    public class BusyDialogTests
    {
        sealed class Participant : IDialogParticipant;

        [AvaloniaFact]
        public async Task Dialog_IsOpenWhileTheWorkRunsOffTheUiThread()
        {
            (Window window, OverlayLayer layer, DialogService dialogs) = ShowWindow();
            TaskCompletionSource<int> work = new(TaskCreationOptions.RunContinuationsAsynchronously);
            bool? ranOnUiThread = null;

            Task<int> busy = dialogs.RunWithBusyDialogAsync("Title", "Working", () =>
            {
                ranOnUiThread = Dispatcher.UIThread.CheckAccess();
                return work.Task;
            });

            OverlayDialog dialog = Assert.Single(layer.Children.OfType<OverlayDialog>());
            Assert.Empty(dialog.DialogCommands);
            work.SetResult(42);
            Assert.Equal(42, await busy);
            Assert.False(ranOnUiThread);
            Assert.Empty(layer.Children.OfType<OverlayDialog>());
            window.Close();
        }

        [AvaloniaFact]
        public async Task Dialog_StaysLongEnoughToBeSeenAndClosesWhenTheWorkThrows()
        {
            (Window window, OverlayLayer layer, DialogService dialogs) = ShowWindow();
            Stopwatch stopwatch = Stopwatch.StartNew();

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => dialogs.RunWithBusyDialogAsync<int>("Title", "Working",
                                                          () => throw new InvalidOperationException()));

            Assert.True(stopwatch.ElapsedMilliseconds >= 450, $"Closed after {stopwatch.ElapsedMilliseconds} ms.");
            Assert.Empty(layer.Children.OfType<OverlayDialog>());
            window.Close();
        }

        static (Window, OverlayLayer, DialogService) ShowWindow()
        {
            Participant participant = new();
            Border content = new();
            DialogManager.SetRegister(content, participant);
            Window window = new() { Content = content };
            window.Styles.Add(new FluentTheme());
            window.Show();
            Dispatcher.UIThread.RunJobs();
            return (window, OverlayLayer.GetOverlayLayer(content)!, new DialogService(participant));
        }
    }
}
