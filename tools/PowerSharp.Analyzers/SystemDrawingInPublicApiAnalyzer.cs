// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace PowerSharp.Analyzers;

/// <summary>
/// PSR004 (API12): no type of the <c>System.Drawing</c> namespace (or a namespace below it) appears in the public API.
/// The check looks through arrays, pointers, nullable and generic arguments of the types of properties, fields, events,
/// method return values and parameters, base types and interfaces. Overrides and interface implementations are not
/// reported again: the base declaration is where the type enters the API.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class SystemDrawingInPublicApiAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(ApiRules.SystemDrawingInPublicApi);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSymbolAction(AnalyzeType, SymbolKind.NamedType);
        context.RegisterSymbolAction(AnalyzeMember, SymbolKind.Method, SymbolKind.Property, SymbolKind.Field, SymbolKind.Event);
    }

    private static void AnalyzeType(SymbolAnalysisContext context)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (type.IsImplicitlyDeclared || !ApiSymbols.IsExternallyVisible(type))
        {
            return;
        }

        if (type.BaseType is { } baseType)
        {
            Report(context, type, "type", baseType);
        }

        foreach (INamedTypeSymbol contract in type.Interfaces)
        {
            Report(context, type, "type", contract);
        }

        if (type.DelegateInvokeMethod is { } invoke)
        {
            CheckSignature(context, type, "delegate", invoke);
        }
    }

    private static void AnalyzeMember(SymbolAnalysisContext context)
    {
        ISymbol member = context.Symbol;
        if (member.IsImplicitlyDeclared || !ApiSymbols.IsExternallyVisible(member) || ApiSymbols.IsSignatureFixed(member))
        {
            return;
        }

        switch (member)
        {
            case IMethodSymbol { MethodKind: MethodKind.Ordinary or MethodKind.Constructor or MethodKind.Conversion or MethodKind.UserDefinedOperator } method:
                CheckSignature(context, method, method.MethodKind == MethodKind.Constructor ? "constructor" : "method", method);
                break;

            case IPropertySymbol property:
                Report(context, property, "property", property.Type);
                foreach (IParameterSymbol parameter in property.Parameters)
                {
                    Report(context, property, "indexer", parameter.Type);
                }

                break;

            case IFieldSymbol field when field.AssociatedSymbol is null:
                Report(context, field, "field", field.Type);
                break;

            case IEventSymbol eventSymbol:
                Report(context, eventSymbol, "event", eventSymbol.Type);
                break;
        }
    }

    private static void CheckSignature(SymbolAnalysisContext context, ISymbol owner, string kind, IMethodSymbol method)
    {
        if (!method.ReturnsVoid)
        {
            Report(context, owner, kind, method.ReturnType);
        }

        foreach (IParameterSymbol parameter in method.Parameters)
        {
            Report(context, owner, kind, parameter.Type);
        }
    }

    private static void Report(SymbolAnalysisContext context, ISymbol owner, string kind, ITypeSymbol type)
    {
        ITypeSymbol? drawing = FindSystemDrawingType(type);
        if (drawing is null)
        {
            return;
        }

        Location? location = ApiSymbols.SourceLocation(owner);
        if (location is not null)
        {
            context.ReportDiagnostic(Diagnostic.Create(ApiRules.SystemDrawingInPublicApi, location, kind, ApiSymbols.DisplayName(owner), drawing.ToDisplayString()));
        }
    }

    private static ITypeSymbol? FindSystemDrawingType(ITypeSymbol type)
    {
        switch (type)
        {
            case IArrayTypeSymbol array:
                return FindSystemDrawingType(array.ElementType);

            case IPointerTypeSymbol pointer:
                return FindSystemDrawingType(pointer.PointedAtType);

            case INamedTypeSymbol named:
                if (IsInSystemDrawing(named))
                {
                    return named;
                }

                foreach (ITypeSymbol argument in named.TypeArguments)
                {
                    ITypeSymbol? found = FindSystemDrawingType(argument);
                    if (found is not null)
                    {
                        return found;
                    }
                }

                return null;

            default:
                return null;
        }
    }

    private static bool IsInSystemDrawing(INamedTypeSymbol type)
    {
        for (INamespaceSymbol? current = type.ContainingNamespace; current is { IsGlobalNamespace: false }; current = current.ContainingNamespace)
        {
            if (string.Equals(current.Name, "Drawing", StringComparison.Ordinal)
                && current.ContainingNamespace is { Name: "System", ContainingNamespace.IsGlobalNamespace: true })
            {
                return true;
            }
        }

        return false;
    }
}
