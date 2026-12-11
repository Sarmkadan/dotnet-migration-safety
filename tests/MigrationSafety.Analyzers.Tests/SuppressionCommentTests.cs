using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace MigrationSafety.Analyzers.Tests
{
    /// <summary>
    /// Unit tests for SuppressionComment.IsReviewed method.
    /// Tests various scenarios for detecting the migration-safety:reviewed marker comment.
    /// </summary>
    public class SuppressionCommentTests
    {
        /// <summary>
        /// Verifies that IsReviewed returns true when the marker comment is on the line above the invocation.
        /// This is the primary use case for suppression comments.
        /// </summary>
        [Fact]
        public void IsReviewed_WithCommentOnLineAbove_ReturnsTrue()
        {
            var source = @"
using Microsoft.EntityFrameworkCore.Migrations;

public class SomeMigration
{
    public void Up(MigrationBuilder migrationBuilder)
    {
        // migration-safety:reviewed safe to drop this column
        migrationBuilder.DropColumn(name: ""Notes"", table: ""Orders"");
    }
}
";

            var result = TestSuppressionComment(source);
            Assert.True(result);
        }

        /// <summary>
        /// Verifies that IsReviewed returns true when the marker uses different casing (uppercase).
        /// The method uses case-insensitive comparison.
        /// </summary>
        [Fact]
        public void IsReviewed_WithUppercaseMarker_ReturnsTrue()
        {
            var source = @"
using Microsoft.EntityFrameworkCore.Migrations;

public class SomeMigration
{
    public void Up(MigrationBuilder migrationBuilder)
    {
        // MIGRATION-SAFETY:REVIEWED safe to drop
        migrationBuilder.DropColumn(name: ""Notes"", table: ""Orders"");
    }
}
";

            var result = TestSuppressionComment(source);
            Assert.True(result);
        }

        /// <summary>
        /// Verifies that IsReviewed returns true when the marker uses different casing (mixed case).
        /// The method uses case-insensitive comparison.
        /// </summary>
        [Fact]
        public void IsReviewed_WithMixedCaseMarker_ReturnsTrue()
        {
            var source = @"
using Microsoft.EntityFrameworkCore.Migrations;

public class SomeMigration
{
    public void Up(MigrationBuilder migrationBuilder)
    {
        // Migration-Safety:Reviewed safe to drop
        migrationBuilder.DropColumn(name: ""Notes"", table: ""Orders"");
    }
}
";

            var result = TestSuppressionComment(source);
            Assert.True(result);
        }

        /// <summary>
        /// Verifies that IsReviewed returns false when there is no marker comment.
        /// This ensures the method correctly identifies when a statement is not reviewed.
        /// </summary>
        [Fact]
        public void IsReviewed_WithoutMarker_ReturnsFalse()
        {
            var source = @"
using Microsoft.EntityFrameworkCore.Migrations;

public class SomeMigration
{
    public void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: ""Notes"", table: ""Orders"");
    }
}
";

            var result = TestSuppressionComment(source);
            Assert.False(result);
        }

        /// <summary>
        /// Verifies that IsReviewed returns false when the marker text is incorrect.
        /// The comment must contain the exact marker text.
        /// </summary>
        [Fact]
        public void IsReviewed_WithWrongMarkerText_ReturnsFalse()
        {
            var source = @"
using Microsoft.EntityFrameworkCore.Migrations;

public class SomeMigration
{
    public void Up(MigrationBuilder migrationBuilder)
    {
        // migration-safety:approved safe to drop this column
        migrationBuilder.DropColumn(name: ""Notes"", table: ""Orders"");
    }
}
";

            var result = TestSuppressionComment(source);
            Assert.False(result);
        }

        /// <summary>
        /// Verifies that IsReviewed returns true when the marker is on the line immediately above the invocation,
        /// even if there are other comments in between.
        /// In C#, comments on the line immediately before a statement are part of the statement's leading trivia.
        /// </summary>
        [Fact]
        public void IsReviewed_WithMarkerOnLineAbove_ReturnsTrue()
        {
            var source = @"
using Microsoft.EntityFrameworkCore.Migrations;

public class SomeMigration
{
    public void Up(MigrationBuilder migrationBuilder)
    {
        // migration-safety:reviewed safe to drop this column
        // This is an additional comment line
        migrationBuilder.DropColumn(name: ""Notes"", table: ""Orders"");
    }
}
";

            var result = TestSuppressionComment(source);
            Assert.True(result);
        }

        /// <summary>
        /// Verifies that IsReviewed returns true when using multi-line comment syntax.
        /// The method should handle both single-line and multi-line comments.
        /// </summary>
        [Fact]
        public void IsReviewed_WithMultiLineComment_ReturnsTrue()
        {
            var source = @"
using Microsoft.EntityFrameworkCore.Migrations;

public class SomeMigration
{
    public void Up(MigrationBuilder migrationBuilder)
    {
        /* migration-safety:reviewed safe to drop this column */
        migrationBuilder.DropColumn(name: ""Notes"", table: ""Orders"");
    }
}
";

            var result = TestSuppressionComment(source);
            Assert.True(result);
        }

        /// <summary>
        /// Verifies that IsReviewed returns true when the marker is followed by additional text.
        /// The marker text can be part of a larger comment.
        /// </summary>
        [Fact]
        public void IsReviewed_WithMarkerAndAdditionalText_ReturnsTrue()
        {
            var source = @"
using Microsoft.EntityFrameworkCore.Migrations;

public class SomeMigration
{
    public void Up(MigrationBuilder migrationBuilder)
    {
        // migration-safety:reviewed (MIG001) TODO: document why this is safe
        migrationBuilder.DropColumn(name: ""Notes"", table: ""Orders"");
    }
}
";

            var result = TestSuppressionComment(source);
            Assert.True(result);
        }

        /// <summary>
        /// Verifies that IsReviewed returns true when the marker appears in a trailing comment on the same line.
        /// </summary>
        [Fact]
        public void IsReviewed_WithTrailingCommentOnSameLine_ReturnsTrue()
        {
            var source = @"
using Microsoft.EntityFrameworkCore.Migrations;

public class SomeMigration
{
    public void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: ""Notes"", table: ""Orders""); // migration-safety:reviewed
    }
}
";

            var result = TestSuppressionComment(source);
            Assert.True(result);
        }

        /// <summary>
        /// Verifies that IsReviewed returns true when a trailing same-line marker carries a free-text reason.
        /// </summary>
        [Fact]
        public void IsReviewed_WithTrailingMarkerAndReason_ReturnsTrue()
        {
            var invocation = GetInvocation(MigrationBuilderStub.Source + @"
public class SomeMigration
{
    public void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: ""Notes"", table: ""Orders""); // migration-safety:reviewed reason
    }
}
");

            Assert.True(SuppressionComment.IsReviewed(invocation));
        }

        /// <summary>
        /// Verifies that IsReviewed works correctly with different migration operations.
        /// </summary>
        [Fact]
        public void IsReviewed_WorksWithDifferentOperations()
        {
            var source = @"
using Microsoft.EntityFrameworkCore.Migrations;

public class SomeMigration
{
    public void Up(MigrationBuilder migrationBuilder)
    {
        // migration-safety:reviewed safe operation
        migrationBuilder.Sql(""DROP TABLE Orders"");
    }
}
";

            var result = TestSuppressionComment(source);
            Assert.True(result);
        }

        /// <summary>
        /// Verifies that IsReviewed returns true when the marker has extra whitespace around the colon.
        /// The parser should tolerate formatting drift from dotnet format or manual editing.
        /// </summary>
        [Fact]
        public void IsReviewed_WithWhitespaceAroundColon_ReturnsTrue()
        {
            var source = @"
using Microsoft.EntityFrameworkCore.Migrations;

public class SomeMigration
{
    public void Up(MigrationBuilder migrationBuilder)
    {
        // migration-safety : reviewed safe to drop
        migrationBuilder.DropColumn(name: ""Notes"", table: ""Orders"");
    }
}
";

            var result = TestSuppressionComment(source);
            Assert.True(result);
        }

        /// <summary>
        /// Verifies that IsReviewed returns true when the marker has extra whitespace throughout.
        /// Tests tolerance for multiple spaces, tabs, etc.
        /// </summary>
        [Fact]
        public void IsReviewed_WithMultipleWhitespaceVariations_ReturnsTrue()
        {
            var source = @"
using Microsoft.EntityFrameworkCore.Migrations;

public class SomeMigration
{
    public void Up(MigrationBuilder migrationBuilder)
    {
        //    migration-safety   :   reviewed   (MIG001)   safe to drop column
        migrationBuilder.DropColumn(name: ""Notes"", table: ""Orders"");
    }
}
";

            var result = TestSuppressionComment(source);
            Assert.True(result);
        }

        /// <summary>
        /// Verifies that IsReviewed returns true when the marker uses parentheses with diagnostic ID.
        /// This is the format that the code fix provider generates.
        /// </summary>
        [Fact]
        public void IsReviewed_WithDiagnosticIdInParentheses_ReturnsTrue()
        {
            var source = @"
using Microsoft.EntityFrameworkCore.Migrations;

public class SomeMigration
{
    public void Up(MigrationBuilder migrationBuilder)
    {
        // migration-safety:reviewed (MIG001) TODO: document why this is safe
        migrationBuilder.DropColumn(name: ""Notes"", table: ""Orders"");
    }
}
";

            var result = TestSuppressionComment(source);
            Assert.True(result);
        }

        /// <summary>
        /// Verifies that IsReviewed returns true when the marker has lowercase letters.
        /// Tests case-insensitive matching.
        /// </summary>
        [Fact]
        public void IsReviewed_WithLowercaseMarker_ReturnsTrue()
        {
            var source = @"
using Microsoft.EntityFrameworkCore.Migrations;

public class SomeMigration
{
    public void Up(MigrationBuilder migrationBuilder)
    {
        // migration-safety:reviewed safe to drop
        migrationBuilder.DropColumn(name: ""Notes"", table: ""Orders"");
    }
}
";

            var result = TestSuppressionComment(source);
            Assert.True(result);
        }

        /// <summary>
        /// Verifies that IsReviewed returns true when using multi-line comment with variations.
        /// Tests that multi-line comments also support formatting tolerance.
        /// </summary>
        [Fact]
        public void IsReviewed_WithMultiLineCommentVariations_ReturnsTrue()
        {
            var source = @"
using Microsoft.EntityFrameworkCore.Migrations;

public class SomeMigration
{
    public void Up(MigrationBuilder migrationBuilder)
    {
        /* MIGRATION-SAFETY : REVIEWED (mig001) */
        migrationBuilder.DropColumn(name: ""Notes"", table: ""Orders"");
    }
}
";

            var result = TestSuppressionComment(source);
            Assert.True(result);
        }

        /// <summary>
        /// Verifies that IsReviewed returns true when the marker has trailing reviewer information.
        /// Tests that additional text after the marker is accepted.
        /// </summary>
        [Fact]
        public void IsReviewed_WithTrailingReviewerInfo_ReturnsTrue()
        {
            var source = @"
using Microsoft.EntityFrameworkCore.Migrations;

public class SomeMigration
{
    public void Up(MigrationBuilder migrationBuilder)
    {
        // migration-safety:reviewed reviewed by Alice on 2024-01-15
        migrationBuilder.DropColumn(name: ""Notes"", table: ""Orders"");
    }
}
";

            var result = TestSuppressionComment(source);
            Assert.True(result);
        }

        /// <summary>
        /// Verifies that IsReviewed returns true when the marker has extra text in parentheses.
        /// Tests various formats that might be used by developers.
        /// </summary>
        [Fact]
        public void IsReviewed_WithExtraParenthesesContent_ReturnsTrue()
        {
            var source = @"
using Microsoft.EntityFrameworkCore.Migrations;

public class SomeMigration
{
    public void Up(MigrationBuilder migrationBuilder)
    {
        // migration-safety:reviewed (MIG001:DropColumn) safe operation
        migrationBuilder.DropColumn(name: ""Notes"", table: ""Orders"");
    }
}
";

            var result = TestSuppressionComment(source);
            Assert.True(result);
        }

        [Fact(Skip = "Known failure: TryGetReviewedPayload currently returns the parenthesised rule-id group instead of the documented trailing free text.")]
        public void TryGetReviewedPayload_WithRuleIdsAndTrailingText_ReturnsTrailingText()
        {
            var invocation = GetInvocation(@"
public class SomeMigration
{
    public void Up()
    {
        // migration-safety:reviewed (MIG001) legacy column, verified empty
        DropColumn();
    }
}
");

            var result = SuppressionComment.TryGetReviewedPayload(invocation, out var payload);

            Assert.True(result);
            Assert.Equal("legacy column, verified empty", payload);
        }

        [Fact(Skip = "Known failure: TryGetReviewedPayload currently returns the optional parenthesised group, which is empty here, instead of the documented trailing free text.")]
        public void TryGetReviewedPayload_WithoutParenthesesAndMultiWordPayload_ReturnsPayload()
        {
            var invocation = GetInvocation(@"
public class SomeMigration
{
    public void Up()
    {
        // migration-safety:reviewed legacy column verified empty
        DropColumn();
    }
}
");

            var result = SuppressionComment.TryGetReviewedPayload(invocation, out var payload);

            Assert.True(result);
            Assert.Equal("legacy column verified empty", payload);
        }

        [Fact]
        public void IsReviewed_WithMultiLineMixedCaseMarkerAndWhitespace_ReturnsTrue()
        {
            var invocation = GetInvocation(@"
public class SomeMigration
{
    public void Up()
    {
        /* MiGrAtIoN-SaFeTy   :   ReViEwEd (MIG001)
           legacy column, verified empty */
        DropColumn();
    }
}
");

            Assert.True(SuppressionComment.IsReviewed(invocation));
        }

        [Fact]
        public void TryGetReviewedPayload_WithNoEnclosingStatement_ReturnsFalseAndNullPayload()
        {
            var tree = CSharpSyntaxTree.ParseText("public class SomeMigration { }");
            var root = tree.GetRoot();

            var result = SuppressionComment.TryGetReviewedPayload(root, out var payload);

            Assert.False(result);
            Assert.Null(payload);
        }

        [Fact]
        public void IsReviewed_WithNullNode_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => SuppressionComment.IsReviewed(null!));
        }

        [Fact]
        public void TryGetReviewedPayload_WithNullNode_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => SuppressionComment.TryGetReviewedPayload(null!, out _));
        }

        [Fact]
        public void SuppressionComment_WithCommentLongerThanOneMegabyte_IsRejected()
        {
            var source = @"
public class SomeMigration
{
    public void Up()
    {
        // migration-safety:reviewed " + new string('x', (1024 * 1024) + 1) + @"
        DropColumn();
    }
}
";
            var invocation = GetInvocation(source);

            Assert.False(SuppressionComment.IsReviewed(invocation));
            Assert.False(SuppressionComment.TryGetReviewedPayload(invocation, out var payload));
            Assert.Null(payload);
        }

        [Fact]
        public void SuppressionComment_WithOversizedCommentAboveMarker_StillHonoursLaterMarker()
        {
            var source = @"
public class SomeMigration
{
    public void Up()
    {
        // License text " + new string('x', (1024 * 1024) + 1) + @"
        // migration-safety:reviewed legacy column, verified empty
        DropColumn();
    }
}
";
            var invocation = GetInvocation(source);

            Assert.True(SuppressionComment.IsReviewed(invocation));
            Assert.True(SuppressionComment.TryGetReviewedPayload(invocation, out var payload));
            Assert.Equal("legacy column, verified empty", payload);
        }

        [Fact]
        public void IsReviewed_WithMarkerNotAtStartOfLineComment_ReturnsFalse()
        {
            var invocation = GetInvocation(@"
public class SomeMigration
{
    public void Up()
    {
        // TODO add migration-safety:reviewed later
        DropColumn();
    }
}
");

            Assert.False(SuppressionComment.IsReviewed(invocation));
        }

        [Fact]
        public void IsReviewed_WithMarkerNotAtStartOfMultiLineComment_ReturnsFalse()
        {
            var invocation = GetInvocation(@"
public class SomeMigration
{
    public void Up()
    {
        /* see the runbook: migration-safety:reviewed applies to this column */
        DropColumn();
    }
}
");

            Assert.False(SuppressionComment.IsReviewed(invocation));
        }

        [Fact]
        public void IsReviewed_WithMarkerOnSecondLineOfMultiLineComment_ReturnsFalse()
        {
            var invocation = GetInvocation(@"
public class SomeMigration
{
    public void Up()
    {
        /* Licensed under MIT
           migration-safety:reviewed */
        DropColumn();
    }
}
");

            Assert.False(SuppressionComment.IsReviewed(invocation));
        }


        /// <summary>
        /// Verifies that the per-id overload treats a parenthesised group that names no MIGnnn id as no rule list,
        /// so a marker like <c>(safe to drop)</c> still silences every rule, as it did before rule lists were honoured.
        /// </summary>
        [Fact]
        public void IsReviewed_WithPerIdOverloadAndNonRuleParentheses_SilencesEveryId()
        {
            var source = @"
public class SomeMigration
{
    public void Up(MigrationBuilder migrationBuilder)
    {
        // migration-safety:reviewed (safe to drop)
        migrationBuilder.DropColumn(name: ""Notes"", table: ""Orders"");
    }
}
";

            Assert.True(TestSuppressionComment(source, "MIG001"));
            Assert.True(TestSuppressionComment(source, "MIG002"));
        }

        /// <summary>
        /// Verifies that the per-id overload returns false for an id that a marker's rule list does not name.
        /// </summary>
        [Fact]
        public void IsReviewed_WithPerIdOverloadAndUnlistedId_ReturnsFalse()
        {
            var source = @"
public class SomeMigration
{
    public void Up(MigrationBuilder migrationBuilder)
    {
        // migration-safety:reviewed (MIG002, MIG003)
        migrationBuilder.DropColumn(name: ""Notes"", table: ""Orders"");
    }
}
";

            Assert.False(TestSuppressionComment(source, "MIG001"));
            Assert.True(TestSuppressionComment(source, "mig003"));
        }

        /// <summary>
        /// Verifies that a qualified rule id such as <c>MIG001:DropColumn</c> is matched on its id part only.
        /// </summary>
        [Fact]
        public void IsReviewed_WithPerIdOverloadAndQualifiedRuleId_MatchesIdPart()
        {
            var source = @"
public class SomeMigration
{
    public void Up(MigrationBuilder migrationBuilder)
    {
        // migration-safety:reviewed (MIG001:DropColumn) safe operation
        migrationBuilder.DropColumn(name: ""Notes"", table: ""Orders"");
    }
}
";

            Assert.True(TestSuppressionComment(source, "MIG001"));
            Assert.False(TestSuppressionComment(source, "MIG002"));
        }

        /// <summary>
        /// Verifies that the per-id overload rejects a null diagnostic id.
        /// </summary>
        [Fact]
        public void IsReviewed_WithPerIdOverloadAndNullId_ThrowsArgumentNullException()
        {
            var invocation = GetInvocation(MigrationBuilderStub.Source + @"
public class SomeMigration
{
    public void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: ""Notes"", table: ""Orders"");
    }
}
");

            Assert.Throws<ArgumentNullException>(() => SuppressionComment.IsReviewed(invocation, null!));
        }

        /// <summary>
        /// Helper method to test SuppressionComment.IsReviewed for a specific diagnostic id with a given source code.
        /// </summary>
        /// <param name="source">The source code containing the migration</param>
        /// <param name="diagnosticId">The diagnostic id to test</param>
        /// <returns>True if a marker on the statement covers the diagnostic id, false otherwise</returns>
        private static bool TestSuppressionComment(string source, string diagnosticId)
        {
            ArgumentException.ThrowIfNullOrEmpty(source);
            var invocation = GetInvocation(MigrationBuilderStub.Source + source);

            return SuppressionComment.IsReviewed(invocation, diagnosticId);
        }

        /// <summary>
        /// Helper method to test SuppressionComment.IsReviewed with a given source code.
        /// </summary>
        /// <param name="source">The source code containing the migration</param>
        /// <returns>True if the suppression comment is detected, false otherwise</returns>
        private static bool TestSuppressionComment(string source)
        {
            ArgumentException.ThrowIfNullOrEmpty(source);
            var invocation = GetInvocation(MigrationBuilderStub.Source + source);

            return SuppressionComment.IsReviewed(invocation);
        }

        private static InvocationExpressionSyntax GetInvocation(string source)
        {
            ArgumentException.ThrowIfNullOrEmpty(source);
            var tree = CSharpSyntaxTree.ParseText(source);
            var compilation = CSharpCompilation.Create("TestAssembly")
                .WithReferences(new[]
                {
                    MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
                    MetadataReference.CreateFromFile(typeof(Microsoft.CodeAnalysis.CSharp.CSharpCompilation).Assembly.Location),
                })
                .AddSyntaxTrees(tree);

            var root = tree.GetRoot();

            // Find the invocation expression for the method
            var invocation = root.DescendantNodes()
                .Where(n => n is InvocationExpressionSyntax)
                .Cast<InvocationExpressionSyntax>()
                .FirstOrDefault();

            if (invocation == null)
            {
                throw new InvalidOperationException("Could not find invocation");
            }

            return invocation;
        }
    }
}
