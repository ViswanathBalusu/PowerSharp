// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Themes;

namespace PowerSharp.SmartArt;

/// <summary>
/// The formatting of the text of a diagram (spec 18 section 6.5, FR-SMA-115): the declared run and paragraph properties, the text colors of the label, the font
/// reference and the text 3D of the quick style, the fitted size, then the theme and the default text style.
/// </summary>
internal static class SmartArtTextStyleResolver
{
    /// <summary>Gets the places that the text of a data point inherits from, for the shared text resolver.</summary>
    /// <param name="body">The text.</param>
    /// <param name="point">The data point that owns it.</param>
    /// <returns>The scope.</returns>
    internal static TextScope Scope(TextBody body, SmartArtPoint point)
    {
        if (point.FindAncestor<SmartArtDiagram>() is not { } diagram)
        {
            return new TextScope { OwnStyle = body.ListStyle, OwnBody = body.Properties };
        }

        // Not GetNodePresentationPoints: reading a value must not build points.
        return Scope(body, diagram, SmartArtStyleSources.Of(diagram), SmartArtShapePoints.Primary(diagram, point, SmartArtShapePoints.OfNode(diagram.Data, point)));
    }

    /// <summary>Resolves the text of a node in the shape of a presentation point.</summary>
    /// <param name="diagram">The diagram.</param>
    /// <param name="sources">The definitions and the theme.</param>
    /// <param name="data">The data point of the node.</param>
    /// <param name="shape">The presentation point of the shape.</param>
    /// <param name="fittedSize">The size that the layout engine fitted, when it is known.</param>
    /// <returns>The values of the first run, or of what a first run would have, with their source levels.</returns>
    internal static SmartArtEffectiveText Resolve(SmartArtDiagram diagram, SmartArtStyleSources sources, SmartArtPoint data, SmartArtPoint shape, Length? fittedSize)
    {
        TextBody body = data.TextOrEmpty;
        TextScope scope = Scope(body, diagram, sources, shape);
        Paragraph? paragraph = body.Paragraphs.Count > 0 ? body.Paragraphs[0] : null;
        RunProperties? run = null;
        if (paragraph is not null)
        {
            run = paragraph.Items.Count > 0 && paragraph.Items[0] is Run first ? first.Properties : paragraph.EndProperties;
        }

        var query = new TextQuery(scope, paragraph?.Level ?? 0, paragraph?.Properties, run);
        EffectiveRunProperties values = RunChains.Resolve(query);
        ColorStyleLabel? colors = sources.GetColorLabel(shape.PropertySet?.StyleLabel);
        QuickStyleLabel? quick = sources.GetQuickStyleLabel(shape.PropertySet?.StyleLabel);
        ColorSpec? textFill = Pick(colors?.TextFill);
        ColorSpec? textLine = Pick(colors?.TextLine);
        SmartArtScene scene = SmartArtSceneResolver.Resolve(sources.QuickStyle, quick, shape);
        bool referenced = (shape.PropertySet?.Style ?? quick?.Style)?.Font.Collection is ThemeFontCollectionIndex.Major or ThemeFontCollectionIndex.Minor;

        SourceLevel Level(RunProperty property, SourceLevel style)
        {
            return RunChains.Explain(property, query).Source switch
            {
                SourceLevel.Declared or SourceLevel.ListStyle => SourceLevel.Declared,
                SourceLevel.ShapeStyle => style,
                SourceLevel.BuiltInDefault => SourceLevel.BuiltInDefault,
                _ => SourceLevel.Theme,
            };
        }

        SourceLevel fonts = referenced ? SourceLevel.QuickStyle : SourceLevel.Theme;
        SourceLevel latin = Level(RunProperty.Latin, fonts);
        SourceLevel eastAsian = Level(RunProperty.EastAsian, fonts);
        SourceLevel complex = Level(RunProperty.ComplexScript, fonts);
        SourceLevel size = Level(RunProperty.Size, SourceLevel.QuickStyle);
        Length points = values.Size;
        if (size != SourceLevel.Declared && fittedSize is { } fitted && shape.PropertySet?.CustomPlacement?.CustomText != true)
        {
            (points, size) = (fitted, SourceLevel.BuiltInDefault);
        }

        LineProperties? outline = values.Outline;
        SourceLevel outlineLevel = outline is null ? SourceLevel.BuiltInDefault : SourceLevel.Declared;
        if (outline is { Fill: null } && textLine is not null)
        {
            outline = new LineProperties(outline.Width, outline.Cap, outline.Compound, outline.Alignment, new SolidFill(textLine), outline.Dash, outline.Join, outline.Head, outline.Tail, outline.Sketch);
            outlineLevel = SourceLevel.ColorsDefinition;
        }

        return new SmartArtEffectiveText(
            new EffectiveValue<ResolvedTextFont>(values.Latin, latin, null),
            new EffectiveValue<ResolvedTextFont>(values.EastAsian, eastAsian, null),
            new EffectiveValue<ResolvedTextFont>(values.ComplexScript, complex, null),
            new EffectiveValue<Length>(points, size, null),
            new EffectiveValue<bool>(values.Bold, Level(RunProperty.Bold, SourceLevel.QuickStyle), null),
            new EffectiveValue<bool>(values.Italic, Level(RunProperty.Italic, SourceLevel.QuickStyle), null),
            new EffectiveValue<Fill>(values.Fill, Level(RunProperty.Fill, textFill is null ? SourceLevel.QuickStyle : SourceLevel.ColorsDefinition), null),
            new EffectiveValue<LineProperties?>(outline, outlineLevel, null),
            new EffectiveValue<EffectProperties?>(values.Effects, values.Effects is null ? SourceLevel.BuiltInDefault : SourceLevel.Declared, null),
            new EffectiveValue<Text3DSpec?>(scene.Text, scene.Text is null ? SourceLevel.BuiltInDefault : SourceLevel.QuickStyle, null));

        ColorSpec? Pick(ColorList? list)
        {
            return list is null || sources.Theme is null ? null : PickColor(list, shape, sources.Theme);
        }
    }

    private static ColorSpec? PickColor(ColorList list, SmartArtPoint shape, EffectiveTheme theme)
    {
        return ColorListApplier.Pick(list, shape.PropertySet?.StyleIndex ?? -1, shape.PropertySet?.StyleCount ?? -1, theme);
    }

    // The colors and the font reference stand in the place of the shape style of a shape on a slide; fonts without a reference are the minor ones of the theme.
    private static TextScope Scope(TextBody body, SmartArtDiagram diagram, SmartArtStyleSources sources, SmartArtPoint? shape)
    {
        SlideBase? page = diagram.FindAncestor<SlideBase>();
        ColorSpec? color = null;
        ThemeFontCollectionIndex collection = ThemeFontCollectionIndex.Minor;
        if (shape is not null)
        {
            string? label = shape.PropertySet?.StyleLabel;
            ShapeStyleReference? reference = shape.PropertySet?.Style ?? sources.GetQuickStyleLabel(label)?.Style;
            if (reference is not null)
            {
                color = reference.Font.Color;
                collection = reference.Font.Collection;
            }

            if (sources.Theme is { } theme && sources.GetColorLabel(label)?.TextFill is { } list && PickColor(list, shape, theme) is { } picked)
            {
                color = picked;
            }
        }

        bool major = collection == ThemeFontCollectionIndex.Major;
        var defaults = new ShapeFontDefaults(
            major ? ThemeFontRef.MajorLatin : ThemeFontRef.MinorLatin,
            major ? ThemeFontRef.MajorEastAsian : ThemeFontRef.MinorEastAsian,
            major ? ThemeFontRef.MajorComplexScript : ThemeFontRef.MinorComplexScript,
            color);
        return new TextScope
        {
            OwnStyle = body.ListStyle,
            ShapeStyle = new ShapeStyleTextLevel(defaults, null),
            DefaultTextStyle = page is null ? null : MasterStyleSelector.GetStyle(page, TextStyleSelection.PresentationDefault),
            OwnBody = body.Properties,
            Theme = sources.Theme,
            Language = page?.HomePresentation.TextOptions.DefaultLanguage ?? TextDefaults.Language,
        };
    }
}
