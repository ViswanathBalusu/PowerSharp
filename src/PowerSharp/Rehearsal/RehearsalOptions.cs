// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp.Rehearsal;

/// <summary>How the time that a slide takes is estimated (spec 40 EN-15, FR-ENH-280).</summary>
/// <remarks>The record is immutable; change a copy with a <c>with</c> expression.</remarks>
public sealed record RehearsalOptions : OptionsBase
{
    /// <summary>The default of <see cref="WordsPerMinute"/>: 130.</summary>
    public const double DefaultWordsPerMinute = 130;

    /// <summary>The default of <see cref="CjkCharactersPerWord"/>: 2.</summary>
    public const double DefaultCjkCharactersPerWord = 2;

    /// <summary>Gets the default options.</summary>
    public static RehearsalOptions Default { get; } = new();

    /// <summary>Gets how many words the speaker says in a minute, from 1 to 1,000. The default is <see cref="DefaultWordsPerMinute"/>.</summary>
    public double WordsPerMinute { get; init; } = DefaultWordsPerMinute;

    /// <summary>
    /// Gets how many Chinese, Japanese or Korean characters count as one word, from 0.1 to 100, because this text does not separate all its words. The default is
    /// <see cref="DefaultCjkCharactersPerWord"/>.
    /// </summary>
    public double CjkCharactersPerWord { get; init; } = DefaultCjkCharactersPerWord;

    /// <summary>Gets the speaking time of a slide whose notes are missing or have no words, from zero to one day. The default is zero.</summary>
    public TimeSpan TimeWithoutNotes { get; init; } = TimeSpan.Zero;

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">A value is out of its range.</exception>
    public override void Validate()
    {
        if (!(WordsPerMinute is >= 1 and <= 1_000))
        {
            ThrowInvalid(nameof(WordsPerMinute), "WordsPerMinute must be from 1 to 1000.");
        }

        if (!(CjkCharactersPerWord is >= 0.1 and <= 100))
        {
            ThrowInvalid(nameof(CjkCharactersPerWord), "CjkCharactersPerWord must be from 0.1 to 100.");
        }

        if (TimeWithoutNotes < TimeSpan.Zero || TimeWithoutNotes > TimeSpan.FromDays(1))
        {
            ThrowInvalid(nameof(TimeWithoutNotes), "TimeWithoutNotes must be from zero to one day.");
        }
    }
}
