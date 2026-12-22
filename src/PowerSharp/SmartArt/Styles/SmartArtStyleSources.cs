// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Themes;

namespace PowerSharp.SmartArt;

/// <summary>What the styles of the shapes of a diagram are resolved against (spec 18 section 6.5): its colors and quick-style definitions and the theme of its page.</summary>
internal sealed class SmartArtStyleSources
{
    private readonly DiagnosticsReporter? _diagnostics;
    private HashSet<string>? _hidden;
    private LayoutDefinition? _layout;

    private SmartArtStyleSources(QuickStyleDefinition? quickStyle, ColorsDefinition? colors, EffectiveTheme? theme, DiagnosticsReporter? diagnostics)
    {
        QuickStyle = quickStyle;
        Colors = colors;
        Theme = theme;
        _diagnostics = diagnostics;
    }

    internal QuickStyleDefinition? QuickStyle { get; }

    internal ColorsDefinition? Colors { get; }

    /// <summary>Gets the theme with the color map of the page that hosts the frame (FR-SMA-116), or <see langword="null"/> for a diagram on no page.</summary>
    internal EffectiveTheme? Theme { get; }

    // A definition without a part is the built-in one that the identifier of the document point names, as PowerPoint does it.
    internal static SmartArtStyleSources Of(SmartArtDiagram diagram)
    {
        QuickStyleDefinition? quickStyle = diagram.Definitions?.QuickStyle;
        if (quickStyle is null && diagram.QuickStyle is { } builtInStyle)
        {
            _ = SmartArtLibrary.BuiltIn.TryGetQuickStyle(builtInStyle, out quickStyle);
        }

        ColorsDefinition? colors = diagram.Definitions?.Colors;
        if (colors is null && diagram.ColorStyle is { } builtInColors)
        {
            _ = SmartArtLibrary.BuiltIn.TryGetColors(builtInColors, out colors);
        }

        SlideBase? page = diagram.FindAncestor<SlideBase>();
        return new SmartArtStyleSources(quickStyle, colors, page?.GetEffectiveTheme(), page?.HomePresentation.EditDiagnostics) { _layout = diagram.Definitions?.Layout };
    }

    // Whether the layout node of the shape hides its geometry (hideGeom): PowerPoint paints neither its inside nor its line.
    internal bool HidesGeometry(SmartArtPoint point)
    {
        if (_layout is null || point.PropertySet?.PresentationName is not { } name)
        {
            return false;
        }

        _hidden ??= SmartArtDiagram.NamesOf(_layout.Root, static shape => shape.HidesGeometry);
        return _hidden.Contains(name);
    }

    internal QuickStyleLabel? GetQuickStyleLabel(string? name)
    {
        return QuickStyle is { } definition && name is not null ? Find(definition.GetLabel, name, "quick style " + definition.UniqueId) : null;
    }

    internal ColorStyleLabel? GetColorLabel(string? name)
    {
        return Colors is { } definition && name is not null ? Find(definition.GetLabel, name, "colors " + definition.UniqueId) : null;
    }

    // A missing label is read as the label of its family with index 0 (node3 as node0); without that one it contributes nothing. Reported once per label (FR-SMA-117).
    private T? Find<T>(Func<string, T?> get, string name, string definition)
        where T : class
    {
        if (get(name) is { } found)
        {
            return found;
        }

        _diagnostics?.Report(DiagnosticDescriptors.UnknownOrUnsupportedDefinitionFeature, deduplicationKey: string.Create(CultureInfo.InvariantCulture, $"PS1810 {definition} {name}"));
        string family = name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
        return family.Length == name.Length ? null : get(family + "0");
    }
}
