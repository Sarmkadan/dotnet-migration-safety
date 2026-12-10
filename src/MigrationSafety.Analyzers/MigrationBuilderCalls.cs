using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace MigrationSafety.Analyzers
{
    /// <summary>
    /// Small helpers shared by the analyzer and code fix for reading arguments off a
    /// <c>migrationBuilder.Xxx(...)</c> call. The methods stay tolerant of both named and
    /// positional arguments so hand-edited migrations are handled the same as generated ones.
    /// </summary>
    internal static class MigrationBuilderCalls
    {
        internal const string MigrationBuilderTypeName = "MigrationBuilder";

        /// <summary>
        /// Boolean annotations that only count as online when their value is the literal <c>true</c>.
        /// </summary>
        private static readonly HashSet<string> OnlineBooleanIndexAnnotations = new HashSet<string>(StringComparer.Ordinal)
        {
            WellKnownAnnotations.NpgsqlCreateIndexConcurrently,
            WellKnownAnnotations.SqlServerCreateIndexOnline,
            WellKnownAnnotations.MySqlCreateIndexOnline
        };

        /// <summary>
        /// Algorithm annotations that only count as online when their value is a string literal in
        /// <see cref="OnlineAlgorithmValues"/>.
        /// </summary>
        private static readonly HashSet<string> OnlineAlgorithmIndexAnnotations = new HashSet<string>(StringComparer.Ordinal)
        {
            WellKnownAnnotations.SqlServerCreateIndexAlgorithm,
            WellKnownAnnotations.NpgsqlCreateIndexAlgorithm
        };

        /// <summary>
        /// Algorithm values treated as online/concurrent, compared case-insensitively.
        /// </summary>
        private static readonly HashSet<string> OnlineAlgorithmValues = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ONLINE",
            "CONCURRENTLY"
        };

        /// <summary>
        /// Checks if a CreateIndex invocation has an online/concurrent annotation that makes it safe.
        /// </summary>
        /// <param name="invocation">The CreateIndex invocation expression.</param>
        /// <param name="semanticModel">The semantic model to resolve symbols.</param>
        /// <returns>True if the invocation has an online annotation; false otherwise.</returns>
        internal static bool HasOnlineIndexAnnotation(
            InvocationExpressionSyntax invocation,
            SemanticModel semanticModel)
        {
            if (invocation == null)
            {
                throw new ArgumentNullException(nameof(invocation));
            }

            if (semanticModel == null)
            {
                throw new ArgumentNullException(nameof(semanticModel));
            }

            // Walk the invocation chain to find any .Annotation() calls, stopping at the enclosing statement
            var current = invocation.Parent;
            while (current != null && !(current is StatementSyntax))
            {
                if (current is InvocationExpressionSyntax parentInvocation
                    && parentInvocation.Expression is MemberAccessExpressionSyntax parentMemberAccess
                    && parentMemberAccess.Name.Identifier.Text == "Annotation")
                {
                    // Check if this is an online/concurrent index annotation
                    if (IsOnlineIndexAnnotation(parentInvocation, semanticModel))
                    {
                        return true;
                    }
                }

                current = current.Parent;
            }

            return false;
        }

        /// <summary>
        /// Checks if an Annotation invocation is specifically for online/concurrent index operations.
        /// </summary>
        private static bool IsOnlineIndexAnnotation(
            InvocationExpressionSyntax annotationInvocation,
            SemanticModel semanticModel)
        {
            if (!(annotationInvocation.Expression is MemberAccessExpressionSyntax memberAccess))
            {
                return false;
            }

            // Get the annotation name argument
            var nameArg = GetStringArgument(annotationInvocation, "name", semanticModel);
            if (nameArg == null)
            {
                return false;
            }

            if (!OnlineBooleanIndexAnnotations.Contains(nameArg)
                && !OnlineAlgorithmIndexAnnotations.Contains(nameArg))
            {
                return false;
            }

            // The value must be a literal we can read; a variable or other expression is not proven online.
            var valueExpression = GetArgumentExpression(annotationInvocation, "value", semanticModel);
            if (valueExpression == null)
            {
                return false;
            }

            if (OnlineBooleanIndexAnnotations.Contains(nameArg))
            {
                return valueExpression.IsKind(SyntaxKind.TrueLiteralExpression);
            }

            return valueExpression is LiteralExpressionSyntax algorithmLiteral
                && algorithmLiteral.IsKind(SyntaxKind.StringLiteralExpression)
                && OnlineAlgorithmValues.Contains(algorithmLiteral.Token.ValueText);
        }

        /// <summary>
        /// Resolves the expression passed for the parameter called <paramref name="parameterName"/>,
        /// whether it was supplied positionally or by name. Returns null when no such argument exists.
        /// </summary>
        private static ExpressionSyntax? GetArgumentExpression(
            InvocationExpressionSyntax invocation,
            string parameterName,
            SemanticModel semanticModel)
        {
            var methodSymbol = semanticModel.GetSymbolInfo(invocation).Symbol as IMethodSymbol;
            if (methodSymbol == null)
            {
                return null;
            }

            var arguments = invocation.ArgumentList.Arguments;

            foreach (var argument in arguments)
            {
                if (argument.NameColon != null &&
                    argument.NameColon.Name.Identifier.ValueText == parameterName)
                {
                    return argument.Expression;
                }
            }

            int index = methodSymbol.Parameters.FirstOrDefault(p => p.Name == parameterName)?.Ordinal ?? -1;
            if (index >= 0 && index < arguments.Count && arguments[index].NameColon == null)
            {
                return arguments[index].Expression;
            }

            return null;
        }

        /// <summary>
        /// True when <paramref name="method"/> is an instance method declared on
        /// EF Core's MigrationBuilder (matched by simple type name so a stub type works too).
        /// </summary>
        internal static bool IsMigrationBuilderMethod(IMethodSymbol method)
        {
            if (method == null)
            {
                throw new ArgumentNullException(nameof(method));
            }

            var containing = method.ContainingType;
            return containing != null && containing.Name == MigrationBuilderTypeName;
        }

        /// <summary>
        /// Resolves the string literal passed for the parameter called <paramref name="parameterName"/>,
        /// whether it was supplied positionally or by name. Returns null when the value is
        /// not a plain string literal (for example an interpolated string or a variable).
        /// </summary>
        internal static string GetStringArgument(
            InvocationExpressionSyntax invocation,
            IMethodSymbol method,
            string parameterName)
        {
            if (invocation == null)
            {
                throw new ArgumentNullException(nameof(invocation));
            }

            if (method == null)
            {
                throw new ArgumentNullException(nameof(method));
            }

            if (parameterName == null)
            {
                throw new ArgumentNullException(nameof(parameterName));
            }

            var arguments = invocation.ArgumentList.Arguments;

            // Named argument wins if present.
            foreach (var argument in arguments)
            {
                if (argument.NameColon != null &&
                    argument.NameColon.Name.Identifier.ValueText == parameterName)
                {
                    return AsLiteral(argument.Expression);
                }
            }

            // Otherwise fall back to positional binding (skip if any name colon reorders things).
            int index = method.Parameters.FirstOrDefault(p => p.Name == parameterName)?.Ordinal ?? -1;
            if (index >= 0 && index < arguments.Count && arguments[index].NameColon == null)
            {
                return AsLiteral(arguments[index].Expression);
            }

            return null;
        }

        /// <summary>
        /// Resolves the string literal passed for the parameter called <paramref name="parameterName"/>,
        /// whether it was supplied positionally or by name. Returns null when the value is
        /// not a plain string literal (for example an interpolated string or a variable).
        /// This version accepts a SemanticModel to look up the method symbol.
        /// </summary>
        internal static string GetStringArgument(
            InvocationExpressionSyntax invocation,
            string parameterName,
            SemanticModel semanticModel)
        {
            if (invocation == null)
            {
                throw new ArgumentNullException(nameof(invocation));
            }

            if (parameterName == null)
            {
                throw new ArgumentNullException(nameof(parameterName));
            }

            if (semanticModel == null)
            {
                throw new ArgumentNullException(nameof(semanticModel));
            }

            var methodSymbol = semanticModel.GetSymbolInfo(invocation).Symbol as IMethodSymbol;
            return methodSymbol != null ? GetStringArgument(invocation, methodSymbol, parameterName) : null;
        }

        private static string AsLiteral(ExpressionSyntax expression)
        {
            return expression is LiteralExpressionSyntax literal
                ? literal.Token.ValueText
                : null;
        }

        internal static ArgumentSyntax GetNamedArgument(
            InvocationExpressionSyntax invocation,
            IMethodSymbol method,
            string parameterName)
        {
            if (invocation == null)
            {
                throw new ArgumentNullException(nameof(invocation));
            }

            if (method == null)
            {
                throw new ArgumentNullException(nameof(method));
            }

            if (parameterName == null)
            {
                throw new ArgumentNullException(nameof(parameterName));
            }

            var arguments = invocation.ArgumentList.Arguments;

            foreach (var argument in arguments)
            {
                if (argument.NameColon != null &&
                    argument.NameColon.Name.Identifier.ValueText == parameterName)
                {
                    return argument;
                }
            }

            return null;
        }

        /// <summary>
        /// Resolves the argument passed for the parameter called <paramref name="parameterName"/>, whether it was
        /// supplied by name or positionally. A named argument wins; otherwise the argument at the parameter's
        /// ordinal is used, provided it is not itself named. Returns null when the parameter was not supplied.
        /// </summary>
        internal static ArgumentSyntax? GetArgument(
            InvocationExpressionSyntax invocation,
            IMethodSymbol method,
            string parameterName)
        {
            if (invocation == null)
            {
                throw new ArgumentNullException(nameof(invocation));
            }

            if (method == null)
            {
                throw new ArgumentNullException(nameof(method));
            }

            if (parameterName == null)
            {
                throw new ArgumentNullException(nameof(parameterName));
            }

            var named = GetNamedArgument(invocation, method, parameterName);
            if (named != null)
            {
                return named;
            }

            var arguments = invocation.ArgumentList.Arguments;
            int index = method.Parameters.FirstOrDefault(p => p.Name == parameterName)?.Ordinal ?? -1;
            if (index >= 0 && index < arguments.Count && arguments[index].NameColon == null)
            {
                return arguments[index];
            }

            return null;
        }
    }
}
