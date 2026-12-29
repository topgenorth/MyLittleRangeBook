using Shouldly;

namespace MyLittleRangeBook.GUI.Tests
{
    public sealed class GuiUpdateLauncherTests : IDisposable
    {
        readonly string _directory = Directory.CreateTempSubdirectory("mlrb-launcher-tests-").FullName;
        readonly string _executable;
        readonly string _replacement;

        public GuiUpdateLauncherTests()
        {
            _executable  = Path.Combine(_directory, "mlrb-gui.exe");
            _replacement = Path.Combine(_directory, "staged.exe");
            File.WriteAllText(_executable, "old");
            File.WriteAllText(_replacement, "new");
        }

        public void Dispose() => Directory.Delete(_directory, true);

        [Fact]
        public async Task ReplaceExecutable_WaitsUntilTheExecutableIsNoLongerLocked()
        {
            FileStream fileLock = new(_executable, FileMode.Open, FileAccess.Read, FileShare.Read);
            Task release = Task.Run(async () =>
            {
                await Task.Delay(600);
                await fileLock.DisposeAsync();
            }, TestContext.Current.CancellationToken);

            GuiUpdateLauncher.ReplaceExecutable(_executable, _replacement, TimeSpan.FromSeconds(20));

            await release;
            File.ReadAllText(_executable).ShouldBe("new");
            File.Exists(_replacement).ShouldBeTrue();
            File.Exists(_executable + ".new").ShouldBeFalse();
        }

        [Fact]
        public void ReplaceExecutable_WhenTheExecutableStaysLocked_LeavesItUnchanged()
        {
            Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows prevents replacing an open file.");
            using (new FileStream(_executable, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Should.Throw<Exception>(() => GuiUpdateLauncher.ReplaceExecutable(
                    _executable, _replacement, TimeSpan.FromMilliseconds(300)));
            }

            File.ReadAllText(_executable).ShouldBe("old");
            File.Exists(_executable + ".new").ShouldBeFalse();
        }

        [Fact]
        public void FindUpdateFailure_ReturnsTheReasonOnlyAfterAFailedUpdate()
        {
            GuiUpdateLauncher.FindUpdateFailure(["--gui-update-failed", "Locked."]).ShouldBe("Locked.");
            GuiUpdateLauncher.FindUpdateFailure([]).ShouldBeNull();
            GuiUpdateLauncher.FindUpdateFailure(null).ShouldBeNull();
        }
    }
}
