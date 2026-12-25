// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;

namespace PowerSharp.RichText;

// The line and the fill of an underline (spec 11 SR-TXT-097). Both are closed hierarchies (IR-TXT-002).

/// <summary>The line of an underline (<c>a:uLnTx</c> or <c>a:uLn</c>). The hierarchy is closed.</summary>
[ModelHierarchy]
public abstract record UnderlineLine
{
    private protected UnderlineLine()
    {
    }

    /// <summary>The underline is drawn with the line of the text (<c>a:uLnTx</c>).</summary>
    public sealed record FollowText : UnderlineLine;

    /// <summary>The underline is drawn with a line of its own (<c>a:uLn</c>).</summary>
    public sealed record Explicit : UnderlineLine
    {
        /// <summary>Initializes the choice.</summary>
        /// <param name="line">The line.</param>
        /// <exception cref="ArgumentNullException"><paramref name="line"/> is <see langword="null"/>.</exception>
        public Explicit(LineProperties line)
        {
            ArgumentNullException.ThrowIfNull(line);
            Line = line;
        }

        /// <summary>Gets the line.</summary>
        public LineProperties Line { get; }
    }
}

/// <summary>The fill of an underline (<c>a:uFillTx</c> or <c>a:uFill</c>). The hierarchy is closed.</summary>
[ModelHierarchy]
public abstract record UnderlineFill
{
    private protected UnderlineFill()
    {
    }

    /// <summary>The underline is filled like the text (<c>a:uFillTx</c>).</summary>
    public sealed record FollowText : UnderlineFill;

    /// <summary>The underline has a fill of its own (<c>a:uFill</c>).</summary>
    public sealed record Explicit : UnderlineFill
    {
        /// <summary>Initializes the choice.</summary>
        /// <param name="fill">The fill.</param>
        /// <exception cref="ArgumentNullException"><paramref name="fill"/> is <see langword="null"/>.</exception>
        public Explicit(Fill fill)
        {
            ArgumentNullException.ThrowIfNull(fill);
            Fill = fill;
        }

        /// <summary>Gets the fill.</summary>
        public Fill Fill { get; }
    }
}
