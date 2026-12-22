// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors;
using PowerSharp.Text.Fonts.OpenType;

namespace PowerSharp.Text.Fonts.Color;

/// <summary>
/// The layered glyphs of a <c>COLR</c> table of version 0 (OpenType 1.9.1, "COLR — Color Table"; FR-LYT-334): a glyph is a list of
/// glyphs, each filled with one palette color, from the bottom to the top.
/// </summary>
internal static class ColrV0
{
    private const int BaseGlyphSize = 6;
    private const int LayerSize = 4;

    /// <summary>Reads the layers of a glyph.</summary>
    /// <param name="graph">The table with its palette and limits.</param>
    /// <param name="glyphId">The glyph.</param>
    /// <param name="textColor">The color of the text.</param>
    /// <returns>The layers, or <see langword="null"/> when the glyph has none.</returns>
    public static ColrNode? Read(ColrTable graph, ushort glyphId, ColorF textColor)
    {
        ReadOnlySpan<byte> data = graph.Data.Span;
        var reader = new FontDataReader(data);
        _ = reader.ReadUInt16();
        int count = reader.ReadUInt16();
        uint baseGlyphs = reader.ReadUInt32();
        uint layers = reader.ReadUInt32();
        int layerCount = reader.ReadUInt16();
        if (reader.IsFaulted || count == 0 || !FontDataReader.IsRangeValid(data.Length, baseGlyphs, (long)count * BaseGlyphSize))
        {
            return null;
        }

        int low = 0;
        int high = count - 1;
        while (low <= high)
        {
            int middle = (low + high) >>> 1;
            var record = new FontDataReader(data.Slice((int)baseGlyphs + (middle * BaseGlyphSize), BaseGlyphSize));
            int current = record.ReadUInt16();
            if (current < glyphId)
            {
                low = middle + 1;
            }
            else if (current > glyphId)
            {
                high = middle - 1;
            }
            else
            {
                int first = record.ReadUInt16();
                int number = record.ReadUInt16();
                if (first + number > layerCount || number > TextLimits.MaxColorGlyphPaints
                    || !FontDataReader.IsRangeValid(data.Length, layers + ((long)first * LayerSize), (long)number * LayerSize))
                {
                    graph.Diagnostics.Fault(baseGlyphs, "The layers of a color glyph lie outside the table or are too many; the glyph is drawn without them.");
                    return null;
                }

                return ReadLayers(graph, data.Slice((int)(layers + (first * LayerSize)), number * LayerSize), textColor);
            }
        }

        return null;
    }

    private static ColrNode.Layers ReadLayers(ColrTable graph, ReadOnlySpan<byte> records, ColorF textColor)
    {
        var reader = new FontDataReader(records);
        var layers = new ColrNode[records.Length / LayerSize];
        for (int i = 0; i < layers.Length; i++)
        {
            ushort glyph = reader.ReadUInt16();
            int index = reader.ReadUInt16();
            if (glyph < graph.GlyphCount && graph.Palette.TryGetColor(index, 1f, textColor, out ColorF color))
            {
                layers[i] = new ColrNode.Glyph(glyph, new ColrNode.Fill(ColrFill.Solid(color)));
            }
            else
            {
                graph.Diagnostics.Fault(0, "A layer of a color glyph names a glyph or a palette entry that the font does not have; the layer is left out.");
                layers[i] = ColrNode.Nothing;
            }
        }

        return new ColrNode.Layers(layers);
    }
}
