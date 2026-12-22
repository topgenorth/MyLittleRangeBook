using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;

[assembly: AvaloniaTestApplication(typeof(MyLittleRangeBook.GUI.Tests.AvaloniaGuiTestApplication))]

namespace MyLittleRangeBook.GUI.Tests
{
    public sealed class AvaloniaGuiTestApplication : Application
    {
        public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<AvaloniaGuiTestApplication>()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions());
    }
}