// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Unicode;

namespace PowerSharp.Text.Unicode;

/// <summary>A run of text that <see cref="ScriptItemizer"/> assigned to one script.</summary>
/// <param name="Start">The UTF-16 index of the first code unit of the run.</param>
/// <param name="Length">The number of UTF-16 code units of the run; at least 1.</param>
/// <param name="Script">The script of the run; <see cref="UnicodeScript.Common"/> only for text without any character of a specific script.</param>
public readonly record struct ScriptRun(int Start, int Length, UnicodeScript Script)
{
    /// <summary>Gets the UTF-16 index after the last code unit of the run.</summary>
    public int End => Start + Length;
}
