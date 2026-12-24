// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Diffing;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Resources;

namespace PowerSharp.Rendering.Vision;

/// <summary>A row of the legend.</summary>
/// <param name="Number">The number of the badges, or <see langword="null"/> for a change that no page shows, such as one of the notes.</param>
/// <param name="Kind">The kind of the changes.</param>
/// <param name="Text">The kind, the ref and a short description.</param>
internal sealed record DiffLegendRow(int? Number, DiffChangeKind Kind, string Text);

/// <summary>The strip below the slides of a visual diff that says what each number is (spec 40 RR-ENH-001, T40.03.02). It has names of properties and refs, and no text of the decks.</summary>
internal static class DiffLegend
{
    /// <summary>The height of a row in pixels.</summary>
    internal const int RowHeight = 20;

    private const float CapHeight = 9;
    private const int SampleWidth = 28;
    private const int Gap = 8;
    private const string More = "...";

    /// <summary>Describes changes that share a number.</summary>
    /// <param name="number">The number, or <see langword="null"/>.</param>
    /// <param name="changes">The changes, at least one.</param>
    internal static DiffLegendRow Describe(int? number, IReadOnlyList<DiffChange> changes)
    {
        DiffChangeKind kind = KindOf(changes);
        ElementRef[] refs = [.. changes.Select(static change => (change.AfterRef ?? change.BeforeRef)!).Select(static reference => reference.Range is null ? reference : reference.WithRange(null)).Distinct()];
        string[] what = [.. changes.Select(Name).Distinct(StringComparer.Ordinal)];
        string text = kind.ToString().ToLowerInvariant() + " " + refs[0] + (refs.Length > 1 ? " +" + (refs.Length - 1).ToString(CultureInfo.InvariantCulture) : string.Empty) + "  " + string.Join(", ", what);
        return new DiffLegendRow(number, kind, number is null ? text + "  not shown" : text);
    }

    /// <summary>Gets the kind that stands for changes: their own when they agree, else <see cref="DiffChangeKind.Changed"/>.</summary>
    internal static DiffChangeKind KindOf(IReadOnlyList<DiffChange> changes)
    {
        return changes.All(change => change.Kind == changes[0].Kind) ? changes[0].Kind : DiffChangeKind.Changed;
    }

    /// <summary>Draws rows.</summary>
    /// <param name="builder">Takes the drawing, in pixels.</param>
    /// <param name="rows">The rows.</param>
    /// <param name="hidden">How many more rows there are; a last line says so.</param>
    /// <param name="area">Where the legend is.</param>
    /// <param name="ink">The color of the text.</param>
    internal static void Draw(DisplayListBuilder builder, IReadOnlyList<DiffLegendRow> rows, int hidden, PixelBounds area, PaintId ink)
    {
        const int badgeHeight = 16;
        int badgeWidth = rows.Max(static row => row.Number is { } number ? (int?)MarkGlyphs.GetBadgeWidth(number, badgeHeight) : null) ?? 0;
        int y = area.Y;
        foreach (DiffLegendRow row in rows)
        {
            int x = area.X;
            if (row.Number is { } number)
            {
                MarkOverlay.DrawBadge(builder, number, new PixelBounds(x, y + 2, MarkGlyphs.GetBadgeWidth(number, badgeHeight), badgeHeight), DiffOverlay.GetColor(row.Kind));
            }

            x += badgeWidth > 0 ? badgeWidth + Gap : 0;
            DiffOverlay.Draw(builder, row.Kind, new PixelBounds(x, y + 3, SampleWidth, badgeHeight - 2));
            x += SampleWidth + Gap;
            Write(row.Text, x);
            y += RowHeight;
        }

        if (hidden > 0)
        {
            Write(hidden.ToString(CultureInfo.InvariantCulture) + " more", area.X);
        }

        void Write(string text, int x)
        {
            MarkGlyphs.Draw(builder, Shorten(text, area.Right - x), x, y + ((RowHeight - CapHeight) / 2), CapHeight, 1.4f, ink);
        }
    }

    /// <summary>Cuts a text to a width.</summary>
    internal static string Shorten(string text, int width)
    {
        if (MarkGlyphs.Measure(text, CapHeight) <= width)
        {
            return text;
        }

        int length = text.Length;
        while (length > 0 && MarkGlyphs.Measure(text[..length] + More, CapHeight) > width)
        {
            length--;
        }

        return length > 0 ? text[..length] + More : string.Empty;
    }

    private static string Name(DiffChange change)
    {
        string element = change.ElementKind.ToString().ToLowerInvariant();
        return change.PropertyPath is { } path && path != element ? element + " " + path : element;
    }
}
