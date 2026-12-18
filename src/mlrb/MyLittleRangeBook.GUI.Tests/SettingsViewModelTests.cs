using Microsoft.Extensions.Configuration;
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
    }
}