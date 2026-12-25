// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Testing.Suites.Ucd;

/// <summary>The status of a sequence in <c>emoji-test.txt</c> (UTS #51).</summary>
public enum EmojiTestStatus
{
    /// <summary>A modifier or a hair component on its own.</summary>
    Component,

    /// <summary>A sequence with every variation selector that it should have.</summary>
    FullyQualified,

    /// <summary>A sequence whose first character has its variation selector but a later one does not.</summary>
    MinimallyQualified,

    /// <summary>A sequence whose first character lacks its variation selector.</summary>
    Unqualified,
}

/// <summary>A line of <c>emoji-test.txt</c>: an emoji sequence.</summary>
/// <param name="Line">The line number in the file, from 1.</param>
/// <param name="Text">The sequence.</param>
/// <param name="Status">Its status.</param>
/// <param name="Group">The group that the file lists it in.</param>
/// <param name="Subgroup">The subgroup that the file lists it in.</param>
/// <param name="Comment">The comment of the line: the emoji, the version that added it and its name.</param>
public sealed record EmojiTestCase(int Line, string Text, EmojiTestStatus Status, string Group, string Subgroup, string Comment);
