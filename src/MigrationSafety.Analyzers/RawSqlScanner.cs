using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace MigrationSafety.Analyzers
{
    /// <summary>
    /// Keyword-level scan of the raw SQL passed to <c>migrationBuilder.Sql(...)</c>. It is not a SQL parser:
    /// comments are removed (quoted text is respected so <c>'--'</c> is not a comment), the remainder is split
    /// on <c>;</c>, and each statement is matched against a few destructive or lock-heavy shapes.
    /// Quoted text is kept, so a keyword inside a string literal still matches.
    /// </summary>
    internal static class RawSqlScanner
    {
        private static readonly Regex DropTablePattern = new Regex(
            @"\bDROP\s+TABLE\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex DropColumnPattern = new Regex(
            @"\bDROP\s+COLUMN\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // Requires whitespace and a name after TRUNCATE so the MySQL numeric function TRUNCATE(x, n) is not matched.
        private static readonly Regex TruncatePattern = new Regex(
            @"\bTRUNCATE\s+[\w\[""]", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex CreateIndexPattern = new Regex(
            @"\bCREATE\s+(?:UNIQUE\s+)?(?:CLUSTERED\s+|NONCLUSTERED\s+)?INDEX\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // PostgreSQL puts CONCURRENTLY after INDEX; SQL Server puts ONLINE = ON in the WITH clause.
        private static readonly Regex OnlineIndexPattern = new Regex(
            @"\bCONCURRENTLY\b|\bONLINE\s*=\s*ON\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// Describes each destructive or lock-heavy statement shape found in <paramref name="sql"/>.
        /// </summary>
        /// <param name="sql">The SQL text. Comments are ignored; string literal contents are scanned as written.</param>
        /// <returns>
        /// The distinct findings in order of first appearance, such as <c>DROP TABLE</c>. Empty when none match.
        /// </returns>
        internal static IReadOnlyList<string> FindDestructiveStatements(string sql)
        {
            var findings = new List<string>();
            if (string.IsNullOrWhiteSpace(sql))
            {
                return findings;
            }

            foreach (var statement in StripComments(sql).Split(';'))
            {
                AddIfMatch(findings, DropTablePattern.IsMatch(statement), "DROP TABLE");
                AddIfMatch(findings, DropColumnPattern.IsMatch(statement), "DROP COLUMN");
                AddIfMatch(findings, TruncatePattern.IsMatch(statement), "TRUNCATE");
                AddIfMatch(
                    findings,
                    CreateIndexPattern.IsMatch(statement) && !OnlineIndexPattern.IsMatch(statement),
                    "CREATE INDEX without CONCURRENTLY/ONLINE");
            }

            return findings;
        }

        private static void AddIfMatch(List<string> findings, bool matched, string finding)
        {
            if (matched && !findings.Contains(finding))
            {
                findings.Add(finding);
            }
        }

        /// <summary>
        /// Replaces <c>-- line</c> and <c>/* block */</c> comments with a space, leaving quoted text untouched.
        /// An unterminated block comment runs to the end of the input.
        /// </summary>
        private static string StripComments(string sql)
        {
            var result = new StringBuilder(sql.Length);
            char quote = '\0';

            for (int i = 0; i < sql.Length; i++)
            {
                char c = sql[i];
                char next = i + 1 < sql.Length ? sql[i + 1] : '\0';

                if (quote != '\0')
                {
                    // A doubled quote ('') toggles out and back in, so simple toggling handles escapes.
                    if (c == quote)
                    {
                        quote = '\0';
                    }

                    result.Append(c);
                }
                else if (c == '\'' || c == '"')
                {
                    quote = c;
                    result.Append(c);
                }
                else if (c == '-' && next == '-')
                {
                    int end = sql.IndexOf('\n', i);
                    if (end < 0)
                    {
                        break;
                    }

                    result.Append(' ');
                    i = end;
                }
                else if (c == '/' && next == '*')
                {
                    int end = sql.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    if (end < 0)
                    {
                        break;
                    }

                    result.Append(' ');
                    i = end + 1;
                }
                else
                {
                    result.Append(c);
                }
            }

            return result.ToString();
        }
    }
}
