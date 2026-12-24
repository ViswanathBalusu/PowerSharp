// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.Rendering.Vision;
using PowerSharp.Shapes;

namespace PowerSharp.Agents;

/// <summary>
/// What is where on the image of a slide (FR-AGT-161). The element at a position is the last entry whose bounds contain it; the entry before that is the element below.
/// </summary>
/// <param name="Slide">The slide.</param>
/// <param name="Rev">The <see cref="SlideSummary.Rev"/> of the slide, the same as that of the image.</param>
/// <param name="DeckVersion">The version of the deck.</param>
/// <param name="Width">The width of the image in pixels.</param>
/// <param name="Height">The height of the image in pixels.</param>
/// <param name="Scale">How many pixels a point of the slide has.</param>
/// <param name="Scope">Which elements are listed.</param>
/// <param name="Entries">The elements, back to front.</param>
public sealed record HitMap(
    ElementRef Slide, long Rev, long DeckVersion, int Width, int Height, float Scale, MarkScope Scope, IReadOnlyList<HitMapEntry> Entries)
{
    /// <summary>Writes the map as JSON, for a front end.</summary>
    /// <returns>The JSON text; equal maps give equal text.</returns>
    public string ToJson()
    {
        return Encoding.UTF8.GetString(JsonSerializer.SerializeToUtf8Bytes(this, HitMapJsonContext.Default.HitMap));
    }

    internal static HitMap Of(VisionImage image, ElementRef slide, long rev, long deckVersion)
    {
        HitMapEntry[] entries = [.. image.Marks.Entries.Select(static entry => new HitMapEntry(entry.Ref, entry.Kind, entry.Bounds))];
        return new HitMap(slide, rev, deckVersion, image.Width, image.Height, image.Scale, image.Marks.Scope, Array.AsReadOnly(entries));
    }
}

/// <summary>An element on the image of a slide.</summary>
/// <param name="Ref">The element.</param>
/// <param name="Kind">What it is.</param>
/// <param name="Bounds">The rectangle around the element as it is drawn, in pixels of the image.</param>
public sealed record HitMapEntry(ElementRef Ref, ShapeKind Kind, PixelBounds Bounds);
