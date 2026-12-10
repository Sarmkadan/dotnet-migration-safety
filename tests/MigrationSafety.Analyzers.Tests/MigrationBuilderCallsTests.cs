using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;
using MigrationSafety.Analyzers;

namespace MigrationSafety.Analyzers.Tests
{
    /// <summary>
    /// Unit tests for <see cref="MigrationBuilderCalls.IsMigrationBuilderMethod"/>. The tests compile
    /// small snippets of code with Roslyn, retrieve the <see cref="IMethodSymbol"/> for the invoked
    /// method and verify that the helper correctly identifies MigrationBuilder methods and rejects
    /// identically-named methods on unrelated types.
    /// </summary>
    public class MigrationBuilderCallsTests
    {
        private static (IMethodSymbol Symbol, string Diagnostics) GetMethodSymbol(string source, string methodName)
        {
            var syntaxTree = CSharpSyntaxTree.ParseText(source);

            // Use Basic.Reference.Assemblies or collect from the runtime directory
            var runtimeDir = System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory();
            var references = new MetadataReference[]
            {
                MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
                MetadataReference.CreateFromFile(System.IO.Path.Combine(runtimeDir, "System.Runtime.dll")),
            };

            var compilation = CSharpCompilation.Create(
                assemblyName: "MigrationBuilderCallsTests_Compilation",
                syntaxTrees: new[] { syntaxTree },
                references: references,
                options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

            var diags = string.Join("\n", compilation.GetDiagnostics().Select(d => d.ToString()));

            var model = compilation.GetSemanticModel(syntaxTree);
            var invocation = syntaxTree.GetRoot()
                .DescendantNodes()
                .OfType<InvocationExpressionSyntax>()
                .First(i => i.ToString().Contains(methodName));

            var symbolInfo = model.GetSymbolInfo(invocation);
            if (symbolInfo.Symbol is IMethodSymbol method)
                return (method, diags);
            if (symbolInfo.CandidateSymbols.Length > 0)
                return (symbolInfo.CandidateSymbols[0] as IMethodSymbol, diags);
            return (null, diags);
        }

        /// <summary>
        /// Verifies that a method defined on a type named MigrationBuilder
        /// is recognised as a MigrationBuilder method.
        /// </summary>
        [Fact]
        public void MigrationBuilderMethod_is_recognized()
        {
            var source = @"
using Microsoft.EntityFrameworkCore.Migrations;
" + MigrationBuilderStub.Source + @"
public class TestClass
{
    public void Test()
    {
        var mb = new MigrationBuilder();
        mb.DropColumn(""Notes"", ""Orders"");
    }
}
";

            var (methodSymbol, diagnostics) = GetMethodSymbol(source, "DropColumn");
            Assert.True(methodSymbol != null, $"Method symbol is null. Diagnostics:\n{diagnostics}");

            bool result = MigrationBuilderCalls.IsMigrationBuilderMethod(methodSymbol);
            Assert.True(result, "DropColumn on MigrationBuilder should be recognised as a MigrationBuilder method.");
        }

        /// <summary>
        /// Verifies that a method with the same name as a MigrationBuilder operation but defined on an
        /// unrelated type is **not** recognised as a MigrationBuilder method.
        /// </summary>
        [Fact]
        public void UnrelatedMethod_is_not_recognized()
        {
            const string source = @"
public class NotABuilder
{
    public void DropColumn(string name, string table) { }
}

public class TestClass
{
    public void Test()
    {
        var nb = new NotABuilder();
        nb.DropColumn(""Notes"", ""Orders"");
    }
}
";

            var (methodSymbol, _) = GetMethodSymbol(source, "DropColumn");
            Assert.NotNull(methodSymbol);

            bool result = MigrationBuilderCalls.IsMigrationBuilderMethod(methodSymbol);
            Assert.False(result, "DropColumn on an unrelated type should not be recognised as a MigrationBuilder method.");
        }

        /// <summary>
        /// Compiles a single <c>migrationBuilder.AlterColumn(...)</c> call against the stub and returns the
        /// invocation together with the resolved method symbol.
        /// </summary>
        private static (InvocationExpressionSyntax Invocation, IMethodSymbol Method) GetAlterColumnCall(string call)
        {
            var source = @"
using Microsoft.EntityFrameworkCore.Migrations;
" + MigrationBuilderStub.Source + @"
public class TestClass
{
    public void Test()
    {
        var migrationBuilder = new MigrationBuilder();
        " + call + @"
    }
}
";
            var syntaxTree = CSharpSyntaxTree.ParseText(source);
            var runtimeDir = System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory();
            var references = new MetadataReference[]
            {
                MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
                MetadataReference.CreateFromFile(System.IO.Path.Combine(runtimeDir, "System.Runtime.dll")),
            };

            var compilation = CSharpCompilation.Create(
                assemblyName: "MigrationBuilderCallsTests_AlterColumn",
                syntaxTrees: new[] { syntaxTree },
                references: references,
                options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

            var model = compilation.GetSemanticModel(syntaxTree);
            var invocation = syntaxTree.GetRoot()
                .DescendantNodes()
                .OfType<InvocationExpressionSyntax>()
                .Single(i => i.Expression is MemberAccessExpressionSyntax m && m.Name.Identifier.ValueText == "AlterColumn");

            var method = model.GetSymbolInfo(invocation).Symbol as IMethodSymbol;
            Assert.NotNull(method);
            return (invocation, method);
        }

        /// <summary>
        /// Verifies that <see cref="MigrationBuilderCalls.GetArgument"/> resolves an argument passed by name
        /// and returns null for a parameter that was not supplied.
        /// </summary>
        [Fact]
        public void GetArgument_named_arguments_are_resolved()
        {
            var (invocation, method) = GetAlterColumnCall(
                @"migrationBuilder.AlterColumn(name: ""Status"", table: ""Orders"", nullable: false);");

            var nullable = MigrationBuilderCalls.GetArgument(invocation, method, "nullable");
            Assert.NotNull(nullable);
            Assert.Equal("false", nullable.Expression.ToString());

            Assert.Null(MigrationBuilderCalls.GetArgument(invocation, method, "maxLength"));
        }

        /// <summary>
        /// Verifies that <see cref="MigrationBuilderCalls.GetArgument"/> resolves arguments passed positionally,
        /// using the parameter's ordinal in the method signature.
        /// </summary>
        [Fact]
        public void GetArgument_positional_arguments_are_resolved()
        {
            var (invocation, method) = GetAlterColumnCall(
                @"migrationBuilder.AlterColumn(""Status"", ""Orders"", false, 50);");

            var nullable = MigrationBuilderCalls.GetArgument(invocation, method, "nullable");
            Assert.NotNull(nullable);
            Assert.Equal("false", nullable.Expression.ToString());

            var maxLength = MigrationBuilderCalls.GetArgument(invocation, method, "maxLength");
            Assert.NotNull(maxLength);
            Assert.Equal("50", maxLength.Expression.ToString());

            Assert.Null(MigrationBuilderCalls.GetArgument(invocation, method, "oldNullable"));
        }

        /// <summary>
        /// Verifies that <see cref="MigrationBuilderCalls.GetArgument"/> handles a call that mixes positional
        /// and named arguments: positional arguments bind by ordinal, named ones bind by name.
        /// </summary>
        [Fact]
        public void GetArgument_mixed_arguments_are_resolved()
        {
            var (invocation, method) = GetAlterColumnCall(
                @"migrationBuilder.AlterColumn(""Status"", ""Orders"", false, maxLength: 50, oldNullable: true);");

            var nullable = MigrationBuilderCalls.GetArgument(invocation, method, "nullable");
            Assert.NotNull(nullable);
            Assert.Equal("false", nullable.Expression.ToString());

            var maxLength = MigrationBuilderCalls.GetArgument(invocation, method, "maxLength");
            Assert.NotNull(maxLength);
            Assert.Equal("50", maxLength.Expression.ToString());

            var oldNullable = MigrationBuilderCalls.GetArgument(invocation, method, "oldNullable");
            Assert.NotNull(oldNullable);
            Assert.Equal("true", oldNullable.Expression.ToString());

            Assert.Null(MigrationBuilderCalls.GetArgument(invocation, method, "precision"));
        }
    }
}
