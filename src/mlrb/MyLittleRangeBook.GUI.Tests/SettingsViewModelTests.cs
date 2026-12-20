using Microsoft.Extensions.Configuration;
using MyLittleRangeBook;
using Shouldly;

namespace MyLittleRangeBook.GUI.Tests
{
    public class SettingsViewModelTests
    {
        [Fact]
        public void FullPathToDatabase_ResolvesRelativeDataSource()
        {
            IConfiguration configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:SqliteConnection"] = "Data Source=relative.db"
                })
                .Build();
            SettingsViewModel viewModel = new(configuration);

            viewModel.FullPathToDatabase.ShouldBe(Path.GetFullPath("relative.db"));
        }

        [Fact]
        public void AppVersion_UsesTheGuiAssemblyInformationalVersion()
        {
            IConfiguration configuration = new ConfigurationBuilder().Build();
            SettingsViewModel viewModel = new(configuration);

            viewModel.AppVersion.ShouldBe(typeof(SettingsViewModel).Assembly.GetAssemblyVersionInformation());
        }
    }
}