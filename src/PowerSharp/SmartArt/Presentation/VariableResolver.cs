// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.SmartArt;

/// <summary>
/// The values of layout variables (FR-SMA-138, spec 18 section 6.3). The nearest declaration counts: at each instance, from the current one up, the variables
/// that its presentation point has in the file, else those of its layout node.
/// </summary>
/// <remarks>Every value is an integer, as in the comparisons of a <c>dgm:if</c>: a token has its place in the list of the schema type.</remarks>
internal static class VariableResolver
{
    // The variables that a layout node can declare, in the order of the schema.
    private static readonly LayoutVariableKind[] s_kinds =
    [
        LayoutVariableKind.OrgChart, LayoutVariableKind.ChildMax, LayoutVariableKind.ChildPreferred, LayoutVariableKind.BulletEnabled, LayoutVariableKind.Direction,
        LayoutVariableKind.HierarchyBranch, LayoutVariableKind.AnimateOne, LayoutVariableKind.AnimateLevel, LayoutVariableKind.ResizeHandles,
    ];

    /// <summary>Returns the value of a variable at an instance.</summary>
    /// <param name="instance">The instance.</param>
    /// <param name="kind">The variable.</param>
    /// <returns>The value; 0 when nothing declares it, which for some variables is not the default of a declaration without a value.</returns>
    internal static int Resolve(PresentationInstance instance, LayoutVariableKind kind)
    {
        for (PresentationInstance? at = instance; at is not null; at = at.Parent)
        {
            int? value = at.StoredVariables is { } stored ? ValueOf(stored, kind) : at.Variables is { } declared ? ValueOf(declared, kind) : null;
            if (value is { } found)
            {
                return found;
            }
        }

        return 0;
    }

    /// <summary>Reads the value of a comparison or a variable: an integer, a boolean or a token of a variable.</summary>
    /// <param name="text">The text.</param>
    /// <param name="value">The value.</param>
    /// <returns><see langword="false"/> when the text is none of them.</returns>
    internal static bool TryParse(string text, out int value)
    {
        if (DiagramTokens.TryParseInteger(text, out value))
        {
            return true;
        }

        int? token = text.Trim() switch
        {
            "false" or "none" or "norm" or "exact" or "l" => 0,
            "true" or "one" or "lvl" or "rev" or "rel" or "r" => 1,
            "branch" or "ctr" or "hang" => 2,
            "std" => 3,
            "init" => 4,
            _ => null,
        };
        value = token.GetValueOrDefault();
        return token is not null;
    }

    /// <summary>Makes the variables of a presentation point from those of its layout node. A default is written without its value, as PowerPoint does.</summary>
    /// <param name="variables">The variables of the layout node.</param>
    /// <returns>The variables of the point.</returns>
    internal static PointLayoutVariables ToPoint(LayoutVariables variables)
    {
        var point = new PointLayoutVariables();
        foreach (LayoutVariableKind kind in s_kinds)
        {
            if (ValueOf(variables, kind) is { } value)
            {
                point.Add(new PointLayoutVariable(NameOf(kind), value == DefaultOf(kind) ? null : TextOf(variables, kind)));
            }
        }

        return point;
    }

    /// <summary>Returns the name of the element that declares a variable.</summary>
    /// <param name="kind">The variable.</param>
    /// <returns>The local name.</returns>
    internal static string NameOf(LayoutVariableKind kind)
    {
        // The one variable whose element has another name than its token.
        return kind == LayoutVariableKind.BulletEnabled ? "bulletEnabled" : DiagramTokens.ToToken(kind);
    }

    /// <summary>Returns the place of the element of a variable in the sequence of the schema.</summary>
    /// <param name="name">The local name.</param>
    /// <returns>The index; that of a name that the schema does not have is the last one.</returns>
    internal static int OrderOf(string name)
    {
        int index = Array.FindIndex(s_kinds, kind => NameOf(kind) == name);
        return index < 0 ? s_kinds.Length : index;
    }

    private static int? ValueOf(PointLayoutVariables variables, LayoutVariableKind kind)
    {
        return kind is LayoutVariableKind.None or LayoutVariableKind.Unknown || variables.Find(NameOf(kind)) is not { } variable
            ? null
            : variable.Value is { } text && TryParse(text, out int value) ? value : DefaultOf(kind);
    }

    private static int? ValueOf(LayoutVariables variables, LayoutVariableKind kind)
    {
        return TextOf(variables, kind) is not { } text ? null : TryParse(text, out int value) ? value : DefaultOf(kind);
    }

    private static string? TextOf(LayoutVariables variables, LayoutVariableKind kind)
    {
        return kind switch
        {
            LayoutVariableKind.OrgChart => Boolean(variables.OrgChart),
            LayoutVariableKind.ChildMax => variables.ChildMax?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            LayoutVariableKind.ChildPreferred => variables.ChildPreferred?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            LayoutVariableKind.BulletEnabled => Boolean(variables.BulletEnabled),
            LayoutVariableKind.Direction => Token(variables.Direction, LayoutDirection.Unknown),
            LayoutVariableKind.HierarchyBranch => Token(variables.HierarchyBranch, OrgChartBranchStyle.Unknown),
            LayoutVariableKind.AnimateOne => Token(variables.AnimateOne, AnimateOne.Unknown),
            LayoutVariableKind.AnimateLevel => Token(variables.AnimateLevel, AnimateLevel.Unknown),
            LayoutVariableKind.ResizeHandles => Token(variables.ResizeHandles, ResizeHandles.Unknown),
            _ => null,
        };

        static string? Boolean(bool? value)
        {
            return value switch { true => "1", false => "0", null => null };
        }

        // An unknown value of the definition declares the variable, but has no text.
        static string? Token<TEnum>(TEnum? value, TEnum unknown)
            where TEnum : unmanaged, Enum
        {
            return value is not { } known ? null : EqualityComparer<TEnum>.Default.Equals(known, unknown) ? string.Empty : DiagramTokens.ToToken(known);
        }
    }

    // The schema default of an element without val.
    private static int DefaultOf(LayoutVariableKind kind)
    {
        return kind switch
        {
            LayoutVariableKind.ChildMax or LayoutVariableKind.ChildPreferred => -1,
            LayoutVariableKind.HierarchyBranch => 3,
            LayoutVariableKind.AnimateOne or LayoutVariableKind.ResizeHandles => 1,
            _ => 0,
        };
    }
}
