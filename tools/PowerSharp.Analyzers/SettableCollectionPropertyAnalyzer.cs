// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace PowerSharp.Analyzers;

/// <summary>
/// PSR002 (API4): a public property of a collection type must not have a setter. A property with a <c>set</c> accessor of
/// any collection type is reported. An <c>init</c> accessor is reported only for a mutable collection type (an array,
/// <c>List&lt;T&gt;</c>, <c>IList&lt;T&gt;</c>, ...), because spec 01 section 7 builds options records from
/// <c>IReadOnlyList&lt;T&gt; Items { get; init; }</c>, which stays immutable once the record is created.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class SettableCollectionPropertyAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(ApiRules.SettableCollectionProperty);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSymbolAction(AnalyzeProperty, SymbolKind.Property);
    }

    private static void AnalyzeProperty(SymbolAnalysisContext context)
    {
        var property = (IPropertySymbol)context.Symbol;
        IMethodSymbol? setter = property.SetMethod;
        if (setter is null || property.IsIndexer || !ApiSymbols.IsExternallyVisible(setter) || ApiSymbols.IsSignatureFixed(property))
        {
            return;
        }

        if (!CollectionTypes.IsCollection(property.Type))
        {
            return;
        }

        if (setter.IsInitOnly && CollectionTypes.IsReadOnlyCollection(property.Type))
        {
            return;
        }

        Location? location = ApiSymbols.SourceLocation(property);
        if (location is not null)
        {
            string accessor = setter.IsInitOnly ? "init" : "set";
            context.ReportDiagnostic(Diagnostic.Create(ApiRules.SettableCollectionProperty, location, ApiSymbols.DisplayName(property), accessor));
        }
    }
}

/// <summary>Classification of collection types for the API analyzers.</summary>
internal static class CollectionTypes
{
    /// <summary>True for an array or a type that implements <see cref="System.Collections.IEnumerable"/>, other than <see cref="string"/>.</summary>
    public static bool IsCollection(ITypeSymbol type)
    {
        type = Unwrap(type);
        if (type is IArrayTypeSymbol)
        {
            return true;
        }

        if (type.SpecialType == SpecialType.System_String)
        {
            return false;
        }

        if (type.SpecialType is SpecialType.System_Collections_IEnumerable or SpecialType.System_Collections_Generic_IEnumerable_T)
        {
            return true;
        }

        foreach (INamedTypeSymbol contract in type.AllInterfaces)
        {
            if (contract.SpecialType == SpecialType.System_Collections_IEnumerable)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// True for the read-only collection shapes: <c>IReadOnlyList&lt;T&gt;</c>, <c>IReadOnlyCollection&lt;T&gt;</c>,
    /// <c>IReadOnlyDictionary&lt;K,V&gt;</c>, <c>IReadOnlySet&lt;T&gt;</c>, and the types of <c>System.Collections.Immutable</c>,
    /// <c>System.Collections.Frozen</c> and the <c>ReadOnly*</c> wrappers of <c>System.Collections.ObjectModel</c>.
    /// </summary>
    public static bool IsReadOnlyCollection(ITypeSymbol type)
    {
        if (Unwrap(type) is not INamedTypeSymbol named)
        {
            return false;
        }

        if (ApiSymbols.IsInNamespace(named, "System.Collections.Immutable") || ApiSymbols.IsInNamespace(named, "System.Collections.Frozen"))
        {
            return true;
        }

        if (ApiSymbols.IsInNamespace(named, "System.Collections.ObjectModel"))
        {
            return named.Name.StartsWith("ReadOnly", StringComparison.Ordinal);
        }

        if (ApiSymbols.IsInNamespace(named, "System.Collections.Generic"))
        {
            return named.Name is "IReadOnlyList" or "IReadOnlyCollection" or "IReadOnlyDictionary" or "IReadOnlySet";
        }

        return false;
    }

    private static ITypeSymbol Unwrap(ITypeSymbol type)
    {
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
        {
            return nullable.TypeArguments[0];
        }

        return type;
    }
}
