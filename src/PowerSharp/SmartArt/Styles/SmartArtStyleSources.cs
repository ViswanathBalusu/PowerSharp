// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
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

    // The color that the colors definition gives the text of a presentation point, or null when it leaves the color to the quick style.
    internal ColorSpec? GetTextColor(SmartArtPoint point)
    {
        PointPropertySet? properties = point.PropertySet;
        return Theme is { } theme && GetColorLabel(properties?.StyleLabel)?.TextFill is { } list
            ? ColorListApplier.Pick(list, properties?.StyleIndex ?? -1, properties?.StyleCount ?? -1, theme)
            : null;
    }

    internal QuickStyleLabel? GetQuickStyleLabel(string? name)
    {
        if (QuickStyle is not { } definition || name is null)
        {
            return null;
        }

        return Find(definition.GetLabel, name, "quick style " + definition.UniqueId) ?? (IsInNeither(name) ? MissingQuickStyleLabel() : null);
    }

    internal ColorStyleLabel? GetColorLabel(string? name)
    {
        if (Colors is not { } definition || name is null)
        {
            return null;
        }

        return Find(definition.GetLabel, name, "colors " + definition.UniqueId) ?? (IsInNeither(name) ? s_missingColors : null);
    }

    // Whether neither definition has the label or label 0 of its family.
    private bool IsInNeither(string name)
    {
        string fallback = name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9') + "0";
        return QuickStyle is { } quick && Colors is { } colors
            && quick.GetLabel(name) is null && quick.GetLabel(fallback) is null
            && colors.GetLabel(name) is null && colors.GetLabel(fallback) is null;
    }

    // What PowerPoint paints a shape whose label neither definition has (FR-SMA-117, measured in the drawings that it saved): inside and line solid black, the line and
    // text of the references lnRef 2, fillRef 1 and the minor font in lt1. These two members are the place to change to paint such a shape otherwise.
    private static readonly ColorStyleLabel s_missingColors = new()
    {
        Fill = new ColorList(ColorApplicationMethod.Repeat, HueDirection.Clockwise, [ColorSpec.FromSrgb(0, 0, 0)]),
        Line = new ColorList(ColorApplicationMethod.Repeat, HueDirection.Clockwise, [ColorSpec.FromSrgb(0, 0, 0)]),
    };

    private static QuickStyleLabel MissingQuickStyleLabel()
    {
        return new QuickStyleLabel(string.Empty, Style: new ShapeStyleReference
        {
            Line = new StyleMatrixReference(2, null),
            Fill = new StyleMatrixReference(1, null),
            Effect = new StyleMatrixReference(0, null),
            Font = new FontReference(ThemeFontCollectionIndex.Minor, ColorSpec.FromScheme(SchemeColor.Light1)),
        });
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
