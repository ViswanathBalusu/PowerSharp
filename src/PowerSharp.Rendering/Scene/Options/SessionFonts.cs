// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Text;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The fonts of a session (FR-SCN-361): the provider of <see cref="RenderOptions.Fonts"/> (sources, default fonts, substitution rules), made when
/// the session is created, with the fonts that the presentation embeds laid over it. Obfuscated embedded fonts are not loaded.
/// </summary>
internal sealed class SessionFonts : IDisposable
{
    private readonly FontProvider? _created;
    private readonly FontProvider? _layered;

    private SessionFonts(IFontProvider provider, FontProvider? created, FontProvider? layered)
    {
        Provider = provider;
        _created = created;
        _layered = layered;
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
        IFontProvider provider = given ?? (options.Fonts == FontOptions.Default
            ? PowerSharpTextDefaults.FontProvider
            : created = FontProvider.Create(options.Fonts, options.Diagnostics));
        FontProvider? layered = null;
        if (provider is FontProvider own && LoadEmbedded(presentation) is { Count: > 0 } faces)
        {
            FontProvider result = own.WithDocumentFonts(faces);
            if (!ReferenceEquals(result, own))
            {
                layered = result;
                provider = result;
            }
        }

        return new SessionFonts(provider, created, layered);
    }

    /// <summary>Gets how text is laid out: <see cref="RenderOptions.DisableLigatures"/> turns off the liga, clig and dlig features (FR-SCN-365).</summary>
    internal static TextLayoutOptions LayoutOptions(RenderOptions options)
    {
        return new TextLayoutOptions { DisableLigatures = options.DisableLigatures };
    }

    public void Dispose()
    {
        _layered?.Dispose();
        _created?.Dispose();
    }

    private static List<FontFace> LoadEmbedded(Presentation presentation)
    {
        var faces = new List<FontFace>();
        foreach (EmbeddedFont font in presentation.Fonts.EmbeddedFonts)
        {
            if (font.Format == EmbeddedFontFormat.Obfuscated)
            {
                continue;
            }

            foreach (IBlobSource? data in (ReadOnlySpan<IBlobSource?>)[font.Regular, font.Bold, font.Italic, font.BoldItalic])
            {
                if (data is null)
                {
                    continue;
                }

                byte[] bytes = new byte[checked((int)data.Length)];
                using (Stream content = data.OpenRead())
                {
                    content.ReadExactly(bytes);
                }

                // Damaged data gives no face.
                faces.AddRange(FontFace.Load(bytes));
            }
        }

        return faces;
    }
}
