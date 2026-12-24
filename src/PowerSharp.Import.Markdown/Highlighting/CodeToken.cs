// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Import.Markdown.Highlighting;

/// <summary>What a piece of code is. Everything that is not named here stays plain.</summary>
internal enum TokenClass
{
    /// <summary>A word of the language, or a tag name of XML.</summary>
    Keyword,

    /// <summary>A string or character literal, a regular expression, or an attribute value.</summary>
    String,

    /// <summary>A comment.</summary>
    Comment,

    /// <summary>A number.</summary>
    Number,
}

/// <summary>A piece of code with a color of its own. The text between tokens is plain.</summary>
/// <param name="Class">What it is.</param>
/// <param name="Start">Its first character.</param>
/// <param name="Length">Its length, at least 1.</param>
internal readonly record struct CodeToken(TokenClass Class, int Start, int Length);

/// <summary>Finds the tokens of a language in one pass over the code. Code that is not valid gives tokens too, and never an exception.</summary>
internal interface ICodeLexer
{
    /// <summary>Returns the tokens in order; they do not overlap.</summary>
    /// <param name="code">The code; its lines end with LF.</param>
    IReadOnlyList<CodeToken> Read(string code);
}
