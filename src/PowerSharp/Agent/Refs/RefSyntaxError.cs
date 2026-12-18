// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;

namespace PowerSharp.AgentInterface;

/// <summary>
/// Why a text is not an element ref: the zero-based UTF-16 position where parsing stopped and a message that says what the grammar
/// expected there (spec 38 section 4.1, FR-AIX-001).
/// </summary>
/// <remarks>
/// The message is written for a person or a model to act on and quotes document or agent text only after
/// <see cref="Primitives.Diagnostics.MessageText.Sanitize(string?)"/>. Resolution failures of a well-formed ref are not syntax errors; they
/// are reported by the resolver.
/// </remarks>
public sealed class RefSyntaxError
{
    internal RefSyntaxError(int position, string message)
    {
        Position = position;
        Message = message;
    }

    /// <summary>Gets the zero-based UTF-16 offset in the text where the error is, from 0 to the length of the text.</summary>
    public int Position { get; }

    /// <summary>Gets the message: what was found and what the grammar expected.</summary>
    public string Message { get; }

    /// <summary>Returns the position and the message, for example <c>position 6: expected the slide id as decimal digits</c>.</summary>
    /// <returns>The text, independent of the current culture.</returns>
    public override string ToString()
    {
        return "position " + Position.ToString(CultureInfo.InvariantCulture) + ": " + Message;
    }
}
