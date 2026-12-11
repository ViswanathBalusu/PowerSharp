// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace PowerSharp.Analyzers;

/// <summary>
/// PSR007 (NFR-NFR-173): a <c>Regex</c> is created or evaluated without a finite match timeout. The rule reports a
/// <c>new Regex(...)</c> without a <c>matchTimeout</c> argument, a static <c>Regex</c> method that takes a pattern without a
/// <c>matchTimeout</c> argument (<c>Regex.IsMatch(input, pattern)</c> and the other static matching, replacing and splitting
/// methods), a <c>[GeneratedRegex]</c> attribute without <c>matchTimeoutMilliseconds</c>, and any of them with
/// <c>Regex.InfiniteMatchTimeout</c> or <c>Timeout.InfiniteTimeSpan</c> as the timeout. Instance methods use the timeout of the
/// instance and are not reported.
/// </summary>
/// <remarks>
/// An analyzer cannot tell untrusted input from trusted input, so library code treats every pattern and every input as
/// untrusted. <c>RegexOptions.NonBacktracking</c> is recommended where the semantics allow it (no back-references, no
/// look-around) but is not required, because that depends on the pattern; the timeout is required either way.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RegexTimeoutAnalyzer : DiagnosticAnalyzer
{
    private const string RegexNamespace = "System.Text.RegularExpressions";

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(LibraryRules.RegexWithoutTimeout);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(AnalyzeCreation, OperationKind.ObjectCreation);
        context.RegisterOperationAction(AnalyzeInvocation, OperationKind.Invocation);
        context.RegisterSymbolAction(AnalyzeGeneratedRegex, SymbolKind.Method, SymbolKind.Property);
    }

    private static void AnalyzeCreation(OperationAnalysisContext context)
    {
        var creation = (IObjectCreationOperation)context.Operation;
        if (creation.Constructor is not { } constructor || !IsRegex(constructor.ContainingType))
        {
            return;
        }

        if (!HasFiniteTimeout(creation.Arguments))
        {
            context.ReportDiagnostic(Diagnostic.Create(LibraryRules.RegexWithoutTimeout, creation.Syntax.GetLocation(), "'new Regex(...)'"));
        }
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context)
    {
        var invocation = (IInvocationOperation)context.Operation;
        IMethodSymbol method = invocation.TargetMethod;
        if (!method.IsStatic || !IsRegex(method.ContainingType) || !HasParameter(method, "pattern"))
        {
            return;
        }

        if (!HasFiniteTimeout(invocation.Arguments))
        {
            context.ReportDiagnostic(Diagnostic.Create(LibraryRules.RegexWithoutTimeout, invocation.Syntax.GetLocation(), "'Regex." + method.Name + "'"));
        }
    }

    private static void AnalyzeGeneratedRegex(SymbolAnalysisContext context)
    {
        foreach (AttributeData attribute in context.Symbol.GetAttributes())
        {
            if (attribute.AttributeClass is not { Name: "GeneratedRegexAttribute" } attributeClass
                || !ApiSymbols.IsInNamespace(attributeClass, RegexNamespace)
                || HasFiniteGeneratedTimeout(attribute))
            {
                continue;
            }

            SyntaxNode? syntax = attribute.ApplicationSyntaxReference?.GetSyntax(context.CancellationToken);
            if (syntax is not null && IsDeclaredOn(context.Symbol, syntax))
            {
                context.ReportDiagnostic(Diagnostic.Create(LibraryRules.RegexWithoutTimeout, syntax.GetLocation(), "'[GeneratedRegex]'"));
            }
        }
    }

    /// <summary>
    /// True when the attribute is written inside a declaration of the symbol itself. The two parts of a partial method or
    /// property both return the attributes of the pair, so each attribute is reported only by the part that carries it.
    /// </summary>
    private static bool IsDeclaredOn(ISymbol symbol, SyntaxNode attribute)
    {
        foreach (SyntaxReference reference in symbol.DeclaringSyntaxReferences)
        {
            if (reference.SyntaxTree == attribute.SyntaxTree && reference.Span.Contains(attribute.Span))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasFiniteGeneratedTimeout(AttributeData attribute)
    {
        ImmutableArray<IParameterSymbol> parameters = attribute.AttributeConstructor?.Parameters ?? ImmutableArray<IParameterSymbol>.Empty;
        for (int i = 0; i < parameters.Length && i < attribute.ConstructorArguments.Length; i++)
        {
            if (parameters[i].Name == "matchTimeoutMilliseconds")
            {
                return attribute.ConstructorArguments[i].Value is int milliseconds && milliseconds > 0;
            }
        }

        return false;
    }

    /// <summary>True when the arguments include a <c>matchTimeout</c> that is not one of the infinite values.</summary>
    private static bool HasFiniteTimeout(ImmutableArray<IArgumentOperation> arguments)
    {
        foreach (IArgumentOperation argument in arguments)
        {
            if (argument.Parameter is { Name: "matchTimeout" })
            {
                return IsFinite(argument.Value);
            }
        }

        return false;
    }

    private static bool IsFinite(IOperation value)
    {
        IOperation current = value;
        while (current is IConversionOperation conversion)
        {
            current = conversion.Operand;
        }

        switch (current)
        {
            case IFieldReferenceOperation { Field: { } field }:
                return !(field.Name == "InfiniteMatchTimeout" && IsRegex(field.ContainingType))
                    && !(field.Name == "InfiniteTimeSpan" && field.ContainingType is { Name: "Timeout" } timeout && ApiSymbols.IsInNamespace(timeout, "System.Threading"));

            case IDefaultValueOperation:
                return false;

            default:
                return true;
        }
    }

    private static bool IsRegex(INamedTypeSymbol type)
    {
        return type.Name == "Regex" && ApiSymbols.IsInNamespace(type, RegexNamespace);
    }

    private static bool HasParameter(IMethodSymbol method, string name)
    {
        foreach (IParameterSymbol parameter in method.Parameters)
        {
            if (string.Equals(parameter.Name, name, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
