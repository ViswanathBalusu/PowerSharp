// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace PowerSharp.Analyzers;

/// <summary>
/// PSR005 (API6): a public method that is declared <c>async</c>, or that returns <c>Task</c>, <c>Task&lt;T&gt;</c>,
/// <c>ValueTask</c> or <c>ValueTask&lt;T&gt;</c>, takes a <c>CancellationToken</c>. Overrides and interface implementations
/// are exempt (their shape comes from the base), and so is the parameterless <c>DisposeAsync</c> shape of
/// <c>IAsyncDisposable</c>.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class AsyncWithoutCancellationTokenAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(ApiRules.AsyncWithoutCancellationToken);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSymbolAction(AnalyzeMethod, SymbolKind.Method);
    }

    private static void AnalyzeMethod(SymbolAnalysisContext context)
    {
        var method = (IMethodSymbol)context.Symbol;
        if (method.MethodKind != MethodKind.Ordinary || method.IsImplicitlyDeclared || !ApiSymbols.IsExternallyVisible(method) || ApiSymbols.IsSignatureFixed(method))
        {
            return;
        }

        if (!method.IsAsync && !ReturnsAwaitable(method.ReturnType))
        {
            return;
        }

        if (method.Parameters.IsEmpty && string.Equals(method.Name, "DisposeAsync", StringComparison.Ordinal))
        {
            return;
        }

        foreach (IParameterSymbol parameter in method.Parameters)
        {
            if (IsCancellationToken(parameter.Type))
            {
                return;
            }
        }

        Location? location = ApiSymbols.SourceLocation(method);
        if (location is not null)
        {
            context.ReportDiagnostic(Diagnostic.Create(ApiRules.AsyncWithoutCancellationToken, location, ApiSymbols.DisplayName(method)));
        }
    }

    private static bool IsCancellationToken(ITypeSymbol type)
    {
        return type is { Name: "CancellationToken", TypeKind: TypeKind.Struct } && ApiSymbols.IsInNamespace(type, "System.Threading");
    }

    private static bool ReturnsAwaitable(ITypeSymbol type)
    {
        return type is INamedTypeSymbol named
            && ApiSymbols.IsInNamespace(named, "System.Threading.Tasks")
            && named.Name is "Task" or "ValueTask";
    }
}
