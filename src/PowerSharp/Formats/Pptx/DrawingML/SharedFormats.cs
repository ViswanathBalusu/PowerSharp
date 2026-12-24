// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Formatting;

namespace PowerSharp.Formats.Pptx.DrawingML;

/// <summary>
/// Gives the shapes of a part that have equal formatting the same records (NFR-FMT-006). The records are immutable, and the pool goes away with the
/// reader of the part.
/// </summary>
internal sealed class SharedFormats
{
    // A part with more different formats than this keeps the later ones apart.
    private const int MaxRecords = 4096;

    private readonly Dictionary<Fill, Fill> _fills = [];
    private readonly Dictionary<LineProperties, LineProperties> _lines = [];
    private readonly Dictionary<ShapeFormatReadDetails, ShapeFormatReadDetails> _details = [];

    /// <summary>Gets the first fill of the part that equals a fill. Pictures stay apart, because their images are counted.</summary>
    public Fill? Share(Fill? fill)
    {
        return fill is null or PictureFill ? fill : Share(_fills, fill);
    }

    /// <summary>Gets the first line of the part that equals a line.</summary>
    public LineProperties Share(LineProperties line)
    {
        return line.Fill is PictureFill ? line : Share(_lines, line);
    }

    /// <summary>Gets the first details of the part that hold the same as others.</summary>
    public ShapeFormatReadDetails Share(ShapeFormatReadDetails details)
    {
        return Share(_details, details);
    }

    private static T Share<T>(Dictionary<T, T> known, T value)
        where T : class
    {
        if (known.TryGetValue(value, out T? first))
        {
            return first;
        }

        if (known.Count < MaxRecords)
        {
            known.Add(value, value);
        }

        return value;
    }
}
