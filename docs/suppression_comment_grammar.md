# Suppression Comment Grammar

## Overview

The `SuppressionComment.IsReviewed()` method uses a tolerant parser to detect the `migration-safety:reviewed` marker in leading comments. This parser is intentionally designed to survive code formatting tools (dotnet format, Rider), extra whitespace, comment style changes, or hand-edited comments.

## Accepted Grammar

The parser accepts the following grammar (case-insensitive, whitespace-tolerant):

```
comment = single_line_comment | multi_line_comment

single_line_comment = "//" <content>
multi_line_comment = "/*" <content> "*/"

content = marker_prefix marker_suffix?

marker_prefix = "migration" whitespace "-"? whitespace "safety" whitespace ":" whitespace "reviewed"

marker_suffix = "(" <any_text> ")" <any_text>? | <any_text>

whitespace = <one_or_more_whitespace_characters>
any_text = <any_character_sequence>
```

## Examples of Accepted Formats

### Standard Formats
- `// migration-safety:reviewed safe to drop`
- `/* migration-safety:reviewed safe to drop */`


### Whitespace Variations (tolerated)
- `// migration-safety : reviewed safe to drop` (space around colon)
- `// migration-safety: reviewed safe to drop` (space after colon)
- `//    migration-safety   :   reviewed   (MIG001)   safe to drop` (multiple spaces)
- `//\tmigration-safety:\treviewed safe to drop` (tabs)

### Case Variations (tolerated)
- `// MIGRATION-SAFETY:REVIEWED safe to drop` (uppercase)
- `// Migration-Safety:Reviewed safe to drop` (mixed case)
- `// mIgRaTiOn-sAfEtY:rEvIeWeD safe to drop` (random case)

### With Diagnostic IDs (tolerated)
- `// migration-safety:reviewed (MIG001) TODO: document why this is safe`
- `// migration-safety:reviewed (MIG001:DropColumn) safe operation`
- `// migration-safety:reviewed (MIG001:DropColumn) reviewed by Alice on 2024-01-15`

### Multi-line Comments (tolerated)
- `/* migration-safety:reviewed safe to drop */`
- `/* MIGRATION-SAFETY : REVIEWED (mig001) */`
- `/* migration-safety:reviewed (MIG001) TODO: document */`

### With Additional Text (tolerated)
- `// migration-safety:reviewed reviewed by Alice on 2024-01-15`
- `// migration-safety:reviewed safe to drop column Notes`
- `// migration-safety:reviewed (MIG001) reviewed by Bob, 2024-01-15`

## Rule Lists (per-rule suppression)

The optional parenthesised group after `reviewed` names the diagnostic ids the marker covers:

- Tokens are separated by commas and/or whitespace: `(MIG001, MIG003)`, `(MIG001 MIG003)`.
- Each token is a diagnostic id (`MIG` followed by three digits), optionally followed by `:Qualifier`. The qualifier is ignored: `(MIG001:DropColumn)` covers `MIG001`.
- Ids are matched case-insensitively: `(mig001, MIG003)` is valid.
- A marker with a rule list covers only the ids it names. Other rules flagged on the same statement still report.
- A marker without a rule list covers every rule on the statement.
- A parenthesised group that names no `MIGnnn` token, such as `(safe to drop)`, is not a rule list and also covers every rule. This keeps markers written before rule lists existed working unchanged.
- A statement is covered for an id when any of its markers covers that id.

| Marker | `MIG001` (DropColumn) | `MIG002` (CreateIndex) | `MIG003` (AlterColumn narrowing) |
|--------|-----------------------|------------------------|----------------------------------|
| `// migration-safety:reviewed (MIG001) ...` | silenced | reported | reported |
| `// migration-safety:reviewed (mig001, MIG003) ...` | silenced | reported | silenced |
| `// migration-safety:reviewed ...` (no list) | silenced | silenced | silenced |
| `// migration-safety:reviewed (safe to drop)` | silenced | silenced | silenced |

The analyzer evaluates the marker once per reported diagnostic, using that diagnostic's id, so a marker for one rule never hides another.

## Examples of Rejected Formats

### Wrong Marker Text
- `// migration-safety:approved safe to drop` ❌ (must contain "reviewed")
- `// migration-safety:review safe to drop` ❌ (misspelled "reviewed")
- `// safety:reviewed` ❌ (missing "migration-")

### Not in Leading Trivia
- `migrationBuilder.DropColumn(...); // migration-safety:reviewed` ❌ (trailing comment, not leading)

### Marker Not at the Start of the Comment
- `// TODO add migration-safety:reviewed later` ❌ (marker must be the first text in the comment)
- `/* see migration-safety:reviewed in the runbook */` ❌

### Missing Marker
- No comment at all ❌
- Comment without the marker ❌

## Implementation Details

The parser uses:
1. **Regex-based matching**: A case-insensitive regex pattern with whitespace tolerance
2. **Comment extraction**: Proper handling of both `//` and `/* */` comment syntax
3. **Leading and same-line trailing trivia**: Checks comments in the leading and trailing trivia of the enclosing statement
4. **Per-id check**: `SuppressionComment.IsReviewed(node, diagnosticId)` reads the rule list (see above); `IsReviewed(node)` ignores it and reports whether any marker is present

## Regex Pattern

```csharp
private static readonly Regex MarkerPattern = new Regex(
    @"^migration\s*-?\s*safety\s*:\s*reviewed\s*(?<rules>\([^)]*\))?\s*(?<payload>.*)",
    RegexOptions.IgnoreCase | RegexOptions.Compiled);
```

The `^` anchor applies to the trimmed comment content (without `//` or `/* */`), so the marker must be the first text in the comment.

This pattern matches:
- `migration` followed by optional whitespace, optional hyphen, optional whitespace
- `safety` followed by optional whitespace, colon, optional whitespace
- `reviewed` followed by optional whitespace
- Optional parentheses with any content
- Optional trailing text

## Round-Trip Guarantee

The parser is designed to handle comments generated by the `MarkReviewedCodeFixProvider` even after formatting perturbations:

```csharp
// migration-safety:reviewed (MIG001) TODO: document why this is safe
```

This format will be correctly parsed even if:
- dotnet format adds extra spaces: `//    migration-safety   :   reviewed   (MIG001)   TODO: document...`
- Rider reformats it: `/* MIGRATION-SAFETY : REVIEWED (mig001) TODO: document... */`
- A developer manually edits it with different casing or spacing

## Testing

See `SuppressionCommentTests.cs` for comprehensive test coverage including:
- Case variations (uppercase, lowercase, mixed case)
- Whitespace variations (spaces, tabs, multiple spaces)
- Comment style variations (single-line vs multi-line)
- Diagnostic ID formats
- Trailing text formats
- Negative tests (wrong markers, missing markers)
- Round-trip tests with formatting drift

## Related Components

- **Writer**: `MarkReviewedCodeFixProvider` (generates comments in format: `// migration-safety:reviewed (MIG001) TODO: document why this is safe`)
- **Reader**: `SuppressionComment.IsReviewed(node, diagnosticId)` used by `MigrationSafetyAnalyzer` (parses comments with tolerance for formatting drift)
- **Contract**: The marker text `migration-safety:reviewed` must be present in leading comments

## Migration Safety Analyzer

This tolerant parsing ensures that suppression comments survive:
- Code formatting tools (dotnet format, Rider, Visual Studio)
- Manual editing by developers
- Different coding styles and conventions
- Review processes where comments may be reformatted

The analyzer can then reliably detect reviewed operations even when the code has been reformatted.
