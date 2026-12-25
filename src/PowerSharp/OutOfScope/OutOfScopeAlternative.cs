// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.OutOfScope;

/// <summary>One alternative a caller can use instead of an out-of-scope capability.</summary>
internal sealed class OutOfScopeAlternative
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="id">The short identifier, for example <c>html5</c>.</param>
    /// <param name="text">The alternative in one phrase, used verbatim in exceptions and operation errors.</param>
    /// <param name="chapter">The two-digit number of the spec chapter that specifies it, or <see langword="null"/>.</param>
    public OutOfScopeAlternative(string id, string text, string? chapter)
    {
        Id = id;
        Text = text;
        Chapter = chapter;
    }

    /// <summary>Gets the short identifier, for example <c>html5</c>. Operation errors list it under <c>expected</c>.</summary>
    public string Id { get; }

    /// <summary>Gets the alternative in one phrase.</summary>
    public string Text { get; }

    /// <summary>Gets the two-digit number of the spec chapter that specifies the alternative, or <see langword="null"/>.</summary>
    public string? Chapter { get; }
}
