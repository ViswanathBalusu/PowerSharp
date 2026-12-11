// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.RichText;

// The line and the fill of an underline (spec 11 SR-TXT-097). Both are closed hierarchies (IR-TXT-002). Only the follows-text
// choice exists until T11.28.01 adds Explicit(LineSpec) and Explicit(FillSpec), because the E10 types of those choices do not
// exist yet.

/// <summary>The line of an underline (<c>a:uLnTx</c> or <c>a:uLn</c>). The hierarchy is closed.</summary>
[ModelHierarchy]
public abstract record UnderlineLine
{
    private protected UnderlineLine()
    {
    }

    /// <summary>The underline is drawn with the line of the text (<c>a:uLnTx</c>).</summary>
    public sealed record FollowText : UnderlineLine;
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
}
