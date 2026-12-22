// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.RichText;

/// <summary>Which formatting pasted text takes (spec 11 FR-TXT-247).</summary>
public enum PasteMode
{
    /// <summary>The text looks as it did: the effective values of the source are declared on the copy first.</summary>
    KeepSourceFormatting = 0,

    /// <summary>The text takes the styles of the destination: only the declared values are copied.</summary>
    UseDestinationStyles = 1,
}
