// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;
using PowerSharp.Text.Fonts.OpenType;

namespace PowerSharp.Text.Fonts;

/// <summary>
/// A four-byte OpenType tag, such as the table tag <c>head</c> or <c>CFF </c> (OpenType 1.9.1, "Data types": <c>Tag</c>), held as the
/// big-endian <c>uint32</c> the font stores. <see cref="FontFace.GetTable"/> takes one.
/// </summary>
/// <remarks>
/// A tag is a low-level value of the font file (IR-LYT-004); equality compares the four bytes.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public readonly struct OpenTypeTag : IEquatable<OpenTypeTag>
{
    /// <summary>Initializes a tag from its big-endian value: the first character in the high byte.</summary>
    /// <param name="value">The value, for example <c>0x68656164</c> for <c>head</c>.</param>
    public OpenTypeTag(uint value)
    {
        Value = value;
    }

    /// <summary>Gets the tag as a big-endian <c>uint32</c>: the first character in the high byte.</summary>
    public uint Value { get; }

    /// <summary>Tells whether two tags are equal.</summary>
    /// <param name="left">The first tag.</param>
    /// <param name="right">The second tag.</param>
    /// <returns><see langword="true"/> when the four bytes are equal.</returns>
    public static bool operator ==(OpenTypeTag left, OpenTypeTag right)
    {
        return left.Equals(right);
    }

    /// <summary>Tells whether two tags differ.</summary>
    /// <param name="left">The first tag.</param>
    /// <param name="right">The second tag.</param>
    /// <returns><see langword="true"/> when the four bytes differ.</returns>
    public static bool operator !=(OpenTypeTag left, OpenTypeTag right)
    {
        return !left.Equals(right);
    }

    /// <summary>Makes a tag from text of one to four printable ASCII characters; a shorter text is padded with spaces, as OpenType does (<c>"CFF"</c> is <c>"CFF "</c>).</summary>
    /// <param name="text">The characters, each from U+0020 to U+007E.</param>
    /// <returns>The tag.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> is empty, longer than four characters, or has a character outside U+0020 to U+007E.</exception>
    public static OpenTypeTag Create(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length is 0 or > 4)
        {
            throw new ArgumentException("A tag has one to four characters.", nameof(text));
        }

        foreach (char c in text)
        {
            if (c is < ' ' or > '~')
            {
                throw new ArgumentException("A tag has only printable ASCII characters (U+0020 to U+007E).", nameof(text));
            }
        }

        return new OpenTypeTag(SfntTag.Make(text));
    }

    /// <summary>Tells whether another tag has the same four bytes.</summary>
    /// <param name="other">The other tag.</param>
    /// <returns><see langword="true"/> when the tags are equal.</returns>
    public bool Equals(OpenTypeTag other)
    {
        return Value == other.Value;
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return obj is OpenTypeTag other && Equals(other);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        return (int)Value;
    }

    /// <summary>Formats the tag as its four characters; a byte outside printable ASCII is shown as <c>?</c>.</summary>
    /// <returns>Four characters, such as <c>CFF </c>.</returns>
    public override string ToString()
    {
        return SfntTag.ToText(Value);
    }
}
