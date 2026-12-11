// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace PowerSharp.Animation;

/// <summary>
/// The kind of a media call command (<c>p:cmd@cmd</c> of a call command, spec 20 section 3.5, FR-ANI-072, FR-ANI-420).
/// </summary>
public enum MediaCommandKind
{
    /// <summary>Starts the media (<c>play</c>).</summary>
    Play,

    /// <summary>Pauses the media (<c>pause</c>).</summary>
    Pause,

    /// <summary>Stops the media (<c>stop</c>).</summary>
    Stop,

    /// <summary>Pauses the media when it plays and resumes it when it is paused (<c>togglePause</c>).</summary>
    TogglePause,

    /// <summary>Continues the media after a pause (<c>resume</c>).</summary>
    Resume,

    /// <summary>Starts the media at a position in seconds (<c>playFrom(seconds)</c>).</summary>
    PlayFrom,
}

/// <summary>
/// A media call command that a <see cref="CommandBehavior"/> carries (spec 20 section 3.5, FR-ANI-072, FR-ANI-420, FR-ANI-810): the
/// text of <c>p:cmd@cmd</c> of a command of kind <see cref="CommandKind.Call"/> read into its <see cref="Kind"/> and, for
/// <c>playFrom(seconds)</c>, its <see cref="Seconds"/>.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="TryParse(string?, out MediaCommand)"/> recognizes <c>play</c>, <c>pause</c>, <c>stop</c>, <c>togglePause</c>,
/// <c>resume</c> and <c>playFrom(seconds)</c>, with the case of these words as written; the seconds are a decimal number without sign
/// and without white space, as in <c>playFrom(2.5)</c>. Any other text is not a media command. Parsing and formatting do not depend on
/// the culture, and a command that was parsed formats to its canonical form, which parses to an equal command.
/// </para>
/// <para>PowerSharp never executes a media command: it is data, reported as a timeline event (FR-ANI-810). The default value is <see cref="Play"/>.</para>
/// </remarks>
public readonly record struct MediaCommand
{
    private MediaCommand(MediaCommandKind kind, double seconds)
    {
        Kind = kind;
        Seconds = seconds;
    }

    /// <summary>Gets the command that starts the media (<c>play</c>). Equal to <see langword="default"/>.</summary>
    public static MediaCommand Play => default;

    /// <summary>Gets the command that pauses the media (<c>pause</c>).</summary>
    public static MediaCommand Pause => new(MediaCommandKind.Pause, 0);

    /// <summary>Gets the command that stops the media (<c>stop</c>).</summary>
    public static MediaCommand Stop => new(MediaCommandKind.Stop, 0);

    /// <summary>Gets the command that toggles between pause and play (<c>togglePause</c>).</summary>
    public static MediaCommand TogglePause => new(MediaCommandKind.TogglePause, 0);

    /// <summary>Gets the command that continues the media after a pause (<c>resume</c>).</summary>
    public static MediaCommand Resume => new(MediaCommandKind.Resume, 0);

    /// <summary>Gets the kind of the command.</summary>
    public MediaCommandKind Kind { get; }

    /// <summary>Gets the position in seconds where <see cref="MediaCommandKind.PlayFrom"/> starts the media; 0 for every other kind.</summary>
    public double Seconds { get; }

    /// <summary>Creates the command that starts the media at a position.</summary>
    /// <param name="seconds">The position in seconds, 0 or more.</param>
    /// <returns>The command.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="seconds"/> is negative, NaN or infinite.</exception>
    public static MediaCommand PlayFrom(double seconds)
    {
        // The comparison is false for NaN.
        if (!(seconds >= 0 && double.IsFinite(seconds)))
        {
            throw new ArgumentOutOfRangeException(nameof(seconds), seconds, "The start position of the media must be a finite number of seconds, 0 or more.");
        }

        // Folds -0 into 0, so that equal commands have equal text.
        return new MediaCommand(MediaCommandKind.PlayFrom, seconds == 0 ? 0 : seconds);
    }

    /// <summary>Tries to read the text of a media call command.</summary>
    /// <param name="text">The text, for example <c>togglePause</c> or <c>playFrom(0.0)</c>.</param>
    /// <param name="command">The command, or <c>default</c> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="text"/> is a media command.</returns>
    public static bool TryParse([NotNullWhen(true)] string? text, out MediaCommand command)
    {
        if (text is null)
        {
            command = default;
            return false;
        }

        return TryParse(text.AsSpan(), out command);
    }

    /// <summary>Tries to read the text of a media call command.</summary>
    /// <param name="text">The text.</param>
    /// <param name="command">The command, or <c>default</c> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="text"/> is a media command.</returns>
    public static bool TryParse(ReadOnlySpan<char> text, out MediaCommand command)
    {
        command = default;
        if (text.SequenceEqual("play"))
        {
            return true;
        }

        if (text.SequenceEqual("pause"))
        {
            command = Pause;
            return true;
        }

        if (text.SequenceEqual("stop"))
        {
            command = Stop;
            return true;
        }

        if (text.SequenceEqual("togglePause"))
        {
            command = TogglePause;
            return true;
        }

        if (text.SequenceEqual("resume"))
        {
            command = Resume;
            return true;
        }

        const string Prefix = "playFrom(";
        if (text.Length > Prefix.Length + 1 && text.StartsWith(Prefix, StringComparison.Ordinal) && text[^1] == ')')
        {
            ReadOnlySpan<char> number = text[Prefix.Length..^1];
            if (IsNumber(number)
                && double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds)
                && double.IsFinite(seconds))
            {
                command = PlayFrom(seconds);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Returns the canonical text of the command: the word of the kind, and for <see cref="MediaCommandKind.PlayFrom"/> the seconds with
    /// the shortest digits that round-trip and at least one fractional digit, as in <c>playFrom(2.0)</c>.
    /// </summary>
    /// <returns>The text, independent of the current culture.</returns>
    public override string ToString()
    {
        switch (Kind)
        {
            case MediaCommandKind.Pause:
                return "pause";
            case MediaCommandKind.Stop:
                return "stop";
            case MediaCommandKind.TogglePause:
                return "togglePause";
            case MediaCommandKind.Resume:
                return "resume";
            case MediaCommandKind.PlayFrom:
                string digits = Seconds.ToString("R", CultureInfo.InvariantCulture);
                return digits.AsSpan().ContainsAny('.', 'E') ? "playFrom(" + digits + ")" : "playFrom(" + digits + ".0)";
            default:
                return "play";
        }
    }

    // number = 1*DIGIT [ "." *DIGIT ] [ ("e" / "E") [ "+" / "-" ] 1*DIGIT ] / "." 1*DIGIT, as in the formula grammar (spec 20 section 6.6).
    private static bool IsNumber(ReadOnlySpan<char> text)
    {
        int i = 0;
        int integerDigits = SkipDigits(text, ref i);
        int fractionDigits = 0;
        if (i < text.Length && text[i] == '.')
        {
            i++;
            fractionDigits = SkipDigits(text, ref i);
        }

        if (integerDigits + fractionDigits == 0)
        {
            return false;
        }

        if (i < text.Length && text[i] is 'e' or 'E')
        {
            i++;
            if (i < text.Length && text[i] is '+' or '-')
            {
                i++;
            }

            if (SkipDigits(text, ref i) == 0)
            {
                return false;
            }
        }

        return i == text.Length;
    }

    private static int SkipDigits(ReadOnlySpan<char> text, ref int position)
    {
        int start = position;
        while (position < text.Length && char.IsAsciiDigit(text[position]))
        {
            position++;
        }

        return position - start;
    }
}
