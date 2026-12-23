// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Rendering.Fonts;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Text;

/// <summary>The fonts of the system, for calls that name no fonts. They are looked for once, at the first use, and stay for the life of the process.</summary>
internal static class SharedFonts
{
    private static readonly Lazy<FontProvider> s_provider = new(static () => FontProvider.Create());

    /// <summary>Gets the provider. It is safe to use from several threads.</summary>
    internal static IFontProvider Provider => s_provider.Value;

    /// <summary>Gets the fonts for the text of a presentation: the given ones or those of the system, under the fonts that the presentation embeds (FR-LYT-049).</summary>
    /// <param name="presentation">The presentation, or <see langword="null"/> for text that is in none.</param>
    /// <param name="given">The fonts that the caller gives, or <see langword="null"/>.</param>
    internal static IFontProvider For(Presentation? presentation, IFontProvider? given)
    {
        return DocumentFontLoader.Layer(presentation, given ?? Provider);
    }
}
