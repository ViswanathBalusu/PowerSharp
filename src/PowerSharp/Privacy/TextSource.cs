// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;

namespace PowerSharp.Privacy;

/// <summary>Content that is written back once after the texts in it were masked.</summary>
internal abstract class RedactionUnit
{
    /// <summary>Gets or sets whether a text was masked.</summary>
    public bool IsChanged { get; set; }

    /// <summary>Writes the content back. Not called when nothing was masked.</summary>
    /// <returns><see langword="false"/> when the content does not take it.</returns>
    public abstract bool Commit();
}

/// <summary>Makes the text that takes the place of a match.</summary>
/// <param name="Mask">The fixed text, or <see langword="null"/> to repeat the mask character.</param>
internal readonly record struct MaskWriter(string? Mask)
{
    /// <summary>What stands for a match in a link target, which has no room for other characters.</summary>
    public const string Address = "redacted";

    /// <summary>Gives the mask of a piece of a match.</summary>
    /// <param name="length">The length of the piece.</param>
    /// <param name="isFirst">Whether it is the first piece: a fixed text is written once.</param>
    /// <param name="isAddress">Whether it stands in a link target.</param>
    public string Write(int length, bool isFirst, bool isAddress = false)
    {
        string? fixedText = isAddress ? Address : Mask;
        return fixedText is null ? new string(RedactionOptions.DefaultMaskCharacter, length) : isFirst ? fixedText : string.Empty;
    }
}

/// <summary>A piece of the text of a source that one object holds, for example a run.</summary>
/// <param name="Start">The index in the text of the source.</param>
/// <param name="Length">The number of UTF-16 code units.</param>
/// <param name="Set">Gives the object another text.</param>
internal readonly record struct TextPiece(int Start, int Length, Action<string> Set);

/// <summary>A text of a presentation that the detectors look at (T40.13.01).</summary>
internal abstract class TextSource
{
    protected TextSource(PiiPlace place, ElementRef? reference, string? partName, string text)
    {
        Place = place;
        Ref = reference;
        PartName = partName;
        Text = text;
    }

    public PiiPlace Place { get; }

    /// <summary>Gets the ref of the object that holds the text, or <see langword="null"/>.</summary>
    public ElementRef? Ref { get; }

    /// <summary>Gets the part that holds the text when no ref leads to it, or <see langword="null"/>.</summary>
    public string? PartName { get; }

    public string Text { get; }

    /// <summary>Gets the content that the text belongs to when it is written back as a whole.</summary>
    public RedactionUnit? Unit { get; init; }

    /// <summary>Gets why the text cannot be masked, or <see langword="null"/>.</summary>
    public PiiNotCoveredReason? Blocked { get; init; }

    /// <summary>Gets or sets the frame of the chart that holds the text, or <see langword="null"/>.</summary>
    public ChartFrame? Chart { get; set; }

    /// <summary>Masks ranges of the text.</summary>
    /// <param name="ranges">The ranges, sorted, without overlap.</param>
    /// <param name="mask">What takes their place.</param>
    /// <returns><see langword="false"/> when an object does not take its text.</returns>
    public abstract bool Apply(IReadOnlyList<(int Start, int End)> ranges, MaskWriter mask);
}

/// <summary>A text that objects of the model hold, one or several in a row.</summary>
internal sealed class ObjectTextSource : TextSource
{
    private const int MaxNumbers = 1000;

    public ObjectTextSource(PiiPlace place, ElementRef? reference, string? partName, string text, IReadOnlyList<TextPiece> pieces)
        : base(place, reference, partName, text)
    {
        Pieces = pieces;
    }

    /// <summary>Gets the pieces in the order of the text. What lies between two of them, such as a line break, cannot be masked.</summary>
    public IReadOnlyList<TextPiece> Pieces { get; }

    /// <summary>Gets whether the text is a link target.</summary>
    public bool IsAddress { get; init; }

    public override bool Apply(IReadOnlyList<(int Start, int End)> ranges, MaskWriter mask)
    {
        bool isDone = true;
        var started = new HashSet<int>();
        foreach (TextPiece piece in Pieces)
        {
            StringBuilder? changed = null;
            int from = piece.Start;
            int end = piece.Start + piece.Length;
            for (int i = 0; i < ranges.Count; i++)
            {
                int start = Math.Max(ranges[i].Start, piece.Start);
                int stop = Math.Min(ranges[i].End, end);
                if (start >= stop)
                {
                    continue;
                }

                changed ??= new StringBuilder(piece.Length);
                changed.Append(Text, from, start - from).Append(mask.Write(stop - start, started.Add(i), IsAddress));
                from = stop;
            }

            if (changed is not null)
            {
                isDone &= TrySet(piece, changed.Append(Text, from, end - from).ToString());
            }
        }

        Unit?.IsChanged = true;
        return isDone;
    }

    // Names that had to differ can be equal once they are masked, so a refused text gets a number. The refusal itself can quote the name and goes no further.
    private static bool TrySet(TextPiece piece, string text)
    {
        for (int number = 1; number <= MaxNumbers; number++)
        {
            try
            {
                piece.Set(number == 1 ? text : string.Create(CultureInfo.InvariantCulture, $"{text} ({number})"));
                return true;
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or NotSupportedException or FormatException)
            {
                if (exception is ObjectDisposedException)
                {
                    throw;
                }
            }
        }

        return false;
    }
}

/// <summary>A text of content that is dropped as a whole when there is a match in it.</summary>
internal sealed class DroppedTextSource : TextSource
{
    public DroppedTextSource(PiiPlace place, ElementRef? reference, string text, RedactionUnit unit)
        : base(place, reference, null, text)
    {
        Unit = unit;
    }

    public override bool Apply(IReadOnlyList<(int Start, int End)> ranges, MaskWriter mask)
    {
        Unit!.IsChanged = true;
        return true;
    }
}
