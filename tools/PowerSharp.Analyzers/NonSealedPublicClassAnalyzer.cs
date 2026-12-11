// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace PowerSharp.Analyzers;

/// <summary>
/// PSR001 (API3): a public class that is not sealed needs the <c>[ModelHierarchy]</c> opt-in. Static classes, exceptions
/// and attributes are not model types and are exempt. The attribute is found by its name, in any namespace, and must sit
/// on the class itself: a derived class does not inherit the opt-in.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NonSealedPublicClassAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(ApiRules.NonSealedPublicClass);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSymbolAction(AnalyzeType, SymbolKind.NamedType);
    }

    private static void AnalyzeType(SymbolAnalysisContext context)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (type.TypeKind != TypeKind.Class || type.IsSealed || type.IsStatic || type.IsImplicitlyDeclared)
        {
            return;
        }

        if (!ApiSymbols.IsExternallyVisible(type) || HasModelHierarchyAttribute(type) || IsExceptionOrAttribute(type))
        {
            return;
        }

        Location? location = ApiSymbols.SourceLocation(type);
        if (location is not null)
        {
            context.ReportDiagnostic(Diagnostic.Create(ApiRules.NonSealedPublicClass, location, ApiSymbols.DisplayName(type)));
        }
    }

    private static bool HasModelHierarchyAttribute(INamedTypeSymbol type)
    {
        foreach (AttributeData attribute in type.GetAttributes())
        {
            if (string.Equals(attribute.AttributeClass?.Name, ApiRules.ModelHierarchyAttributeName, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsExceptionOrAttribute(INamedTypeSymbol type)
    {
        return ApiSymbols.DerivesFrom(type, "System", "Exception") || ApiSymbols.DerivesFrom(type, "System", "Attribute");
    }
}
