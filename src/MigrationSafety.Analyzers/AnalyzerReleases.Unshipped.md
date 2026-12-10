; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|---------------------------------------
MIG004  | MigrationSafety | Warning | DropTable is destructive
MIG007  | MigrationSafety | Info | RenameTable breaks rolling deploys
