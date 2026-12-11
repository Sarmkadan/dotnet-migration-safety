using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;

namespace MigrationSafety.Analyzers.Tests
{
    /// <summary>
    /// Thin wrappers over the Roslyn testing harness that inject the MigrationBuilder stub in
    /// front of the sample source and expose the small surface the tests actually use.
    /// </summary>
    internal static class Verify
    {
        internal static DiagnosticResult Diagnostic(Microsoft.CodeAnalysis.DiagnosticDescriptor descriptor)
            => new DiagnosticResult(descriptor);

        internal static async Task AnalyzerAsync(string source, params DiagnosticResult[] expected)
        {
            var test = new CSharpAnalyzerTest<MigrationSafetyAnalyzer, DefaultVerifier>
            {
                TestCode = source,
            };
            test.TestState.Sources.Add(("MigrationBuilderStub.cs", MigrationBuilderStub.Source));
            test.ExpectedDiagnostics.AddRange(expected);
            await test.RunAsync(CancellationToken.None);
        }

        /// <summary>
        /// Runs the analyzer over two source files compiled together, for cases such as a partial class split across files.
        /// </summary>
        internal static async Task AnalyzerAsync(string source, string additionalSource, params DiagnosticResult[] expected)
        {
            var test = new CSharpAnalyzerTest<MigrationSafetyAnalyzer, DefaultVerifier>
            {
                TestCode = source,
            };
            test.TestState.Sources.Add(("MigrationBuilderStub.cs", MigrationBuilderStub.Source));
            test.TestState.Sources.Add(("Additional.cs", additionalSource));
            test.ExpectedDiagnostics.AddRange(expected);
            await test.RunAsync(CancellationToken.None);
        }

        /// <summary>
        /// Runs the analyzer with an <c>.editorconfig</c> at the root of the test project, for options such as
        /// <c>mig_safety.analyze_down</c>.
        /// </summary>
        internal static async Task AnalyzerWithEditorConfigAsync(string source, string editorConfig, params DiagnosticResult[] expected)
        {
            var test = new CSharpAnalyzerTest<MigrationSafetyAnalyzer, DefaultVerifier>
            {
                TestCode = source,
            };
            test.TestState.Sources.Add(("MigrationBuilderStub.cs", MigrationBuilderStub.Source));
            test.TestState.AnalyzerConfigFiles.Add(("/.editorconfig", editorConfig));
            test.ExpectedDiagnostics.AddRange(expected);
            await test.RunAsync(CancellationToken.None);
        }

        internal static async Task CodeFixAsync(string source, string fixedSource, int codeActionIndex = 0, params DiagnosticResult[] expected)
        {
            var test = new CSharpCodeFixTest<MigrationSafetyAnalyzer, MarkReviewedCodeFixProvider, DefaultVerifier>
            {
                TestCode = source,
                FixedCode = fixedSource,
                CodeActionIndex = codeActionIndex,
            };
            test.TestState.Sources.Add(("MigrationBuilderStub.cs", MigrationBuilderStub.Source));
            test.FixedState.Sources.Add(("MigrationBuilderStub.cs", MigrationBuilderStub.Source));
            test.ExpectedDiagnostics.AddRange(expected);
            await test.RunAsync(CancellationToken.None);
        }
    }
}
