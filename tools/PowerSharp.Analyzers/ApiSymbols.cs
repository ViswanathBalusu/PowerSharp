// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using Microsoft.CodeAnalysis;

namespace PowerSharp.Analyzers;

/// <summary>Symbol queries shared by the API analyzers.</summary>
internal static class ApiSymbols
{
    /// <summary>
    /// True when code in another assembly can see <paramref name="symbol"/>: the symbol and every type that contains it
    /// is public, or protected in a type that can be derived from.
    /// </summary>
    public static bool IsExternallyVisible(ISymbol symbol)
    {
        for (ISymbol? current = symbol; current is not null; current = current.ContainingSymbol)
        {
            switch (current.Kind)
            {
                case SymbolKind.Namespace:
                    return true;

                case SymbolKind.NamedType:
                case SymbolKind.Method:
                case SymbolKind.Property:
                case SymbolKind.Field:
                case SymbolKind.Event:
                    if (!IsVisibleAccessibility(current))
                    {
                        return false;
                    }

                    break;

                default:
                    return false;
            }
        }

        return false;
    }

    /// <summary>True for an override and for a member that implements an interface member implicitly or explicitly; their shape is fixed by the base.</summary>
    public static bool IsSignatureFixed(ISymbol symbol)
    {
        switch (symbol)
        {
            case IMethodSymbol { IsOverride: true }:
            case IPropertySymbol { IsOverride: true }:
            case IEventSymbol { IsOverride: true }:
                return true;
        }

        INamedTypeSymbol? type = symbol.ContainingType;
        if (type is null || type.TypeKind == TypeKind.Interface)
        {
            return false;
        }

        foreach (INamedTypeSymbol contract in type.AllInterfaces)
        {
            foreach (ISymbol member in contract.GetMembers())
            {
                if (member.Kind != symbol.Kind)
                {
                    continue;
                }

                ISymbol? implementation = type.FindImplementationForInterfaceMember(member);
                if (SymbolEqualityComparer.Default.Equals(implementation, symbol))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>True when <paramref name="symbol"/> or one of its base types is named <paramref name="name"/> in the namespace <paramref name="namespaceName"/>.</summary>
    public static bool DerivesFrom(INamedTypeSymbol symbol, string namespaceName, string name)
    {
        for (INamedTypeSymbol? current = symbol.BaseType; current is not null; current = current.BaseType)
        {
            if (string.Equals(current.Name, name, StringComparison.Ordinal) && IsInNamespace(current, namespaceName))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True when the type is declared in exactly the namespace <paramref name="namespaceName"/> (dotted, for example <c>System.Threading</c>).</summary>
    public static bool IsInNamespace(ISymbol symbol, string namespaceName)
    {
        string[] parts = namespaceName.Split('.');
        INamespaceSymbol? current = symbol.ContainingNamespace;
        for (int i = parts.Length - 1; i >= 0; i--)
        {
            if (current is null || !string.Equals(current.Name, parts[i], StringComparison.Ordinal))
            {
                return false;
            }

            current = current.ContainingNamespace;
        }

        return current is { IsGlobalNamespace: true };
    }

    /// <summary>The location to report at: the first source location of the symbol, or <see langword="null"/> for a symbol without source.</summary>
    public static Location? SourceLocation(ISymbol symbol)
    {
        foreach (Location location in symbol.Locations)
        {
            if (location.IsInSource)
            {
                return location;
            }
        }

        return null;
    }

    /// <summary>A short, source-like name of the member for messages: <c>Type.Member</c>.</summary>
    public static string DisplayName(ISymbol symbol)
    {
        return symbol.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat);
    }

    private static bool IsVisibleAccessibility(ISymbol symbol)
    {
        switch (symbol.DeclaredAccessibility)
        {
            case Accessibility.Public:
                return true;

            case Accessibility.Protected:
            case Accessibility.ProtectedOrInternal:
                // A protected member of a sealed or static type cannot be reached from outside.
                return symbol.ContainingType is { IsSealed: false };

            default:
                return false;
        }
    }
}
