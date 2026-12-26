// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Text.Layout;

/// <summary>
/// Chooses the line ends of a paragraph by the total-fit method of Knuth and Plass ("Breaking Paragraphs into Lines", 1981), without hyphenation
/// (FR-LYT-196): of all ways to divide the text it takes the one with the fewest lines and, among those, with the least sum of demerits.
/// </summary>
/// <remarks>
/// <para>
/// The caller walks through the text once: for each offset where a line can start (<see cref="IsStart"/>) it adds the ends that this line can have, which
/// makes these ends starts of their own. <see cref="Solve"/> then goes from the end of the text back and finds the best end for each start. So there is
/// an answer also for a start that is not on the best way, which a line needs that had to end earlier than planned.
/// </para>
/// <para>
/// Differences from the paper: the number of lines comes first, so that text which fits into its box still does; there are no fitness classes, because
/// lines are only stretched and never shrunk; and the only penalty is that of a soft hyphen.
/// </para>
/// </remarks>
internal sealed class OptimalLineBreaker
{
    /// <summary>The penalty of a line that ends with the hyphen of a soft hyphen.</summary>
    internal const double HyphenPenalty = 50;

    private readonly bool[] _isStart;
    private readonly int[] _ends;
    private readonly List<(int Offset, int FirstCandidate)> _starts = [];
    private readonly List<(int End, double Demerits)> _candidates = [];

    /// <summary>Initializes the search for a text; its first line starts at 0.</summary>
    /// <param name="length">The length of the text in code units.</param>
    internal OptimalLineBreaker(int length)
    {
        _isStart = new bool[length + 1];
        _ends = new int[length + 1];
        _isStart[0] = true;
    }

    /// <summary>Computes the demerits of a line: the square of 1, the badness (100 times the cube of the stretch ratio) and the penalty.</summary>
    /// <param name="slackPt">The width that the text of the line leaves free, in points.</param>
    /// <param name="stretchPt">The width that a line may leave free and still look good, in points.</param>
    /// <param name="penalty">The penalty of the place where the line ends.</param>
    internal static double GetDemerits(double slackPt, double stretchPt, double penalty = 0)
    {
        double ratio = Math.Max(0, slackPt) / stretchPt;
        double sum = 1 + (100 * ratio * ratio * ratio) + penalty;
        return sum * sum;
    }

    /// <summary>Tells whether a line can start at an offset, as far as the lines before it were added.</summary>
    internal bool IsStart(int offset)
    {
        return _isStart[offset];
    }

    /// <summary>Begins the ends of the lines that start at an offset. The offsets come in ascending order.</summary>
    internal void BeginLine(int offset)
    {
        _starts.Add((offset, _candidates.Count));
    }

    /// <summary>Adds an end of the lines that were begun last.</summary>
    /// <param name="end">The offset after the line, which is after its start.</param>
    /// <param name="demerits">The demerits of the line.</param>
    internal void AddEnd(int end, double demerits)
    {
        _isStart[end] = true;
        _candidates.Add((end, demerits));
    }

    /// <summary>Finds the best end for each start. Of equal ways it takes the one with the longer line first.</summary>
    internal void Solve()
    {
        int[] lines = new int[_isStart.Length];
        double[] demerits = new double[_isStart.Length];
        int stop = _candidates.Count;
        for (int i = _starts.Count - 1; i >= 0; i--)
        {
            (int offset, int first) = _starts[i];
            for (int j = stop - 1; j >= first; j--)
            {
                (int end, double own) = _candidates[j];
                int count = lines[end] + 1;
                double sum = demerits[end] + own;
                if (_ends[offset] == 0 || count < lines[offset] || (count == lines[offset] && sum < demerits[offset]))
                {
                    _ends[offset] = end;
                    lines[offset] = count;
                    demerits[offset] = sum;
                }
            }

            stop = first;
        }
    }

    /// <summary>Gets the best end of a line after <see cref="Solve"/>.</summary>
    /// <param name="start">The offset where the line starts.</param>
    /// <returns>The offset after the line, or 0 when no line was expected to start there.</returns>
    internal int GetEnd(int start)
    {
        return _ends[start];
    }
}
