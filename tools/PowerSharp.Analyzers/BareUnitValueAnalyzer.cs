// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace PowerSharp.Analyzers;

/// <summary>
/// PSR003 (API5): a public member whose type is <c>float</c> or <c>double</c> (or the nullable form) and whose name reads
/// like a length or an angle must use <c>Length</c> or <c>Angle</c>. The check covers properties, fields, method and
/// constructor parameters, and method return types (by the method name). The name is split into words at capital
/// letters; a trailing plural <c>s</c> is ignored. A name that also contains a dimensionless word (<c>Ratio</c>,
/// <c>Scale</c>, <c>Percent</c>, ...) is accepted. The members of the page-space value types <c>PointF</c>, <c>SizeF</c>
/// and <c>RectangleF</c> of <c>PowerSharp.Primitives.Geometry</c> are not checked: spec 04 section 3 (FR-CORE-087) defines
/// them as float points.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class BareUnitValueAnalyzer : DiagnosticAnalyzer
{
    private static readonly HashSet<string> s_lengthWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "Width",
        "Height",
        "Left",
        "Top",
        "Right",
        "Bottom",
        "Length",
        "Radius",
        "Diameter",
        "Thickness",
        "Margin",
        "Padding",
        "Indent",
        "Spacing",
    };

    private static readonly HashSet<string> s_angleWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "Angle",
        "Rotation",
    };

    private static readonly HashSet<string> s_dimensionlessWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "Ratio",
        "Scale",
        "Percent",
        "Percentage",
        "Factor",
        "Fraction",
        "Count",
        "Index",
    };

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(ApiRules.BareUnitValue);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSymbolAction(AnalyzeProperty, SymbolKind.Property);
        context.RegisterSymbolAction(AnalyzeField, SymbolKind.Field);
        context.RegisterSymbolAction(AnalyzeMethod, SymbolKind.Method);
        context.RegisterSymbolAction(AnalyzeDelegate, SymbolKind.NamedType);
    }

    /// <summary>The unit a name stands for: "Length", "Angle", or <see langword="null"/> when the name is not about a unit.</summary>
    internal static string? UnitOfName(string name)
    {
        string? unit = null;
        foreach (string word in SplitWords(name))
        {
            if (Contains(s_dimensionlessWords, word))
            {
                return null;
            }

            if (Contains(s_angleWords, word))
            {
                unit = "Angle";
            }
            else if (Contains(s_lengthWords, word))
            {
                unit ??= "Length";
            }
        }

        return unit;
    }

    // A trailing plural s is ignored: Widths, Margins, Angles.
    private static bool Contains(HashSet<string> words, string word)
    {
        return words.Contains(word) || word.Length > 1 && word.EndsWith("s", StringComparison.OrdinalIgnoreCase) && words.Contains(word.Substring(0, word.Length - 1));
    }

    private static void AnalyzeProperty(SymbolAnalysisContext context)
    {
        var property = (IPropertySymbol)context.Symbol;
        if (property.IsIndexer || property.IsImplicitlyDeclared || !IsCheckedApi(property) || ApiSymbols.IsSignatureFixed(property))
        {
            return;
        }

        Check(context, property, "Public property '" + ApiSymbols.DisplayName(property) + "'", property.Name, property.Type);
    }

    private static void AnalyzeField(SymbolAnalysisContext context)
    {
        var field = (IFieldSymbol)context.Symbol;
        if (field.IsImplicitlyDeclared || field.AssociatedSymbol is not null || !IsCheckedApi(field))
        {
            return;
        }

        Check(context, field, "Public field '" + ApiSymbols.DisplayName(field) + "'", field.Name, field.Type);
    }

    private static void AnalyzeMethod(SymbolAnalysisContext context)
    {
        var method = (IMethodSymbol)context.Symbol;
        if (method.MethodKind is not (MethodKind.Ordinary or MethodKind.Constructor) || !IsCheckedApi(method) || ApiSymbols.IsSignatureFixed(method))
        {
            return;
        }

        CheckSignature(context, method, method);
    }

    private static void AnalyzeDelegate(SymbolAnalysisContext context)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (type.TypeKind == TypeKind.Delegate && type.DelegateInvokeMethod is { } invoke && ApiSymbols.IsExternallyVisible(type))
        {
            CheckSignature(context, invoke, type);
        }
    }

    private static void CheckSignature(SymbolAnalysisContext context, IMethodSymbol method, ISymbol owner)
    {
        if (!method.ReturnsVoid && method.MethodKind == MethodKind.Ordinary)
        {
            Check(context, owner, "Return value of public method '" + ApiSymbols.DisplayName(owner) + "'", method.Name, method.ReturnType);
        }

        foreach (IParameterSymbol parameter in method.Parameters)
        {
            if (IsPositionalRecordParameter(method, parameter))
            {
                // The property that the record generates from the parameter is checked on its own; one report is enough.
                continue;
            }

            // The parameters of a delegate have no source location of their own in some shapes; report at the owner then.
            ISymbol located = ApiSymbols.SourceLocation(parameter) is null ? owner : parameter;
            Check(context, located, "Parameter '" + parameter.Name + "' of public member '" + ApiSymbols.DisplayName(owner) + "'", parameter.Name, parameter.Type);
        }
    }

    // The page-space value types of spec 04 section 3 (FR-CORE-087) are float points by definition; their members are not checked.
    private static bool IsCheckedApi(ISymbol symbol)
    {
        INamedTypeSymbol? type = symbol.ContainingType;
        bool pageSpace = type is { Name: "PointF" or "SizeF" or "RectangleF" } && ApiSymbols.IsInNamespace(type, "PowerSharp.Primitives.Geometry");
        return !pageSpace && ApiSymbols.IsExternallyVisible(symbol);
    }

    private static bool IsPositionalRecordParameter(IMethodSymbol method, IParameterSymbol parameter)
    {
        if (method.MethodKind != MethodKind.Constructor || parameter.Locations.IsEmpty)
        {
            return false;
        }

        foreach (ISymbol member in method.ContainingType.GetMembers(parameter.Name))
        {
            if (member is IPropertySymbol { Locations.Length: > 0 } property && property.Locations[0].SourceSpan == parameter.Locations[0].SourceSpan)
            {
                return true;
            }
        }

        return false;
    }

    private static void Check(SymbolAnalysisContext context, ISymbol located, string subject, string name, ITypeSymbol type)
    {
        string? floating = FloatingTypeName(type);
        if (floating is null)
        {
            return;
        }

        string? unit = UnitOfName(name);
        if (unit is null)
        {
            return;
        }

        Location? location = ApiSymbols.SourceLocation(located);
        if (location is not null)
        {
            context.ReportDiagnostic(Diagnostic.Create(ApiRules.BareUnitValue, location, subject, floating, unit.ToLowerInvariant(), unit));
        }
    }

    private static string? FloatingTypeName(ITypeSymbol type)
    {
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
        {
            type = nullable.TypeArguments[0];
        }

        return type.SpecialType switch
        {
            SpecialType.System_Single => "float",
            SpecialType.System_Double => "double",
            _ => null,
        };
    }

    private static List<string> SplitWords(string name)
    {
        List<string> words = [];
        int start = 0;
        for (int i = 1; i <= name.Length; i++)
        {
            bool boundary = i == name.Length
                || char.IsUpper(name[i]) && !char.IsUpper(name[i - 1])
                || char.IsUpper(name[i]) && i + 1 < name.Length && char.IsLower(name[i + 1])
                || name[i] == '_';
            if (!boundary)
            {
                continue;
            }

            string word = name.Substring(start, i - start).Trim('_');
            if (word.Length > 0)
            {
                words.Add(word);
            }

            start = i;
        }

        return words;
    }
}
