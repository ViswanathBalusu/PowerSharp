// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Themes;

namespace PowerSharp.Formatting;

/// <summary>
/// The background of a page (spec 10 section 6.16): its own, else its layout's, else its master's; a notes slide takes that of the notes master. When no page
/// declares one it is a solid fill of <c>bg1</c>. A style reference takes its style from the theme of the page that is asked about.
/// </summary>
/// <remarks>Maps to the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
internal static class BackgroundResolution
{
    private static readonly Fill s_default = Fill.Solid(ColorSpec.FromScheme(SchemeColor.Background1));

    internal static EffectiveBackground Resolve(SlideBase page)
    {
        for (SlideBase? source = page; source is not null; source = Next(source))
        {
            SlideBackground? background = source.BackgroundOrNull;
            SourceLevel level = ReferenceEquals(source, page) ? SourceLevel.Declared
                : source is SlideLayout ? SourceLevel.Layout : SourceLevel.Master;
            if (background?.Properties is { } properties)
            {
                return Of(properties.Fill, properties.Effects, level, background, source);
            }

            if (background?.StyleReference is { } reference)
            {
                // Indexes 0 and 1000 give no fill: the page declares that it has no background.
                Fill? style = StyleReferenceResolution.Fill(page.GetEffectiveTheme(), new StyleMatrixReference(reference.Index, reference.Color));
                return Of(style ?? Fill.None, null, level, background, source);
            }
        }

        return Of(s_default, null, SourceLevel.BuiltInDefault, null, page);
    }

    private static EffectiveBackground Of(Fill fill, EffectProperties? effects, SourceLevel level, ModelNode? node, SlideBase source)
    {
        // A background has no group to take a fill from.
        return new EffectiveBackground(
            new EffectiveValue<Fill>(fill is GroupFill ? Fill.None : fill, level, node),
            new EffectiveValue<EffectProperties>(effects ?? EffectList.Empty, effects is null ? SourceLevel.BuiltInDefault : level, effects is null ? null : node),
            source);
    }

    private static SlideBase? Next(SlideBase page)
    {
        return page switch
        {
            Slide slide => slide.Layout,
            SlideLayout layout => layout.Master,
            NotesSlide notes => notes.HomePresentation.NotesMaster,
            _ => null,
        };
    }
}
