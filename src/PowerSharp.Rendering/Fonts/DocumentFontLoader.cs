// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Runtime.CompilerServices;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;
using TextDescriptors = PowerSharp.Text.Diagnostics.DiagnosticDescriptors;

namespace PowerSharp.Rendering.Fonts;

/// <summary>A style of an embedded font with its face.</summary>
/// <param name="Font">The entry.</param>
/// <param name="Style">The style: 0 for regular, 1 for bold, 2 for italic, 3 for bold italic.</param>
/// <param name="Face">The face, or <see langword="null"/> when the data cannot be read.</param>
internal readonly record struct EmbeddedFace(EmbeddedFont Font, int Style, FontFace? Face);

/// <summary>
/// The embedded fonts of a presentation as fonts for layout (FR-LYT-049, SR-LYT-005). The content of a part tells its format, whatever its content type says. The faces are
/// read once for a list of embedded fonts and stay as long as the presentation has that list.
/// </summary>
internal sealed class DocumentFontLoader
{
    /// <summary>The number of styles of an entry.</summary>
    internal const int StyleCount = 4;

    private static readonly ConditionalWeakTable<ImmutableList<EmbeddedFont>, DocumentFontLoader> s_loaded = [];

    private readonly Lazy<EmbeddedFace[]> _faces;
    private Layered? _layered;

    private DocumentFontLoader(ImmutableList<EmbeddedFont> fonts)
    {
        _faces = new Lazy<EmbeddedFace[]>(() => Read(fonts));
    }

    /// <summary>Gets the embedded styles that have data, in document order.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="reporter">Receives PS1206 for every font that cannot be read, or <see langword="null"/>.</param>
    internal static IReadOnlyList<EmbeddedFace> Load(Presentation presentation, DiagnosticsReporter? reporter = null)
    {
        ImmutableList<EmbeddedFont> fonts = presentation.EmbeddedFontList;
        if (fonts.IsEmpty)
        {
            return [];
        }

        EmbeddedFace[] faces = Get(fonts)._faces.Value;
        foreach (EmbeddedFace face in faces)
        {
            if (face.Face is null)
            {
                string? part = face.Style < face.Font.PartNames.Length ? face.Font.PartNames[face.Style] : null;
                reporter?.Report(
                    TextDescriptors.EmbeddedFontDataUndecodableOrMissing,
                    part is null ? null : new DiagnosticLocation(PartName: part),
                    deduplicationKey: "embeddedFont:" + (part ?? face.Font.Typeface + ":" + face.Style.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            }
        }

        return faces;
    }

    /// <summary>Lays the embedded fonts of a presentation over a provider. The provider does not change.</summary>
    /// <param name="presentation">The presentation, or <see langword="null"/> for none.</param>
    /// <param name="provider">The provider. One that is not a <see cref="FontProvider"/> is returned as it is.</param>
    /// <param name="reporter">Receives PS1206 for every font that cannot be read, or <see langword="null"/>.</param>
    /// <returns>The provider with the fonts, or <paramref name="provider"/> when there are none. The caller does not dispose of it.</returns>
    internal static IFontProvider Layer(Presentation? presentation, IFontProvider provider, DiagnosticsReporter? reporter = null)
    {
        if (presentation is null || provider is not FontProvider own || presentation.EmbeddedFontList is not { IsEmpty: false } fonts)
        {
            return provider;
        }

        IReadOnlyList<EmbeddedFace> loaded = Load(presentation, reporter);
        DocumentFontLoader loader = Get(fonts);
        if (loader._layered is { } known && (ReferenceEquals(known.Base, own) || ReferenceEquals(known.Provider, own)))
        {
            return known.Provider;
        }

        var faces = new List<FontFace>(loaded.Count);
        foreach (EmbeddedFace face in loaded)
        {
            if (face.Face is not null)
            {
                faces.Add(face.Face);
            }
        }

        if (faces.Count == 0)
        {
            return provider;
        }

        var layered = new Layered(own, own.WithDocumentFonts(faces));
        loader._layered = layered;
        return layered.Provider;
    }

    /// <summary>Reads the whole content of a blob.</summary>
    internal static byte[] ReadAll(IBlobSource data)
    {
        byte[] bytes = new byte[checked((int)data.Length)];
        using Stream content = data.OpenRead();
        content.ReadExactly(bytes);
        return bytes;
    }

    private static DocumentFontLoader Get(ImmutableList<EmbeddedFont> fonts)
    {
        return s_loaded.GetValue(fonts, static key => new DocumentFontLoader(key));
    }

    private static EmbeddedFace[] Read(ImmutableList<EmbeddedFont> fonts)
    {
        var faces = new List<EmbeddedFace>();
        foreach (EmbeddedFont font in fonts)
        {
            for (int style = 0; style < StyleCount; style++)
            {
                if (font.GetData(style) is { } data)
                {
                    faces.Add(new EmbeddedFace(font, style, Read(data, style < font.PartNames.Length ? font.PartNames[style] : null)));
                }
            }
        }

        return [.. faces];
    }

    private static FontFace? Read(IBlobSource data, string? partName)
    {
        // A font that large is not read (Font.MaxFileSize).
        if (data.Length > TextLimits.MaxFileSize)
        {
            return null;
        }

        byte[] bytes = ReadAll(data);
        if (FontFormatSniffer.Detect(bytes) == FontDataFormat.Unknown && partName is not null && OdttfObfuscation.TryGetKey(partName, out Guid key))
        {
            OdttfObfuscation.Apply(bytes, key);
        }

        // Of a collection the first face counts, as in PowerPoint; damaged data gives none.
        return FontFace.Load(bytes, new FontLoadOptions { SourceName = partName }) is [var face, ..] ? face : null;
    }

    private sealed record Layered(FontProvider Base, FontProvider Provider);
}
