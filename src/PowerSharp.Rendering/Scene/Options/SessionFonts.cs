// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Rendering.Fonts;
using PowerSharp.Rendering.Text;
using PowerSharp.Text;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The fonts of a session (FR-SCN-361): the provider of <see cref="RenderOptions.Fonts"/> (sources, default fonts, substitution rules), made when
/// the session is created, or of the fonts that the presentation was loaded with when the options name none, with the fonts that the presentation embeds laid over it. Embedded data that cannot be read is reported with PS1206.
/// </summary>
internal sealed class SessionFonts : IDisposable
{
    private readonly FontProvider? _created;

    private SessionFonts(IFontProvider provider, FontProvider? created)
    {
        Provider = provider;
        _created = created;
    }

    /// <summary>Gets the provider that every layout of the session uses.</summary>
    internal IFontProvider Provider { get; }

    /// <summary>Makes the fonts of a session.</summary>
    /// <param name="presentation">The presentation, whose embedded fonts are used.</param>
    /// <param name="options">The options of the session.</param>
    /// <param name="given">A provider that the caller keeps, or <see langword="null"/> for the one of the options.</param>
    internal static SessionFonts Create(Presentation presentation, RenderOptions options, IFontProvider? given)
    {
        FontProvider? created = null;

        // Fonts with their own provider tell the sink of the session which of them cannot be read.
        IFontProvider provider = given
            ?? (options.Fonts == FontOptions.Default || (options.Diagnostics is null && ReferenceEquals(options.Fonts, presentation.LoadedFonts))
                ? OfLoad(options.Fonts)
                : created = FontProvider.Create(options.Fonts, options.Diagnostics));
        return new SessionFonts(DocumentFontLoader.Layer(presentation, provider, new DiagnosticsReporter(options.Diagnostics ?? DiagnosticsSinks.Null)), created);
    }

    /// <summary>Gets the options with the fonts that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>, FR-LYT-401) when they name none.</summary>
    internal static RenderOptions Resolve(Presentation presentation, RenderOptions options)
    {
        return options.Fonts == FontOptions.Default && presentation.LoadedFonts != FontOptions.Default ? options with { Fonts = presentation.LoadedFonts } : options;
    }

    /// <summary>Gets the provider that all sessions share whose options name no fonts and have no sink, without the fonts that the presentation embeds.</summary>
    internal static IFontProvider OfLoad(Presentation presentation)
    {
        return OfLoad(presentation.LoadedFonts);
    }

    private static IFontProvider OfLoad(FontOptions fonts)
    {
        return fonts == FontOptions.Default ? PowerSharpTextDefaults.FontProvider : SharedFonts.Of(fonts);
    }

    /// <summary>Gets how text is laid out: <see cref="RenderOptions.DisableLigatures"/> turns off the liga, clig and dlig features (FR-SCN-365).</summary>
    internal static TextLayoutOptions LayoutOptions(RenderOptions options)
    {
        return new TextLayoutOptions { DisableLigatures = options.DisableLigatures };
    }

    public void Dispose()
    {
        _created?.Dispose();
    }
}
