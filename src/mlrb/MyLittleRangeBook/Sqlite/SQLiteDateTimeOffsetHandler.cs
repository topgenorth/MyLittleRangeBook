using System.Data;
using Dapper;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Sqlite
{
    /// <summary>
    /// A custom type handler for the MlrbId type, storing GUID values and parsing existing ULID strings.
    /// </summary>
    public class SqliteMlrbIdHandler : SqlMapper.TypeHandler<MlrbId>
    {
        public override void SetValue(IDbDataParameter parameter, MlrbId value)
        {
            parameter.DbType = DbType.Guid;
            parameter.Value = value.ToGuid();
        }

        public override MlrbId Parse(object value)
        {
            string? id = value.ToString();
            return string.IsNullOrWhiteSpace(id)
                       ? throw new InvalidCastException($"Cannot convert value to a MlrbId: {value}")
                       : MlrbId.FromString(id);
        }
    }
    /// <summary>
    ///     All dates are stored as a DateTimeOffset in SQLite, formatted to ISO 8601.  We need a special handler to convert
    ///     these back and forth, since SQLite doesn't have a native DateTimeOffset type.
    /// </summary>
    public class SqliteDateTimeOffsetHandler : SqlMapper.TypeHandler<DateTimeOffset>
    {
        public override DateTimeOffset Parse(object value)
        {
            return value switch
            {
                string s => DateTimeOffset.Parse(s),
                DateTime dt => new DateTimeOffset(dt),
                _ => (DateTimeOffset)value
            };
        }

        public override void SetValue(IDbDataParameter parameter, DateTimeOffset value)
        {
            parameter.Value = value.ToString("O");
            // Round-trip ISO format
        }
    }
}
