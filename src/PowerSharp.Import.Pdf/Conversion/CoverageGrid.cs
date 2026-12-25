// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Import.Pdf.Document;

namespace PowerSharp.Import.Pdf.Conversion;

/// <summary>
/// Measures how much of an area rectangles cover together. The area is a grid of 256 by 256 cells, and a cell counts when its center is covered, so the time does not depend on how the
/// rectangles overlap and the error is less than one percent for each of a few rectangles.
/// </summary>
/// <param name="area">The area.</param>
internal sealed class CoverageGrid(PdfRectangle area)
{
    private const int Size = 256;
    private const int WordBits = 64;
    private const int Words = Size / WordBits;

    private readonly ulong[] _cells = new ulong[Size * Words];

    /// <summary>Gets the part of the area that is covered, from 0 to 1.</summary>
    public double Fraction
    {
        get
        {
            int count = 0;
            foreach (ulong cells in _cells)
            {
                count += BitOperations.PopCount(cells);
            }

            return count / (double)(Size * Size);
        }
    }

    /// <summary>Adds a rectangle.</summary>
    /// <param name="rectangle">The rectangle. What is outside of the area does not count.</param>
    public void Add(in PdfRectangle rectangle)
    {
        PdfRectangle part = rectangle.Intersect(area);
        if (part.IsEmpty || area.IsEmpty)
        {
            return;
        }

        int left = GetFirst(part.X0 - area.X0, area.Width);
        int right = GetFirst(part.X1 - area.X0, area.Width);
        int top = GetFirst(part.Y0 - area.Y0, area.Height);
        int bottom = GetFirst(part.Y1 - area.Y0, area.Height);
        for (int word = 0; word < Words; word++)
        {
            int from = Math.Clamp(left - (word * WordBits), 0, WordBits);
            int to = Math.Clamp(right - (word * WordBits), 0, WordBits);
            if (from >= to)
            {
                continue;
            }

            ulong cells = (to == WordBits ? ulong.MaxValue : (1UL << to) - 1) & (ulong.MaxValue << from);
            for (int row = top; row < bottom; row++)
            {
                _cells[(row * Words) + word] |= cells;
            }
        }
    }

    // The first cell whose center is not before a distance from the edge of the area.
    private static int GetFirst(double distance, double length)
    {
        return (int)Math.Clamp(Math.Ceiling((distance / length * Size) - 0.5), 0, Size);
    }
}
