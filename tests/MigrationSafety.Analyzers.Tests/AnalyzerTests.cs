using System.Threading.Tasks;
using Xunit;

/// <summary>
/// Contains integration tests for the MigrationSafety analyzers that verify the diagnostic rules are correctly identifying unsafe migration operations in Entity Framework Core migrations.
/// </summary>
namespace MigrationSafety.Analyzers.Tests
{
    /// <summary>
    /// Integration tests for the MigrationSafety analyzers. Each test verifies that a specific migration operation
    /// triggers (or does not trigger) the expected diagnostic when the analyzer processes the generated migration code.
    /// </summary>
    public class AnalyzerTests
    {
        /// <summary>
        /// Template header for migration test code that wraps the test body.
        /// </summary>
        private const string Header = @"
using Microsoft.EntityFrameworkCore.Migrations;

public class SomeMigration : Migration
{
    public void Up(MigrationBuilder migrationBuilder)
    {
";

        /// <summary>
        /// Template footer for migration test code that completes the class definition.
        /// </summary>
        private const string Footer = @"
    }
}
";

        /// <summary>
        /// Wraps the provided migration body code with the necessary header and footer to create
        /// a complete compilable migration class for testing purposes.
        /// </summary>
        /// <param name="body">The migration operation code to be tested.</param>
        /// <returns>A complete migration class as a string with the body inserted.</returns>
        private static string Wrap(string body) => Header + body + Footer;

        /// <summary>
        /// Verifies that the analyzer flags a <c>DropColumn</c> operation as unsafe, emitting the MIG001 diagnostic.
        /// </summary>
        [Fact]
        public async Task DropColumn_is_flagged()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.{|MIG001:DropColumn|}(name: ""Notes"", table: ""Orders"");"));
        }

        /// <summary>
        /// Verifies that the analyzer flags a <c>DropTable</c> operation as unsafe, emitting the MIG004 diagnostic.
        /// </summary>
        [Fact]
        public async Task DropTable_is_flagged()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.{|MIG004:DropTable|}(name: ""LegacyAudit"");"));
        }

        /// <summary>
        /// Verifies that the analyzer flags a <c>CreateIndex</c> operation as unsafe, emitting the MIG002 diagnostic.
        /// </summary>
        [Fact]
        public async Task CreateIndex_is_flagged()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.{|MIG002:CreateIndex|}(name: ""IX_Orders_CustomerId"", table: ""Orders"", column: ""CustomerId"");"));
        }

        /// <summary>
        /// Verifies that the analyzer flags an <c>AlterColumn</c> operation as unsafe, emitting the MIG003 diagnostic.
        /// </summary>
        [Fact]
        public async Task AlterColumn_is_flagged()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.{|MIG003:AlterColumn<string>|}(name: ""Status"", table: ""Orders"");"));
        }

        /// <summary>
        /// Verifies that the analyzer correctly understands positional arguments and still emits the MIG001 diagnostic for a <c>DropColumn</c> call.
        /// </summary>
        [Fact]
        public async Task Positional_arguments_are_understood()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.{|MIG001:DropColumn|}(""Notes"", ""Orders"");"));
        }

        /// <summary>
        /// Verifies that the analyzer does not flag an <c>AddColumn</c> operation, as it is considered a safe migration (no diagnostic expected).
        /// </summary>
        [Fact]
        public async Task AddColumn_is_not_flagged()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.AddColumn<string>(""Notes"", ""Orders"");"));
        }

        /// <summary>
        /// Verifies that the <c>// migration-safety:reviewed</c> marker suppresses the MIG001 diagnostic for an unsafe operation.
        /// </summary>
        [Fact]
        public async Task Reviewed_marker_suppresses_the_diagnostic()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"// migration-safety:reviewed column is empty in every environment
        migrationBuilder.DropColumn(""Notes"", ""Orders"");"));
        }

        /// <summary>
        /// Verifies that the analyzer ignores methods named like migration operations when they are defined on unrelated types.
        /// No diagnostic should be produced for such calls.
        /// </summary>
        [Fact]
        public async Task Unrelated_type_named_similarly_is_ignored()
        {
            await Verify.AnalyzerAsync(@"
public class NotABuilder
{
    public void DropColumn(string name, string table) { }
}

public class Caller
{
    public void Go()
    {
        new NotABuilder().DropColumn(""Notes"", ""Orders"");
    }
}
");
        }

        /// <summary>
        /// Verifies that the analyzer flags a <c>RenameColumn</c> operation as unsafe, emitting the MIG006 diagnostic.
        /// </summary>
        [Fact]
        public async Task RenameColumn_is_flagged()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.{|MIG006:RenameColumn|}(name: ""OldCol"", table: ""MyTable"", newName: ""NewCol"");"));
        }

        /// <summary>
        /// Verifies that the analyzer flags a <c>RenameTable</c> operation as unsafe, emitting the MIG007 diagnostic
        /// with the table name and new name as message arguments.
        /// </summary>
        [Fact]
        public async Task RenameTable_is_flagged()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.RenameTable(name: ""OldTable"", newName: ""NewTable"");"),
                Verify.Diagnostic(Descriptors.RenameTable).WithSpan(8, 18, 8, 29).WithArguments("OldTable", "NewTable"));
        }

        /// <summary>
        /// Verifies that a <c>RenameColumn</c> operation keeps reporting its own MIG006 diagnostic and not MIG007.
        /// </summary>
        [Fact]
        public async Task RenameColumn_keeps_its_own_diagnostic_id()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.RenameColumn(name: ""OldCol"", table: ""MyTable"", newName: ""NewCol"");"),
                Verify.Diagnostic(Descriptors.RenameColumn).WithSpan(8, 18, 8, 30).WithArguments("OldCol", "NewCol"));
        }

        /// <summary>
        /// Verifies that a <c>CreateIndex</c> annotated with <c>SqlServer:CreateIndexOnline</c> set to the literal
        /// <c>true</c> is treated as online and produces no MIG002 diagnostic.
        /// </summary>
        [Fact]
        public async Task CreateIndex_with_online_true_is_not_flagged()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.CreateIndex(name: ""IX_Orders_CustomerId"", table: ""Orders"", column: ""CustomerId"")
            .Annotation(""SqlServer:CreateIndexOnline"", true);"));
        }

        /// <summary>
        /// Verifies that a <c>CreateIndex</c> annotated with <c>SqlServer:CreateIndexOnline</c> set to the literal
        /// <c>false</c> is not treated as online and still produces the MIG002 diagnostic.
        /// </summary>
        [Fact]
        public async Task CreateIndex_with_online_false_is_flagged()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.{|MIG002:CreateIndex|}(name: ""IX_Orders_CustomerId"", table: ""Orders"", column: ""CustomerId"")
            .Annotation(""SqlServer:CreateIndexOnline"", false);"));
        }

        /// <summary>
        /// Verifies that a <c>CreateIndex</c> whose online annotation value is a variable, which cannot be proven
        /// online from syntax alone, still produces the MIG002 diagnostic.
        /// </summary>
        [Fact]
        public async Task CreateIndex_with_non_literal_online_value_is_flagged()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"bool online = true;
        migrationBuilder.{|MIG002:CreateIndex|}(name: ""IX_Orders_CustomerId"", table: ""Orders"", column: ""CustomerId"")
            .Annotation(""SqlServer:CreateIndexOnline"", online);"));
        }

        /// <summary>
        /// Verifies that a <c>CreateIndex</c> with a concurrent algorithm annotation given as a string literal
        /// in the known online set produces no MIG002 diagnostic.
        /// </summary>
        [Fact]
        public async Task CreateIndex_with_online_algorithm_literal_is_not_flagged()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.CreateIndex(name: ""IX_Orders_CustomerId"", table: ""Orders"", column: ""CustomerId"")
            .Annotation(""Npgsql:CreateIndexAlgorithm"", ""CONCURRENTLY"");"));
        }

        /// <summary>
        /// Verifies that a <c>CreateIndex</c> with an algorithm annotation whose value is not a known online value
        /// still produces the MIG002 diagnostic, even when the value is a string literal.
        /// </summary>
        [Fact]
        public async Task CreateIndex_with_non_online_algorithm_literal_is_flagged()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.{|MIG002:CreateIndex|}(name: ""IX_Orders_CustomerId"", table: ""Orders"", column: ""CustomerId"")
            .Annotation(""Npgsql:CreateIndexAlgorithm"", ""BTREE"");"));
        }
    }
}
