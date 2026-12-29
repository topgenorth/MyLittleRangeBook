using System.Reflection;
using FluentResults;
using MyLittleRangeBook.Console;
using MyLittleRangeBook.Database;
using MyLittleRangeBook.Sqlite;

namespace MyLittleRangeBook.Tests.CLI.Database
{
    public sealed class SqliteDbMaintenanceCommandTests
    {
        readonly ICliDisplay   _display      = Substitute.For<ICliDisplay>();
        readonly ISqliteHelper _sqliteHelper = Substitute.For<ISqliteHelper>();

        [Fact]
        public async Task SqliteMaintenance_Succeeds()
        {
            _sqliteHelper.MaintainDatabaseAsync(Arg.Any<CancellationToken>()).Returns(Result.Ok());

            int result = await CreateCommand().SqliteMaintenance(TestContext.Current.CancellationToken);

            result.ShouldBe(ReturnCodes.SUCCESS);
            _display.Received(1).PrintSuccess(Arg.Any<string>());
            _display.DidNotReceive().PrintFailure(Arg.Any<string>());
        }

        [Fact]
        public async Task SqliteMaintenance_WhenMaintenanceFails_ReportsTheFailure()
        {
            _sqliteHelper.MaintainDatabaseAsync(Arg.Any<CancellationToken>())
                         .Returns(Result.Fail("The integrity check found problems."));

            int result = await CreateCommand().SqliteMaintenance(TestContext.Current.CancellationToken);

            result.ShouldBe(ReturnCodes.FAILURE);
            _display.Received(1).PrintFailure(Arg.Is<string>(message => message.Contains("integrity check")));
            _display.DidNotReceive().PrintSuccess(Arg.Any<string>());
        }

        /// <summary>
        ///     The CLI runs "db maintenance" after it updates itself.
        /// </summary>
        [Fact]
        public void SqliteMaintenance_IsNamedMaintenance()
        {
            CustomAttributeData command = typeof(SqliteDbMaintenanceCommand)
                                         .GetMethod(nameof(SqliteDbMaintenanceCommand.SqliteMaintenance))!
                                         .GetCustomAttributesData()
                                         .Single(attribute => attribute.AttributeType.Name == "CommandAttribute");

            command.ConstructorArguments.Single().Value.ShouldBe("maintenance");
        }

        SqliteDbMaintenanceCommand CreateCommand() => new(Substitute.For<ILogger>(), _display, _sqliteHelper);
    }
}
