// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;

namespace PowerSharp.Fuzz.Targets;

/// <summary>Helpers of the targets whose parsers take text.</summary>
internal static class TextInput
{
    /// <summary>The result of a parser that rejected the input through its API.</summary>
    public const string SyntaxError = "syntax-error";

    /// <summary>The result of a parser that rejected the input because it exceeded one of the parser's own limits.</summary>
    public const string LimitExceeded = "limit";

    /// <summary>The result of a parser that accepted the input.</summary>
    public const string Ok = "ok";

    /// <summary>
    /// The result of a parser that rejected the input at a position, with the bucket of the position (<see cref="Engine.Bucket"/>): how far
    /// the parser got is the most useful feedback a grammar gives, and the bucket keeps the number of labels small.
    /// </summary>
    /// <param name="position">The position of the error.</param>
    /// <returns>The outcome label.</returns>
    public static string SyntaxErrorAt(int position)
    {
        return string.Concat(SyntaxError, "@", Engine.Bucket(position).ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>Decodes the input as UTF-8, replacing invalid sequences with U+FFFD, as a reader of a text part would.</summary>
    /// <param name="input">The input bytes.</param>
    /// <returns>The text.</returns>
    public static string Decode(ReadOnlySpan<byte> input)
    {
        return Encoding.UTF8.GetString(input);
    }

    /// <summary>Encodes seed texts as UTF-8.</summary>
    /// <param name="texts">The seeds.</param>
    /// <returns>The seed inputs.</returns>
    public static IReadOnlyList<ReadOnlyMemory<byte>> Seeds(params string[] texts)
    {
        return [.. texts.Select(static text => new ReadOnlyMemory<byte>(Encoding.UTF8.GetBytes(text)))];
    }
}
