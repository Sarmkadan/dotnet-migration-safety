namespace MigrationSafety.Analyzers.Tests
{
    /// <summary>
    /// The analyzer matches EF Core's MigrationBuilder by simple type name, so the tests do not
    /// need a full EF Core reference. This minimal stub carries the same method surface the rules
    /// look at and is prepended to every piece of test source.
    /// </summary>
    internal static class MigrationBuilderStub
    {
        public const string Source = @"
namespace Microsoft.EntityFrameworkCore.Migrations
{
    public class OperationBuilder<T>
    {
        public OperationBuilder<T> Annotation(string name, object value)
        {
            return this;
        }
    }
    public class AddColumnOperation { }
    public class CreateIndexOperation { }
    public class AlterColumnOperation { }
    public abstract class Migration
    {
        protected virtual void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
    public class MigrationBuilder
    {
        public OperationBuilder<AddColumnOperation> AddColumn<TColumn>(string name, string table)
        {
            return null;
        }
        public OperationBuilder<AddColumnOperation> AddColumn(string name, string table, bool nullable = true, object defaultValue = null, string defaultValueSql = null)
        {
            return null;
        }
        public object DropColumn(string name, string table)
        {
            return null;
        }
        public object DropTable(string name)
        {
            return null;
        }
        public OperationBuilder<CreateIndexOperation> CreateIndex(string name, string table, string column)
        {
            return null;
        }
        public OperationBuilder<AlterColumnOperation> AlterColumn<TColumn>(string name, string table)
        {
            return null;
        }
        public OperationBuilder<AlterColumnOperation> AlterColumn(string name, string table, bool? nullable = null, int? maxLength = null, int? precision = null, int? scale = null, bool? unicode = null, bool? oldNullable = null)
        {
            return null;
        }
        public object RenameColumn(string name, string table, string newName)
        {
            return null;
        }
        public object RenameTable(string name, string newName)
        {
            return null;
        }
        public void Sql(string sql)
        {
        }
    }
}
";
    }
}
