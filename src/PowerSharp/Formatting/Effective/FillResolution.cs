// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;

namespace PowerSharp.Formatting;

/// <summary>
/// The fill, as one unit (FR-FMT-201). A group fill takes the fill of a group where it is found (FR-FMT-070), and <c>useBgFill</c> puts the background of the page in
/// place of the declared fill (spec 10 section 6.1).
/// </summary>
/// <remarks>Maps to the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
internal static class FillResolution
{
    private static readonly ResolutionChain<FormatQuery, Fill> s_fill = FormatResolver.ReferenceChain<Fill>(
        "Fill",
        Declared,
        static query => query.StyleFill,
        Fill.None);

    internal static EffectiveValue<Fill> Resolve(FormatQuery query)
    {
        if (query.Shape is AutoShape { UseBackgroundFill: true } && query.Page is { } page)
        {
            EffectiveValue<Fill> background = BackgroundResolution.Resolve(page).Fill;
            return new EffectiveValue<Fill>(background.Value, SourceLevel.Background, background.SourceNode);
        }

        EffectiveValue<Fill> fill = s_fill.Resolve(query);
        return fill.Value is GroupFill && query.Shape is { } shape ? GroupFillResolution.Resolve(shape) : fill;
    }

    internal static EffectiveExplanation Explain(FormatQuery query)
    {
        EffectiveExplanation chain = s_fill.Explain(query);
        EffectiveValue<Fill> fill = Resolve(query);
        return fill.Source is SourceLevel.Background or SourceLevel.Group ? FormatExplanation.Override(chain, fill) : chain;
    }

    internal static Fill? Declared(ModelNode format)
    {
        return format switch
        {
            ShapeFormat shape => shape.Fill,
            GroupFormat group => group.Fill,
            _ => null,
        };
    }
}
