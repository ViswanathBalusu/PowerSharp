// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Svg;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Scene;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Text;

/// <summary>Turns the glyphs of the <c>SVG</c> table into drawing commands with the SVG interpreter of spec 14 (FR-LYT-336, FR-LYT-432).</summary>
internal static class SvgGlyphRenderer
{
    /// <summary>Reads a glyph, or <see langword="null"/> when the face has no SVG form of it that draws something.</summary>
    internal static ColorGlyphContent? Read(PageBuildState page, in ColorGlyphKey key)
    {
        if (key.Face.GetSvgGlyphDocument(key.GlyphId) is not { } data || page.Request.Caches.ColorGlyphs.Documents.Get(data, page.CancellationToken) is not { } document)
        {
            return null;
        }

        try
        {
            var options = new SvgGlyphOptions
            {
                UnitsPerEm = key.Face.UnitsPerEm,
                TextColor = key.TextColor,
                Palette = key.Face.GetColorPalette(),
                Diagnostics = page.Options.Diagnostics,
            };
            return document.InterpretGlyph("glyph" + key.GlyphId.ToString(CultureInfo.InvariantCulture), options, page.CancellationToken) is { Content.CommandCount: > 0 } image
                ? new ColorGlyphContent(ColorGlyphFormats.Svg, image.Content, Matrix3x2.CreateScale(1f / key.Face.UnitsPerEm, -1f / key.Face.UnitsPerEm))
                : null;
        }
        catch (Exception exception) when (exception is ImageDecodeException or ResourceLimitExceededException)
        {
            return null;
        }
    }
}

/// <summary>The parsed documents of <c>SVG</c> tables: one document often has many glyphs. Thread-safe and bounded.</summary>
internal sealed class SvgGlyphDocuments
{
    private const int Capacity = 64;

    private readonly ConcurrentDictionary<ReadOnlyMemory<byte>, Lazy<SvgDocument?>> _documents = [];

    /// <summary>Gets a document, or <see langword="null"/> when it cannot be read.</summary>
    internal SvgDocument? Get(ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        if (!_documents.TryGetValue(data, out Lazy<SvgDocument?>? entry))
        {
            entry = new Lazy<SvgDocument?>(() => Load(data, ct), LazyThreadSafetyMode.ExecutionAndPublication);
            if (_documents.Count < Capacity)
            {
                entry = _documents.GetOrAdd(data, entry);
            }
        }

        try
        {
            return entry.Value;
        }
        catch (OperationCanceledException)
        {
            _ = _documents.TryRemove(data, out _);
            throw;
        }
    }

    /// <summary>Drops everything.</summary>
    internal void Clear()
    {
        _documents.Clear();
    }

    private static SvgDocument? Load(ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        if (data.Length > ResourceLimits.Server.MaxXmlPartBytes)
        {
            return null;
        }

        try
        {
            return SvgDocument.Load(data.Span, new SvgLoadOptions(), ct);
        }
        catch (Exception exception) when (exception is ImageDecodeException or ResourceLimitExceededException)
        {
            return null;
        }
    }
}
