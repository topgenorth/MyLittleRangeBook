using System.Data;
using Microsoft.Data.Sqlite;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.Sqlite;

namespace MyLittleRangeBook.Tests.Sqlite
{
    public class SqliteMlrbIdHandlerTests
    {
        [Fact]
        public void SetValue_stores_a_GUID_parameter()
        {
            Guid id = Guid.CreateVersion7();
            SqliteParameter parameter = new();

            new SqliteMlrbIdHandler().SetValue(parameter, new MlrbId(id));

            parameter.DbType.ShouldBe(DbType.Guid);
            parameter.Value.ShouldBe(id);
        }

        [Fact]
        public void Parse_accepts_GUID_and_legacy_ULID_values()
        {
            SqliteMlrbIdHandler handler = new();
            Guid guid = Guid.CreateVersion7();
            MlrbId legacyId = MlrbId.FromString("01AN4Z07BY79KA1307SR9X4MV3");

            handler.Parse(guid.ToString("D")).ToGuid().ShouldBe(guid);
            handler.Parse(legacyId.ToUlidString()).ShouldBe(legacyId);
        }
    }
}
