using Dapper;
using System.Data;

namespace RetailCore_Securities_Management.Infrastructure
{
    public class DateOnlyTypeHandler : SqlMapper.TypeHandler<DateOnly>
    {
        public override void SetValue(IDbDataParameter parameter, DateOnly value)
        {
            // Store as DateTime (midnight)
            parameter.Value = value.ToDateTime(TimeOnly.MinValue);
            parameter.DbType = DbType.Date;
        }

        public override DateOnly Parse(object value)
        {
            if (value is DateTime dt)
                return DateOnly.FromDateTime(dt);
            if (value is string s && DateTime.TryParse(s, out var parsed))
                return DateOnly.FromDateTime(parsed);
            throw new DataException($"Cannot convert {value.GetType()} to DateOnly");
        }
    }
}
