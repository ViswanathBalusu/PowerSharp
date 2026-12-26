// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.CompilerServices;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Rendering.Fonts;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Text;

/// <summary>
/// The fonts for calls that name none: those that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>), by default those of the system. The fonts of the system
/// are looked for once, at the first use, and stay for the life of the process; other ones once for each <see cref="FontOptions"/> object, and they stay as long as it does.
/// </summary>
internal static class SharedFonts
{
    private static readonly Lazy<FontProvider> s_provider = new(static () => FontProvider.Create());

    // By reference: presentations that were loaded with one options object share the fonts, and others never do.
    private static readonly ConditionalWeakTable<FontOptions, FontProvider> s_ofOptions = [];

    /// <summary>Gets the provider of the fonts of the system. It is safe to use from several threads.</summary>
    internal static IFontProvider Provider => s_provider.Value;

    /// <summary>Gets the fonts of options.</summary>
    internal static IFontProvider Of(FontOptions options)
    {
        return options == FontOptions.Default ? Provider : s_ofOptions.GetValue(options, static key => FontProvider.Create(key));
    }

    /// <summary>Gets the fonts that a presentation was loaded with, without those that it embeds; the fonts of the system for text that is in none.</summary>
    internal static IFontProvider Of(Presentation? presentation)
    {
        return presentation is null ? Provider : Of(presentation.LoadedFonts);
    }

    /// <summary>Gets the fonts for the text of a presentation: the given ones or those that it was loaded with, under the fonts that the presentation embeds (FR-LYT-049).</summary>
    /// <param name="presentation">The presentation, or <see langword="null"/> for text that is in none.</param>
    /// <param name="given">The fonts that the caller gives, or <see langword="null"/>.</param>
    internal static IFontProvider For(Presentation? presentation, IFontProvider? given)
    {
        return DocumentFontLoader.Layer(presentation, given ?? Of(presentation));
    }
}
