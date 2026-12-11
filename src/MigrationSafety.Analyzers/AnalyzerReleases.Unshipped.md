; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|---------------------------------------
MIG004  | MigrationSafety | Warning | DropTable is destructive
MIG005  | MigrationSafety | Warning | AddColumn non-nullable without default
MIG006  | MigrationSafety | Info | RenameColumn breaks rolling deploys
MIG007  | MigrationSafety | Info | RenameTable breaks rolling deploys
MIG008  | MigrationSafety | Warning | Raw Sql() contains a destructive or lock-heavy statement
