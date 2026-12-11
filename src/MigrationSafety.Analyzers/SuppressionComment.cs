using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace MigrationSafety.Analyzers
{
    /// <summary>
    /// The analyzer honours an inline opt-out so a human who has genuinely reviewed a risky
    /// operation can silence it without a global suppression. The marker lives as a leading
    /// comment on the statement that contains the call, or as a trailing comment on the same line.
    ///
    /// The parser is intentionally tolerant of formatting drift to survive code formatting tools
    /// (dotnet format, Rider), extra whitespace, comment style changes, or hand-edited comments.
    ///
    /// Accepted grammar (case-insensitive, whitespace-tolerant):
    /// <list type="bullet">
    /// <item><c>// migration-safety:reviewed</c> followed by any text; the marker must be the first text in the comment</item>
    /// <item><c>/* migration-safety:reviewed ... */</c> containing any text; the marker must be the first text in the comment</item>
    /// <item>Any whitespace variations around colons, parentheses, and keywords</item>
    /// <item>Trailing text such as reviewer names, dates, or additional notes</item>
    /// </list>
    ///
    /// Examples of accepted formats:
    /// <code>
    /// // migration-safety:reviewed safe to drop
    /// // migration-safety : reviewed safe to drop
    /// // migration-safety:reviewed (MIG001) TODO: document why this is safe
    /// /* migration-safety:reviewed */
    /// /* MIGRATION-SAFETY : REVIEWED (mig001) */
    /// // migration-safety:reviewed reviewed by Alice on 2024-01-15
    /// </code>
    /// </summary>
    public static class SuppressionComment
    {
        /// <summary>
        /// The suppression marker text that must appear in the comment.
        /// </summary>
        public const string Marker = "migration-safety:reviewed";

        // Case-insensitive, whitespace-tolerant regex pattern for the marker
        // Anchored at the start of the comment content: the marker must lead the comment.
        // Allows: optional whitespace around colon, optional parentheses with content, any trailing text
        private static readonly Regex MarkerPattern = new Regex(
            @"^migration\s*-?\s*safety\s*:\s*reviewed\s*(?<rules>\([^)]*\))?\s*(?<payload>.*)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // A diagnostic id as written in a rule list, e.g. MIG001. Matched against the part before any ':'.
        private static readonly Regex RuleIdPattern = new Regex(
            @"^MIG\d{3}$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // Separates tokens inside a rule list: commas and/or whitespace.
        private static readonly Regex RuleSeparatorPattern = new Regex(
            @"[\s,]+",
            RegexOptions.Compiled);

        /// <summary>
        /// Determines whether the statement containing the specified syntax node has a leading or
        /// same-line trailing comment containing the migration-safety review marker.
        /// </summary>
        /// <param name="node">The syntax node to check for a suppression comment.</param>
        /// <returns>
        /// <see langword="true" /> if the enclosing statement has a leading or trailing comment
        /// containing the migration-safety:reviewed marker; otherwise, <see langword="false" />.
        /// </returns>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="node" /> is <see langword="null" />.
        /// </exception>
        public static bool IsReviewed(SyntaxNode node)
        {
            if (node == null)
            {
                throw new ArgumentNullException(nameof(node));
            }

            var statement = node.FirstAncestorOrSelf<StatementSyntax>();
            return statement != null && TryFindMarker(statement, out _);
        }

        /// <summary>
        /// Determines whether the statement containing <paramref name="node"/> carries a review marker
        /// that covers the given diagnostic id. A marker without a rule-id list covers every id; a marker
        /// whose parenthesised list names diagnostic ids (such as <c>(MIG001, MIG003)</c>) covers only
        /// the ids it names. A parenthesised group that names no <c>MIGnnn</c> id is not a rule list and
        /// is treated as no list.
        /// </summary>
        /// <param name="node">The syntax node whose enclosing statement is inspected for a review marker.</param>
        /// <param name="diagnosticId">The diagnostic id to test, such as <c>MIG001</c>. Compared case-insensitively.</param>
        /// <returns>
        /// <see langword="true" /> if any marker on the enclosing statement covers <paramref name="diagnosticId"/>;
        /// otherwise, <see langword="false" />.
        /// </returns>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="node" /> or <paramref name="diagnosticId" /> is <see langword="null" />.
        /// </exception>
        public static bool IsReviewed(SyntaxNode node, string diagnosticId)
        {
            if (node == null)
            {
                throw new ArgumentNullException(nameof(node));
            }

            if (diagnosticId == null)
            {
                throw new ArgumentNullException(nameof(diagnosticId));
            }

            var statement = node.FirstAncestorOrSelf<StatementSyntax>();
            return statement != null &&
                   FindMarkers(statement).Any(match => MarkerCovers(match, diagnosticId));
        }

        /// <summary>
        /// Recovers the free-text payload that follows the <c>migration-safety:reviewed</c> marker
        /// (and its optional parenthesised rule-id list) in the leading comment trivia of the
        /// statement containing <paramref name="node"/>. Used by consumers that embed structured
        /// review metadata - such as a serialized review record - in that trailing text.
        /// </summary>
        /// <param name="node">The syntax node whose enclosing statement is inspected for a review marker comment.</param>
        /// <param name="payload">Receives the trimmed trailing text on success, or <see langword="null" /> on failure.</param>
        /// <returns>
        /// <see langword="true" /> if a review marker comment was found; otherwise, <see langword="false" />.
        /// </returns>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="node" /> is <see langword="null" />.
        /// </exception>
        public static bool TryGetReviewedPayload(SyntaxNode node, out string? payload)
        {
            if (node == null)
            {
                throw new ArgumentNullException(nameof(node));
            }

            var statement = node.FirstAncestorOrSelf<StatementSyntax>();
            if (statement == null)
            {
                payload = null;
                return false;
            }

            return TryFindMarker(statement, out payload);
        }

        /// <summary>
        /// Scans the comment trivia attached to <paramref name="statement"/> - leading comments first,
        /// then trailing comments on the same line - for the review marker.
        /// </summary>
        /// <param name="statement">The statement whose comment trivia is scanned.</param>
        /// <param name="payload">Receives the trimmed trailing text of the first matching comment, or <see langword="null" />.</param>
        /// <returns><see langword="true" /> if a marker comment was found; otherwise, <see langword="false" />.</returns>
        private static bool TryFindMarker(StatementSyntax statement, out string? payload)
        {
            var match = FindMarkers(statement).FirstOrDefault();
            if (match == null)
            {
                payload = null;
                return false;
            }

            payload = match.Groups["payload"].Value.Trim();
            return true;
        }

        /// <summary>
        /// Yields every marker match among the comment trivia attached to <paramref name="statement"/>,
        /// in leading-then-trailing order.
        /// </summary>
        /// <param name="statement">The statement whose comment trivia is scanned.</param>
        /// <returns>The successful marker matches; each exposes the <c>rules</c> and <c>payload</c> groups.</returns>
        private static IEnumerable<Match> FindMarkers(StatementSyntax statement)
        {
            var comments = statement.GetLeadingTrivia()
                .Concat(statement.GetTrailingTrivia())
                .Where(trivia => trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) ||
                                 trivia.IsKind(SyntaxKind.MultiLineCommentTrivia));

            foreach (var trivia in comments)
            {
                var content = ExtractCommentContent(trivia.ToString());

                // Validate input length to prevent memory exhaustion attacks. An oversized comment
                // cannot be a marker, but it must not hide a valid marker in a later comment.
                if (content.Length > InputValidation.MaxCommentLength)
                {
                    continue;
                }

                var match = MarkerPattern.Match(content);
                if (match.Success)
                {
                    yield return match;
                }
            }
        }

        /// <summary>
        /// Decides whether one marker match covers a diagnostic id.
        /// </summary>
        /// <param name="match">A match produced by <see cref="MarkerPattern"/>.</param>
        /// <param name="diagnosticId">The diagnostic id to test.</param>
        /// <returns><see langword="true" /> when the marker has no rule list or the list names <paramref name="diagnosticId"/>.</returns>
        private static bool MarkerCovers(Match match, string diagnosticId)
        {
            var ruleIds = ParseRuleIds(match.Groups["rules"].Value);
            return ruleIds.Count == 0 ||
                   ruleIds.Contains(diagnosticId, StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Extracts the diagnostic ids named in a parenthesised rule list such as <c>(MIG001, mig003:Suffix)</c>.
        /// Tokens are separated by commas or whitespace; a <c>:</c> introduces an optional qualifier that is dropped.
        /// Only tokens shaped like <c>MIG</c> followed by three digits are kept.
        /// </summary>
        /// <param name="rules">The captured group including its parentheses, or an empty string when absent.</param>
        /// <returns>The named ids as written in the comment; empty when there is no rule list.</returns>
        private static List<string> ParseRuleIds(string rules)
        {
            var ids = new List<string>();
            if (rules.Length == 0)
            {
                return ids;
            }

            var inner = rules.Trim('(', ')');
            foreach (var token in RuleSeparatorPattern.Split(inner))
            {
                var colon = token.IndexOf(':');
                var id = colon >= 0 ? token.Substring(0, colon) : token;
                if (RuleIdPattern.IsMatch(id))
                {
                    ids.Add(id);
                }
            }

            return ids;
        }

        /// <summary>
        /// Extracts the actual comment content from comment trivia, handling both single-line
        /// and multi-line comment syntax.
        /// </summary>
        /// <param name="commentText">The full comment text including // or /* */ markers.</param>
        /// <returns>The extracted content without comment delimiters.</returns>
        private static string ExtractCommentContent(string commentText)
        {
            if (string.IsNullOrEmpty(commentText))
            {
                return commentText;
            }

            // Handle single-line comments: // content
            if (commentText.StartsWith("//", StringComparison.Ordinal))
            {
                return commentText.Substring(2).Trim();
            }

            // Handle multi-line comments: /* content */
            if (commentText.StartsWith("/*", StringComparison.Ordinal) &&
                commentText.EndsWith("*/", StringComparison.Ordinal))
            {
                return commentText.Substring(2, commentText.Length - 4).Trim();
            }

            // Fallback: return as-is
            return commentText.Trim();
        }

        /// <summary>
        /// Constants for input validation to prevent ReDoS and excessive memory usage.
        /// </summary>
        private static class InputValidation
        {
            /// <summary>
            /// Maximum allowed length for comment content to prevent memory exhaustion attacks.
            /// </summary>
            public const int MaxCommentLength = 1024 * 1024; // 1 MB
        }
    }
}
