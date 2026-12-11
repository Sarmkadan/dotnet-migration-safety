using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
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
        /// Verifies that <c>AlterColumn</c> with <c>nullable: true</c> and no <c>oldNullable</c> is a widening change
        /// and is reported as an Info-level MIG003 diagnostic.
        /// </summary>
        [Fact]
        public async Task AlterColumn_nullable_true_without_oldNullable_is_info()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.AlterColumn(name: ""Status"", table: ""Orders"", nullable: true);"),
                Verify.Diagnostic(Descriptors.TableRewrite).WithSeverity(DiagnosticSeverity.Info)
                    .WithSpan(8, 18, 8, 29).WithArguments("Status", "Orders"));
        }

        /// <summary>
        /// Verifies that <c>AlterColumn</c> with <c>nullable: true</c> and <c>oldNullable: false</c> is a widening change
        /// and is reported as an Info-level MIG003 diagnostic.
        /// </summary>
        [Fact]
        public async Task AlterColumn_nullable_true_with_oldNullable_false_is_info()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.AlterColumn(name: ""Status"", table: ""Orders"", nullable: true, oldNullable: false);"),
                Verify.Diagnostic(Descriptors.TableRewrite).WithSeverity(DiagnosticSeverity.Info)
                    .WithSpan(8, 18, 8, 29).WithArguments("Status", "Orders"));
        }

        /// <summary>
        /// Verifies that <c>AlterColumn</c> with <c>nullable: true</c> and <c>oldNullable: true</c> changes nothing about
        /// nullability and keeps the default Warning-level MIG003 diagnostic.
        /// </summary>
        [Fact]
        public async Task AlterColumn_nullable_true_with_oldNullable_true_is_warning()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.{|MIG003:AlterColumn|}(name: ""Status"", table: ""Orders"", nullable: true, oldNullable: true);"));
        }

        /// <summary>
        /// Verifies that <c>AlterColumn</c> with <c>nullable: true</c> and a non-literal <c>oldNullable</c> is not proven
        /// to be a widening change and keeps the default Warning-level MIG003 diagnostic.
        /// </summary>
        [Fact]
        public async Task AlterColumn_nullable_true_with_non_literal_oldNullable_is_warning()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"bool wasNullable = false; migrationBuilder.{|MIG003:AlterColumn|}(name: ""Status"", table: ""Orders"", nullable: true, oldNullable: wasNullable);"));
        }

        /// <summary>
        /// Verifies that a narrowing <c>maxLength</c> takes precedence over a widening <c>nullable: true</c>, so the
        /// operation stays a Warning-level MIG003 diagnostic instead of being downgraded to Info.
        /// </summary>
        [Fact]
        public async Task AlterColumn_nullable_true_with_maxLength_is_warning()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.{|MIG003:AlterColumn|}(name: ""Status"", table: ""Orders"", nullable: true, maxLength: 50);"));
        }

        /// <summary>
        /// Verifies that a narrowing <c>maxLength</c> with <c>nullable: true</c> and <c>oldNullable: false</c> stays a
        /// Warning-level MIG003 diagnostic.
        /// </summary>
        [Fact]
        public async Task AlterColumn_nullable_true_with_oldNullable_false_and_maxLength_is_warning()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.{|MIG003:AlterColumn|}(name: ""Status"", table: ""Orders"", nullable: true, oldNullable: false, maxLength: 50);"));
        }

        /// <summary>
        /// Verifies that a narrowing <c>maxLength</c> with <c>nullable: true</c> and <c>oldNullable: true</c> stays a
        /// Warning-level MIG003 diagnostic.
        /// </summary>
        [Fact]
        public async Task AlterColumn_nullable_true_with_oldNullable_true_and_maxLength_is_warning()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.{|MIG003:AlterColumn|}(name: ""Status"", table: ""Orders"", nullable: true, oldNullable: true, maxLength: 50);"));
        }

        /// <summary>
        /// Verifies that <c>AlterColumn</c> with <c>nullable: false</c> and a narrowing <c>maxLength</c> is a
        /// Warning-level MIG003 diagnostic.
        /// </summary>
        [Fact]
        public async Task AlterColumn_nullable_false_with_maxLength_is_warning()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.{|MIG003:AlterColumn|}(name: ""Status"", table: ""Orders"", nullable: false, maxLength: 50);"));
        }

        /// <summary>
        /// Verifies that <c>AlterColumn</c> with <c>nullable: false</c> and <c>oldNullable: true</c> (a tightening
        /// change) is a Warning-level MIG003 diagnostic.
        /// </summary>
        [Fact]
        public async Task AlterColumn_nullable_false_with_oldNullable_true_is_warning()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.{|MIG003:AlterColumn|}(name: ""Status"", table: ""Orders"", nullable: false, oldNullable: true);"));
        }

        /// <summary>
        /// Verifies that <c>AlterColumn</c> with <c>nullable: false</c> and <c>oldNullable: false</c> (no nullability
        /// change) keeps the default Warning-level MIG003 diagnostic.
        /// </summary>
        [Fact]
        public async Task AlterColumn_nullable_false_with_oldNullable_false_is_warning()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.{|MIG003:AlterColumn|}(name: ""Status"", table: ""Orders"", nullable: false, oldNullable: false);"));
        }

        /// <summary>
        /// Verifies that <c>AlterColumn</c> with <c>nullable</c> passed positionally as <c>false</c> is still
        /// analysed and reported as a Warning-level MIG003 diagnostic.
        /// </summary>
        [Fact]
        public async Task AlterColumn_positional_nullable_false_is_warning()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.{|MIG003:AlterColumn|}(""Status"", ""Orders"", false);"));
        }

        /// <summary>
        /// Verifies that <c>AlterColumn</c> with a narrowing <c>maxLength</c> and no <c>nullable</c> argument is a
        /// Warning-level MIG003 diagnostic.
        /// </summary>
        [Fact]
        public async Task AlterColumn_maxLength_only_is_warning()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.{|MIG003:AlterColumn|}(name: ""Status"", table: ""Orders"", maxLength: 50);"));
        }

        /// <summary>
        /// Verifies that <c>AlterColumn</c> with a literal narrowing type argument (<c>maxLength</c> of 50 or more,
        /// <c>precision</c>, <c>scale</c>, or <c>unicode: false</c>) is a Warning-level MIG003 diagnostic whose
        /// arguments are the column and table names.
        /// </summary>
        [Theory]
        [InlineData("maxLength: 50")]
        [InlineData("precision: 18")]
        [InlineData("scale: 2")]
        [InlineData("unicode: false")]
        public async Task AlterColumn_literal_type_narrowing_is_warning_with_names(string narrowingArgument)
        {
            await Verify.AnalyzerAsync(Wrap(
                $@"migrationBuilder.AlterColumn(name: ""Status"", table: ""Orders"", {narrowingArgument});"),
                Verify.Diagnostic(Descriptors.TableRewrite).WithSpan(8, 18, 8, 29).WithArguments("Status", "Orders"));
        }

        /// <summary>
        /// Verifies that <c>AlterColumn</c> with a type argument that is not narrowing (<c>maxLength: -1</c> for
        /// unlimited length, or <c>unicode: true</c>) falls through to the default Warning-level MIG003 diagnostic
        /// whose arguments are the column and table names.
        /// </summary>
        [Theory]
        [InlineData("maxLength: -1")]
        [InlineData("unicode: true")]
        public async Task AlterColumn_non_narrowing_type_argument_is_default_warning_with_names(string nonNarrowingArgument)
        {
            await Verify.AnalyzerAsync(Wrap(
                $@"migrationBuilder.AlterColumn(name: ""Status"", table: ""Orders"", {nonNarrowingArgument});"),
                Verify.Diagnostic(Descriptors.TableRewrite).WithSpan(8, 18, 8, 29).WithArguments("Status", "Orders"));
        }

        /// <summary>
        /// Verifies that a non-narrowing type argument (<c>maxLength: -1</c> or <c>unicode: true</c>) does not take the
        /// narrowing branch, so a <c>nullable: true</c> widening in the same call is still reported as Info-level MIG003.
        /// </summary>
        [Theory]
        [InlineData("maxLength: -1")]
        [InlineData("unicode: true")]
        public async Task AlterColumn_non_narrowing_type_argument_still_reaches_nullable_widening(string nonNarrowingArgument)
        {
            await Verify.AnalyzerAsync(Wrap(
                $@"migrationBuilder.AlterColumn(name: ""Status"", table: ""Orders"", nullable: true, {nonNarrowingArgument});"),
                Verify.Diagnostic(Descriptors.TableRewrite).WithSeverity(DiagnosticSeverity.Info)
                    .WithSpan(8, 18, 8, 29).WithArguments("Status", "Orders"));
        }

        /// <summary>
        /// Verifies that a <c>maxLength</c> given as a <c>const</c> field reference, which is not a literal, does not take
        /// the narrowing branch and produces the default Warning-level MIG003 diagnostic with the column and table names.
        /// </summary>
        [Fact]
        public async Task AlterColumn_maxLength_from_const_field_is_default_warning_with_names()
        {
            await Verify.AnalyzerAsync(@"
using Microsoft.EntityFrameworkCore.Migrations;

public class SomeMigration : Migration
{
    private const int MaxLength = 50;

    public void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn(name: ""Status"", table: ""Orders"", maxLength: MaxLength);
    }
}
",
                Verify.Diagnostic(Descriptors.TableRewrite).WithSpan(10, 26, 10, 37).WithArguments("Status", "Orders"));
        }

        /// <summary>
        /// Verifies that when the column or table name is not a string literal, the MIG003 diagnostic arguments
        /// use <c>?</c> in place of that name, while a literal name is still reported as written.
        /// </summary>
        [Theory]
        [InlineData("string column = \"Status\";", "name: column", "table: \"Orders\"", "?", "Orders")]
        [InlineData("string table = \"Orders\";", "name: \"Status\"", "table: table", "Status", "?")]
        [InlineData("string column = \"Status\"; string table = \"Orders\";", "name: column", "table: table", "?", "?")]
        public async Task AlterColumn_non_literal_names_report_question_mark(
            string declarations,
            string nameArgument,
            string tableArgument,
            string expectedName,
            string expectedTable)
        {
            await Verify.AnalyzerAsync(Wrap(
                $"{declarations}\nmigrationBuilder.AlterColumn({nameArgument}, {tableArgument}, maxLength: 50);"),
                Verify.Diagnostic(Descriptors.TableRewrite).WithSpan(9, 18, 9, 29).WithArguments(expectedName, expectedTable));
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
        /// Verifies that a marker whose rule list names MIG001 silences the MIG001 diagnostic on the statement.
        /// </summary>
        [Fact]
        public async Task Reviewed_marker_naming_MIG001_silences_DropColumn()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"// migration-safety:reviewed (MIG001) column is empty in every environment
        migrationBuilder.DropColumn(""Notes"", ""Orders"");"));
        }

        /// <summary>
        /// Verifies that a marker whose rule list names only MIG002 does not silence the MIG001 diagnostic on a DropColumn.
        /// </summary>
        [Fact]
        public async Task Reviewed_marker_naming_MIG002_does_not_silence_DropColumn()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"// migration-safety:reviewed (MIG002) index build was reviewed
        migrationBuilder.{|MIG001:DropColumn|}(""Notes"", ""Orders"");"));
        }

        /// <summary>
        /// Verifies that a marker without a rule list silences every rule on the statement, including MIG003 on an AlterColumn narrowing.
        /// </summary>
        [Fact]
        public async Task Reviewed_marker_without_rule_list_silences_AlterColumn_narrowing()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"// migration-safety:reviewed truncation checked against production data
        migrationBuilder.AlterColumn(name: ""Status"", table: ""Orders"", maxLength: 50);"));
        }

        /// <summary>
        /// Verifies that a mixed-case rule list is matched case-insensitively and separated by commas and whitespace,
        /// silencing both MIG001 and MIG003 on their respective statements.
        /// </summary>
        [Theory]
        [InlineData(@"migrationBuilder.DropColumn(""Notes"", ""Orders"");")]
        [InlineData(@"migrationBuilder.AlterColumn(name: ""Status"", table: ""Orders"", maxLength: 50);")]
        public async Task Reviewed_marker_with_mixed_case_rule_list_silences_listed_rules(string operation)
        {
            await Verify.AnalyzerAsync(Wrap(
                "// migration-safety:reviewed (mig001, MIG003) reviewed together\n        " + operation));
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

        /// <summary>
        /// Verifies that a migration deriving from an intermediate abstract base class, which itself derives from
        /// <c>Migration</c>, is treated as a migration and its <c>DropColumn</c> is flagged.
        /// </summary>
        [Fact]
        public async Task Operation_in_class_deriving_from_intermediate_migration_base_is_flagged()
        {
            await Verify.AnalyzerAsync(@"
using Microsoft.EntityFrameworkCore.Migrations;

public abstract class ProjectMigrationBase : Migration
{
}

public class AddNotesToOrders : ProjectMigrationBase
{
    public void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.{|MIG001:DropColumn|}(name: ""Notes"", table: ""Orders"");
    }
}
");
        }

        /// <summary>
        /// Verifies that a plain class which takes a <c>MigrationBuilder</c> parameter but does not derive from
        /// <c>Migration</c> is not analyzed, so its <c>DropColumn</c> produces no diagnostic.
        /// </summary>
        [Fact]
        public async Task Operation_in_class_taking_migration_builder_but_not_deriving_from_migration_is_not_flagged()
        {
            await Verify.AnalyzerAsync(@"
using Microsoft.EntityFrameworkCore.Migrations;

public class MigrationHelper
{
    public void Apply(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: ""Notes"", table: ""Orders"");
    }
}
");
        }

        /// <summary>
        /// Verifies that a migration class split across two files, where only the first part declares the base list,
        /// still has its <c>DropColumn</c> in the second part flagged.
        /// </summary>
        [Fact]
        public async Task Operation_in_partial_migration_part_without_base_list_is_flagged()
        {
            await Verify.AnalyzerAsync(@"
using Microsoft.EntityFrameworkCore.Migrations;

public partial class AddNotesToOrders : Migration
{
}
",
@"
using Microsoft.EntityFrameworkCore.Migrations;

public partial class AddNotesToOrders
{
    public void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.{|MIG001:DropColumn|}(name: ""Notes"", table: ""Orders"");
    }
}
");
        }

        /// <summary>
        /// Verifies that a class nested inside a migration is analyzed on its own declared base: because it does not
        /// derive from <c>Migration</c>, a <c>DropColumn</c> inside it is not flagged, even though its containing class is a migration.
        /// </summary>
        [Fact]
        public async Task Operation_in_nested_class_inside_migration_is_not_flagged()
        {
            await Verify.AnalyzerAsync(@"
using Microsoft.EntityFrameworkCore.Migrations;

public class AddNotesToOrders : Migration
{
    public void Up(MigrationBuilder migrationBuilder)
    {
    }

    public class Inner
    {
        public void Run(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: ""Notes"", table: ""Orders"");
        }
    }
}
");
        }

        /// <summary>
        /// Verifies that a <c>DROP TABLE</c> statement in a literal <c>Sql(...)</c> argument is flagged as MIG008.
        /// </summary>
        [Fact]
        public async Task Sql_with_DROP_TABLE_is_flagged()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.{|MIG008:Sql|}(""DROP TABLE Orders"");"));
        }

        /// <summary>
        /// Verifies that the keyword match is case-insensitive and tolerates extra whitespace between words.
        /// </summary>
        [Fact]
        public async Task Sql_with_lowercase_drop_column_is_flagged()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.{|MIG008:Sql|}(sql: ""alter table Orders drop   column Notes"");"));
        }

        /// <summary>
        /// Verifies that <c>TRUNCATE</c> followed by a table name is flagged, with or without the <c>TABLE</c> keyword.
        /// </summary>
        [Fact]
        public async Task Sql_with_TRUNCATE_is_flagged()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.{|MIG008:Sql|}(""TRUNCATE TABLE AuditLog"");
        migrationBuilder.{|MIG008:Sql|}(""TRUNCATE AuditLog"");"));
        }

        /// <summary>
        /// Verifies that a plain <c>CREATE INDEX</c> without the CONCURRENTLY or ONLINE option is flagged.
        /// </summary>
        [Fact]
        public async Task Sql_with_plain_CREATE_INDEX_is_flagged()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.{|MIG008:Sql|}(""CREATE UNIQUE INDEX IX_Orders_Code ON Orders (Code)"");"));
        }

        /// <summary>
        /// Verifies that a PostgreSQL <c>CREATE INDEX CONCURRENTLY</c> is not flagged.
        /// </summary>
        [Fact]
        public async Task Sql_with_CREATE_INDEX_CONCURRENTLY_is_not_flagged()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.Sql(""CREATE UNIQUE INDEX CONCURRENTLY IX_Orders_Code ON Orders (Code);"");"));
        }

        /// <summary>
        /// Verifies that a SQL Server <c>WITH (ONLINE = ON)</c> index build is not flagged.
        /// </summary>
        [Fact]
        public async Task Sql_with_CREATE_INDEX_ONLINE_on_is_not_flagged()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.Sql(""CREATE NONCLUSTERED INDEX IX_Orders_Code ON Orders (Code) WITH (ONLINE = ON);"");"));
        }

        /// <summary>
        /// Verifies that an explicit <c>ONLINE = OFF</c> does not count as online and is still flagged.
        /// </summary>
        [Fact]
        public async Task Sql_with_CREATE_INDEX_ONLINE_off_is_flagged()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.{|MIG008:Sql|}(""CREATE INDEX IX_Orders_Code ON Orders (Code) WITH (ONLINE = OFF);"");"));
        }

        /// <summary>
        /// Verifies that destructive keywords inside <c>--</c> and <c>/* */</c> comments are ignored.
        /// </summary>
        [Fact]
        public async Task Sql_with_destructive_keywords_only_in_comments_is_not_flagged()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.Sql(""-- DROP TABLE Orders\nUPDATE Orders SET Status = 'Active' /* TRUNCATE Orders */;"");"));
        }

        /// <summary>
        /// Verifies that a <c>--</c> inside a quoted literal does not start a comment, so a following
        /// destructive statement on the same line is still flagged.
        /// </summary>
        [Fact]
        public async Task Sql_with_dashes_inside_quotes_does_not_hide_following_statement()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.{|MIG008:Sql|}(""SELECT '--'; DROP TABLE Orders;"");"));
        }

        /// <summary>
        /// Verifies that a keyword inside a string literal is flagged. This is a known false positive:
        /// the scanner does not parse SQL string literals, so <c>SELECT 'drop table'</c> matches. It is kept
        /// as a positive case so the behaviour is documented rather than silently assumed.
        /// </summary>
        [Fact]
        public async Task Sql_with_keyword_inside_string_literal_is_flagged_as_known_false_positive()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.{|MIG008:Sql|}(""SELECT 'drop table'"");"));
        }

        /// <summary>
        /// Verifies that the MySQL numeric function <c>TRUNCATE(x, n)</c> is not mistaken for a TRUNCATE statement.
        /// </summary>
        [Fact]
        public async Task Sql_with_TRUNCATE_function_call_is_not_flagged()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.Sql(""UPDATE Items SET Price = TRUNCATE(Price, 2)"");"));
        }

        /// <summary>
        /// Verifies that non-literal SQL arguments (a variable, an interpolated string, a concatenation) are skipped.
        /// </summary>
        [Fact]
        public async Task Sql_with_non_literal_argument_is_not_flagged()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"var table = ""Orders"";
        migrationBuilder.Sql(table);
        migrationBuilder.Sql($""DROP TABLE {table}"");
        migrationBuilder.Sql(""DROP "" + ""TABLE Orders"");"));
        }

        /// <summary>
        /// Verifies that a verbatim string literal is scanned, and that a doubled quote inside it is read as a single quote.
        /// </summary>
        [Fact]
        public async Task Sql_with_verbatim_literal_is_flagged()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"migrationBuilder.{|MIG008:Sql|}(@""SELECT 'it''s fine'; DROP TABLE Orders;"");"));
        }

        /// <summary>
        /// Verifies that a raw string literal (C# 11) is scanned.
        /// </summary>
        [Fact]
        public async Task Sql_with_raw_string_literal_is_flagged()
        {
            await Verify.AnalyzerAsync(Wrap(
                "migrationBuilder.{|MIG008:Sql|}(\"\"\"\n            DROP COLUMN Notes\n            \"\"\");"));
        }

        /// <summary>
        /// Verifies that a reviewed marker on the statement suppresses MIG008.
        /// </summary>
        [Fact]
        public async Task Sql_with_reviewed_marker_is_not_flagged()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"// migration-safety:reviewed LegacyAudit confirmed unused since v3.0
        migrationBuilder.Sql(""DROP TABLE LegacyAudit"");"));
        }

        /// <summary>
        /// Verifies that a MIG008 marker listing a different rule does not suppress a raw SQL finding.
        /// </summary>
        [Fact]
        public async Task Sql_with_marker_for_other_rule_is_still_flagged()
        {
            await Verify.AnalyzerAsync(Wrap(
                @"// migration-safety:reviewed (MIG001) only the column drop was reviewed
        migrationBuilder.{|MIG008:Sql|}(""DROP TABLE LegacyAudit"");"));
        }

        /// <summary>
        /// Verifies that a destructive <c>Sql(...)</c> inside <c>Down()</c> is not flagged by default.
        /// </summary>
        [Fact]
        public async Task Sql_in_Down_is_not_flagged_by_default()
        {
            await Verify.AnalyzerAsync(@"
using Microsoft.EntityFrameworkCore.Migrations;

public class SomeMigration : Migration
{
    public void Up(MigrationBuilder migrationBuilder)
    {
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(""DROP TABLE Orders"");
    }
}
");
        }

        /// <summary>
        /// Verifies that an override of <c>Migration.Down</c> is skipped by default, even though it is the rollback.
        /// </summary>
        [Fact]
        public async Task Override_Down_is_not_flagged_by_default()
        {
            await Verify.AnalyzerAsync(@"
using Microsoft.EntityFrameworkCore.Migrations;

public class SomeMigration : Migration
{
    public void Up(MigrationBuilder migrationBuilder)
    {
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: ""Notes"", table: ""Orders"");
    }
}
");
        }

        /// <summary>
        /// Verifies that an override of <c>Migration.Down</c> is analyzed when <c>mig_safety.analyze_down</c> is <c>true</c>.
        /// </summary>
        [Fact]
        public async Task Override_Down_is_flagged_when_analyze_down_is_true()
        {
            await Verify.AnalyzerWithEditorConfigAsync(@"
using Microsoft.EntityFrameworkCore.Migrations;

public class SomeMigration : Migration
{
    public void Up(MigrationBuilder migrationBuilder)
    {
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.{|MIG001:DropColumn|}(name: ""Notes"", table: ""Orders"");
    }
}
", "root = true\n\n[*.cs]\nmig_safety.analyze_down = true\n");
        }

        /// <summary>
        /// Verifies that a non-override method named <c>Down</c> (a helper that merely shares the name) is analyzed
        /// by default, because it is not the rollback method.
        /// </summary>
        [Fact]
        public async Task Non_override_method_named_Down_is_flagged_by_default()
        {
            await Verify.AnalyzerAsync(@"
using Microsoft.EntityFrameworkCore.Migrations;

public class SomeMigration : Migration
{
    public void Up(MigrationBuilder migrationBuilder)
    {
        Down(migrationBuilder);
    }

    private void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.{|MIG001:DropColumn|}(name: ""Notes"", table: ""Orders"");
    }
}
");
        }
    }
}
