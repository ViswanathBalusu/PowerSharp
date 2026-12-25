// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Import.Html;

/// <summary>The vertical margins and padding between two paragraphs, on one side of the gap: margins that touch collapse to the larger one, and padding keeps them apart (SR-IMP-073).</summary>
internal struct SpaceChain
{
    private double _first;
    private double _middle;
    private double _last;
    private bool _isSplit;

    /// <summary>Gets a value indicating whether a margin or padding is declared.</summary>
    internal bool IsDeclared { get; private set; }

    /// <summary>Gets a value indicating whether a block started or ended here, whatever it declares.</summary>
    internal bool IsTouched { get; private set; }

    /// <summary>Gets the space in points, never negative, or <see langword="null"/> when none is declared.</summary>
    internal readonly double? Total => IsDeclared ? Math.Max(0, _first + _middle + _last) : null;

    /// <summary>Gets the margins at the end that nothing separates from what follows.</summary>
    private readonly double Tail => _isSplit ? _last : _first;

    /// <summary>Adds the margin of a block.</summary>
    /// <param name="points">The margin, or <see langword="null"/> when it is not declared.</param>
    internal void AddMargin(double? points)
    {
        IsTouched = true;
        if (points is not { } margin)
        {
            return;
        }

        IsDeclared = true;
        if (_isSplit)
        {
            _last = Collapse(_last, margin);
        }
        else
        {
            _first = Collapse(_first, margin);
        }
    }

    /// <summary>Adds the padding of a block.</summary>
    /// <param name="points">The padding, or <see langword="null"/> when it is not declared.</param>
    internal void AddPadding(double? points)
    {
        IsTouched = true;
        if (points is not { } padding)
        {
            return;
        }

        IsDeclared = true;
        if (padding > 0)
        {
            _middle += _last + padding;
            _last = 0;
            _isSplit = true;
        }
    }

    /// <summary>Collapses the margins on both sides of a gap: the larger one stays on its side.</summary>
    /// <param name="after">The space after the paragraph before the gap.</param>
    /// <param name="before">The space before the paragraph after it.</param>
    internal static void Collapse(ref SpaceChain after, ref SpaceChain before)
    {
        if (!after.IsDeclared || !before.IsDeclared)
        {
            return;
        }

        double sum = Collapse(after.Tail, before._first);
        if (after.Tail >= before._first)
        {
            after.SetTail(sum);
            before._first = 0;
        }
        else
        {
            after.SetTail(0);
            before._first = sum;
        }
    }

    // CSS 2.2 section 8.3.1: the largest positive margin and the smallest negative one add up.
    private static double Collapse(double a, double b)
    {
        return a >= 0 && b >= 0 ? Math.Max(a, b) : a < 0 && b < 0 ? Math.Min(a, b) : a + b;
    }

    private void SetTail(double points)
    {
        if (_isSplit)
        {
            _last = points;
        }
        else
        {
            _first = points;
        }
    }
}
