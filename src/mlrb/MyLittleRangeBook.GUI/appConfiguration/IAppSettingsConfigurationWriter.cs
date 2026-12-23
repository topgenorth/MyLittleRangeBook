using System.Threading.Tasks;

namespace MyLittleRangeBook.GUI
{
    public interface IAppSettingsConfigurationWriter
    {
        Task SaveDatabasePathAsync(string databasePath);

        Task SaveLogsDirectoryAsync(string logsDirectory);
    }
}