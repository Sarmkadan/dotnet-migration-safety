using System;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace MigrationSafety.Analyzers.Tests
{
    /// <summary>
    /// Covers <see cref="ReviewRecordSerializer"/>: round-trips, payloads that would break a comment
    /// they are embedded in, malformed input, culture-invariant dates, and extraction of the payload
    /// from a real suppression comment via <see cref="SuppressionComment.TryGetReviewedPayload"/>.
    /// </summary>
    public class ReviewRecordSerializerTests
    {
        private static readonly DateTime ReviewDate = new DateTime(2026, 7, 22, 13, 5, 9, DateTimeKind.Utc).AddTicks(1234567);

        private static ReviewRecord CreateRecord(string reviewer = "alice", string migrationFile = "20260722_DropNotes.cs") =>
            new ReviewRecord("MIG001", reviewer, ReviewDate, migrationFile);

        /// <summary>
        /// Serializing and deserializing a record yields an equal record with every field preserved.
        /// </summary>
        [Fact]
        public void RoundTrip_PreservesAllFields()
        {
            var record = CreateRecord();

            var json = ReviewRecordSerializer.Serialize(record);
            var result = ReviewRecordSerializer.Deserialize(json);

            Assert.Equal(record, result);
            Assert.Equal("MIG001", result.RuleId);
            Assert.Equal("alice", result.Reviewer);
            Assert.Equal(ReviewDate, result.DateUtc);
            Assert.Equal("20260722_DropNotes.cs", result.MigrationFile);
            Assert.Equal(ReviewRecord.CurrentSchemaVersion, result.SchemaVersion);
        }

        /// <summary>
        /// Reviewer names containing quotes, backslashes, newlines, and the block-comment terminator
        /// round-trip unchanged.
        /// </summary>
        [Theory]
        [InlineData("ops */ team")]
        [InlineData("*/")]
        [InlineData("/* nested")]
        [InlineData("a\\b\"c")]
        [InlineData("line one\nline two")]
        [InlineData("carriage\r\nreturn")]
        [InlineData("tab\tseparated")]
        public void RoundTrip_WithSpecialCharactersInReviewer_PreservesValue(string reviewer)
        {
            var record = CreateRecord(reviewer: reviewer);

            var result = ReviewRecordSerializer.Deserialize(ReviewRecordSerializer.Serialize(record));

            Assert.Equal(reviewer, result.Reviewer);
            Assert.Equal(record, result);
        }

        /// <summary>
        /// A payload must never contain a block-comment terminator or a line break, because it may be
        /// embedded in a <c>/* */</c> or <c>//</c> comment and either would end that comment early.
        /// </summary>
        [Theory]
        [InlineData("ops */ team")]
        [InlineData("*/")]
        [InlineData("line one\nline two")]
        [InlineData("carriage\r\nreturn")]
        public void Serialize_PayloadContainsNoCommentTerminatorOrLineBreak(string reviewer)
        {
            var json = ReviewRecordSerializer.Serialize(CreateRecord(reviewer: reviewer));

            Assert.DoesNotContain("*/", json);
            Assert.DoesNotContain("\n", json);
            Assert.DoesNotContain("\r", json);
        }

        /// <summary>
        /// Non-ASCII reviewer names (Cyrillic, CJK, accented Latin, and a supplementary-plane emoji)
        /// round-trip unchanged.
        /// </summary>
        [Theory]
        [InlineData("Олена Коваленко")]
        [InlineData("李雷")]
        [InlineData("Zoë Ångström")]
        [InlineData("reviewer 🛡️")]
        public void RoundTrip_WithNonAsciiReviewer_PreservesValue(string reviewer)
        {
            var record = CreateRecord(reviewer: reviewer);

            var result = ReviewRecordSerializer.Deserialize(ReviewRecordSerializer.Serialize(record));

            Assert.Equal(reviewer, result.Reviewer);
            Assert.Equal(record, result);
        }

        /// <summary>
        /// Malformed, incomplete, or wrongly typed payloads make <see cref="ReviewRecordSerializer.TryDeserialize"/>
        /// return false and never throw.
        /// </summary>
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("not json")]
        [InlineData("{")]
        [InlineData("[]")]
        [InlineData("null")]
        [InlineData("42")]
        [InlineData("{\"ruleId\":\"MIG001\"")]
        [InlineData("{\"ruleId\":\"MIG001\",\"reviewer\":\"alice\",\"dateUtc\":\"2026-07-22T13:05:09Z\",\"migrationFile\":\"f.cs\"} trailing")]
        [InlineData("{\"ruleId\":\"MIG001\",\"reviewer\":\"alice\",\"dateUtc\":\"not-a-date\",\"migrationFile\":\"f.cs\"}")]
        [InlineData("{\"ruleId\":\"MIG001\",\"reviewer\":\"alice\",\"dateUtc\":\"2026-07-22T13:05:09Z\"}")]
        [InlineData("{\"ruleId\":\"\",\"reviewer\":\"alice\",\"dateUtc\":\"2026-07-22T13:05:09Z\",\"migrationFile\":\"f.cs\"}")]
        [InlineData("{\"ruleId\":\"MIG001\",\"reviewer\":5,\"dateUtc\":\"2026-07-22T13:05:09Z\",\"migrationFile\":\"f.cs\"}")]
        [InlineData("{\"ruleId\":\"MIG001\",\"reviewer\":\"alice\",\"dateUtc\":\"2026-07-22T13:05:09Z\",\"migrationFile\":\"f.cs\",\"schemaVersion\":\"one\"}")]
        [InlineData("{\"ruleId\":\"MIG001\",\"reviewer\":\"alice\",\"dateUtc\":\"2026-07-22T13:05:09Z\",\"migrationFile\":\"f.cs\",\"schemaVersion\":99999999999999}")]
        public void TryDeserialize_WithMalformedPayload_ReturnsFalse(string? json)
        {
            var succeeded = ReviewRecordSerializer.TryDeserialize(json, out var record);

            Assert.False(succeeded);
            Assert.Null(record);
        }

        /// <summary>
        /// Every proper prefix of a valid payload (a truncated comment) is rejected without throwing.
        /// </summary>
        [Fact]
        public void TryDeserialize_WithEveryTruncatedPrefix_ReturnsFalse()
        {
            var json = ReviewRecordSerializer.Serialize(CreateRecord(reviewer: "ops */ 李雷"));

            for (var length = 0; length < json.Length; length++)
            {
                var prefix = json.Substring(0, length);

                Assert.False(ReviewRecordSerializer.TryDeserialize(prefix, out var record), "prefix length " + length);
                Assert.Null(record);
            }
        }

        /// <summary>
        /// Deserializing a malformed payload with the throwing overload raises <see cref="System.Text.Json.JsonException"/>
        /// rather than an unhandled internal exception.
        /// </summary>
        [Fact]
        public void Deserialize_WithTruncatedPayload_ThrowsJsonException()
        {
            var json = ReviewRecordSerializer.Serialize(CreateRecord());
            var truncated = json.Substring(0, json.Length - 5);

            Assert.Throws<System.Text.Json.JsonException>(() => ReviewRecordSerializer.Deserialize(truncated));
        }

        /// <summary>
        /// A payload nested deeper than the configured limit is rejected rather than overflowing the stack.
        /// </summary>
        [Fact]
        public void TryDeserialize_WithDeeplyNestedPayload_ReturnsFalse()
        {
            var nested = new string('[', 200) + new string(']', 200);

            Assert.False(ReviewRecordSerializer.TryDeserialize(nested, out var record));
            Assert.Null(record);
        }

        /// <summary>
        /// A payload over the size limit is rejected.
        /// </summary>
        [Fact]
        public void TryDeserialize_WithOversizedPayload_ReturnsFalse()
        {
            var oversized = "{\"reviewer\":\"" + new string('x', 9 * 1024) + "\"}";

            Assert.False(ReviewRecordSerializer.TryDeserialize(oversized, out var record));
            Assert.Null(record);
        }

        /// <summary>
        /// The date is written with the culture-invariant round-trip format even when the current culture
        /// would format it differently (German uses dots, Turkish has its own casing rules).
        /// </summary>
        [Theory]
        [InlineData("de-DE")]
        [InlineData("tr-TR")]
        public void Serialize_UnderNonInvariantCulture_WritesInvariantDate(string cultureName)
        {
            RunInCulture(cultureName, () =>
            {
                var json = ReviewRecordSerializer.Serialize(CreateRecord());

                Assert.Contains("\"dateUtc\":\"2026-07-22T13:05:09.1234567Z\"", json);
            });
        }

        /// <summary>
        /// A payload written under one culture deserializes to the same instant under another, and the
        /// round trip under a non-invariant culture yields an equal record.
        /// </summary>
        [Theory]
        [InlineData("de-DE")]
        [InlineData("tr-TR")]
        public void RoundTrip_UnderNonInvariantCulture_PreservesDate(string cultureName)
        {
            var record = CreateRecord();
            var invariantJson = ReviewRecordSerializer.Serialize(record);

            RunInCulture(cultureName, () =>
            {
                var fromLocalWrite = ReviewRecordSerializer.Deserialize(ReviewRecordSerializer.Serialize(record));
                var fromInvariantWrite = ReviewRecordSerializer.Deserialize(invariantJson);

                Assert.Equal(record, fromLocalWrite);
                Assert.Equal(record, fromInvariantWrite);
                Assert.Equal(ReviewDate, fromInvariantWrite.DateUtc);
            });
        }

        /// <summary>
        /// A payload embedded in a line comment after the marker is extracted by
        /// <see cref="SuppressionComment.TryGetReviewedPayload"/> and deserializes back to the original record.
        /// </summary>
        [Fact]
        public void TryGetReviewedPayload_FromLineComment_RoundTripsRecord()
        {
            var record = CreateRecord(reviewer: "Олена ops */ team");
            var json = ReviewRecordSerializer.Serialize(record);

            var statement = ParseDropColumnStatement("// migration-safety:reviewed (MIG001) " + json);

            Assert.True(SuppressionComment.TryGetReviewedPayload(statement, out var payload));
            Assert.Equal(json, payload);
            Assert.True(ReviewRecordSerializer.TryDeserialize(payload, out var extracted));
            Assert.Equal(record, extracted);
        }

        /// <summary>
        /// A payload embedded in a block comment is extracted intact: the serializer's escaping keeps the
        /// reviewer's <c>*/</c> from closing the comment early.
        /// </summary>
        [Fact]
        public void TryGetReviewedPayload_FromBlockComment_RoundTripsRecordWithCommentTerminatorInReviewer()
        {
            var record = CreateRecord(reviewer: "ops */ team");
            var json = ReviewRecordSerializer.Serialize(record);

            var statement = ParseDropColumnStatement("/* migration-safety:reviewed (MIG001) " + json + " */");

            Assert.True(SuppressionComment.TryGetReviewedPayload(statement, out var payload));
            Assert.Equal(json, payload);
            Assert.True(ReviewRecordSerializer.TryDeserialize(payload, out var extracted));
            Assert.Equal(record, extracted);
        }

        /// <summary>
        /// Runs <paramref name="action"/> with the current and UI culture switched to
        /// <paramref name="cultureName"/>, restoring the previous cultures afterwards.
        /// </summary>
        /// <param name="cultureName">An IETF culture name such as <c>de-DE</c>.</param>
        /// <param name="action">The work to run under that culture.</param>
        private static void RunInCulture(string cultureName, Action action)
        {
            // RS1035 bans CurrentCulture for analyzer code. This is test code that deliberately
            // exercises the serializer under a non-invariant culture, the same exception TestEnvironment makes.
#pragma warning disable RS1035
            var previous = CultureInfo.CurrentCulture;
            var previousUi = CultureInfo.CurrentUICulture;
            try
            {
                var culture = new CultureInfo(cultureName);
                CultureInfo.CurrentCulture = culture;
                CultureInfo.CurrentUICulture = culture;

                Assert.Equal(cultureName, CultureInfo.CurrentCulture.Name);
                action();
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
                CultureInfo.CurrentUICulture = previousUi;
            }
#pragma warning restore RS1035
        }

        /// <summary>
        /// Parses a <c>DropColumn</c> call preceded by the given comment, so the comment becomes leading
        /// trivia of the statement that <see cref="SuppressionComment"/> inspects.
        /// </summary>
        private static SyntaxNode ParseDropColumnStatement(string commentText)
        {
            var source = "class C { void M(object migrationBuilder) {\n" +
                         commentText + "\n" +
                         "migrationBuilder.DropColumn();\n" +
                         "} }";
            var tree = CSharpSyntaxTree.ParseText(source);
            return tree.GetRoot()
                .DescendantNodes()
                .OfType<InvocationExpressionSyntax>()
                .First();
        }
    }
}
