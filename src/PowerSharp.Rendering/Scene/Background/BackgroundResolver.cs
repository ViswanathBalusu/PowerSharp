// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Scene;

/// <summary>The background that a page shows.</summary>
/// <param name="Fill">The fill over the page; never <see cref="NoFill"/>.</param>
/// <param name="StyleColor">The color that <c>phClr</c> stands for when the fill comes from the theme (FR-SCN-072).</param>
/// <param name="Effects">The effects of the background, or <see langword="null"/>.</param>
internal sealed record ResolvedBackground(Fill Fill, ColorSpec? StyleColor, EffectProperties? Effects);

/// <summary>Finds the effective background of a page (FR-SCN-070 to FR-SCN-072, FR-SCN-075, SR-SCN-007).</summary>
internal static class BackgroundResolver
{
    /// <summary>
    /// Gets the background of a page, or <see langword="null"/> when the page is plain white: no page of the chain declares a background, or
    /// the one that does fills nothing.
    /// </summary>
    /// <remarks><c>shadeToTitle</c> is ignored.</remarks>
    internal static ResolvedBackground? Resolve(SlideBase page, EffectiveTheme theme)
    {
        for (SlideBase? source = page; source is not null; source = Next(source))
        {
            SlideBackground? background = source.BackgroundOrNull;
            if (background?.Properties is { } properties)
            {
                return Visible(properties.Fill, null, properties.Effects);
            }

            if (background?.StyleReference is { } reference)
            {
                // Indexes 0 and 1000 give no fill: the page declares that it has no background.
                Fill? style = theme.GetBackgroundStyle(reference.Index, reference.Color);
                return style is null ? null : Visible(style, reference.Color, null);
            }
        }

        return null;
    }

    private static ResolvedBackground? Visible(Fill fill, ColorSpec? styleColor, EffectProperties? effects)
    {
        // A background has no group to take a fill from.
        return fill is NoFill or GroupFill ? null : new ResolvedBackground(fill, styleColor, effects is EffectList { IsEmpty: true } ? null : effects);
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
