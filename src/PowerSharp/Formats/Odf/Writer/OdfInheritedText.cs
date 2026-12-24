// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>Gives the list styles that a text body inherits from, nearest first, as the text writer takes them.</summary>
/// <remarks>
/// The levels that are no list styles in the model, the font reference of a shape style and the text part of a table style, become a list style that is made here
/// and belongs to nothing.
/// </remarks>
internal static class OdfInheritedText
{
    /// <summary>Gets the styles of a text body.</summary>
    /// <param name="body">The text body, attached to its shape or cell.</param>
    /// <returns>The styles.</returns>
    public static IReadOnlyList<ListStyle> Of(TextBody body)
    {
        ArgumentNullException.ThrowIfNull(body);
        var scope = TextScope.Of(body);
        var styles = new List<ListStyle>();
        if (scope.Table is { } table)
        {
            Fill? fill = table.Color is { } color ? new SolidFill(color) : null;
            AddMade(styles, table.Latin, table.EastAsian, table.ComplexScript, fill, table.Bold, table.Italic);
        }

        Add(styles, scope.LayoutStyle);
        Add(styles, scope.MasterStyle);
        if (scope.ShapeStyle is { } reference)
        {
            AddMade(styles, reference.Latin, reference.EastAsian, reference.ComplexScript, reference.Fill, null, null);
        }

        Add(styles, scope.MasterTextStyle);
        Add(styles, scope.DefaultTextStyle);

        // What the model uses when nothing says otherwise is written, because every program has its own defaults.
        AddMade(styles, TextDefaults.Latin, TextDefaults.EastAsian, TextDefaults.ComplexScript, TextDefaults.Fill, null, null, TextDefaults.Size);
        return styles;
    }

    private static void Add(List<ListStyle> styles, ListStyle? style)
    {
        if (style is { IsEmpty: false })
        {
            styles.Add(style);
        }
    }

    private static void AddMade(List<ListStyle> styles, TextFont? latin, TextFont? eastAsian, TextFont? complexScript, Fill? fill, bool? bold, bool? italic, Length? size = null)
    {
        var style = new ListStyle();
        RunProperties run = style.GetOrCreateDefaultLevel().DefaultRunProperties;
        run.Latin = latin;
        run.EastAsian = eastAsian;
        run.ComplexScript = complexScript;
        run.Fill = fill;
        run.Bold = bold;
        run.Italic = italic;
        run.Size = size;
        styles.Add(style);
    }
}
