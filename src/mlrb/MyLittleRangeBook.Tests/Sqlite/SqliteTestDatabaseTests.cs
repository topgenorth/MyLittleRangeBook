namespace MyLittleRangeBook.Tests.Sqlite
{
    public sealed class SqliteTestDatabaseTests
    {
        readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-{Guid.NewGuid():N}.db");

        [Fact]
        public async Task DeleteAsync_WhenFileIsMissing_DoesNothing()
        {
            await SqliteTestDatabase.DeleteAsync(_databasePath);

            File.Exists(_databasePath).ShouldBeFalse();
        }

        [Fact]
        public async Task DeleteAsync_WhenLockIsReleased_DeletesTheFile()
        {
            FileStream databaseLock = new(_databasePath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            Task deletion;
            await using (databaseLock)
            {
                deletion = SqliteTestDatabase.DeleteAsync(_databasePath);
                if (OperatingSystem.IsWindows())
                {
                    deletion.IsCompleted.ShouldBeFalse();
                }
            }

            await deletion;
            File.Exists(_databasePath).ShouldBeFalse();
        }

        [Fact]
        public async Task DeleteAsync_WhenFileRemainsLocked_ThrowsOnWindows()
        {
            if (!OperatingSystem.IsWindows())
            {
                return;
            }

            await using (FileStream databaseLock = new(_databasePath, FileMode.CreateNew, FileAccess.ReadWrite,
                             FileShare.None))
            {
                await Should.ThrowAsync<IOException>(() => SqliteTestDatabase.DeleteAsync(_databasePath));
            }

            await SqliteTestDatabase.DeleteAsync(_databasePath);
        }
    }
}
