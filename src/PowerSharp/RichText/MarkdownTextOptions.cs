// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;

namespace PowerSharp.RichText;

/// <summary>How Markdown maps to text (spec 11 section 6.6.5).</summary>
public sealed record MarkdownTextOptions : OptionsBase
{
    /// <summary>Gets the options with the default values.</summary>
    public static MarkdownTextOptions Default { get; } = new();

    /// <summary>Gets the typeface of code spans, set as the Latin and complex-script font; <c>Consolas</c> by default.</summary>
    public string CodeFont { get; init; } = "Consolas";

    /// <summary>Checks the options.</summary>
    /// <exception cref="System.ArgumentException"><see cref="CodeFont"/> is <see langword="null"/>, blank or not valid XML text.</exception>
    public override void Validate()
    {
        if (string.IsNullOrWhiteSpace(CodeFont) || TextValueChecks.FindInvalidXmlCharacter(CodeFont) >= 0)
        {
            ThrowInvalid(nameof(CodeFont), "The code font must be the name of a typeface.");
        }
    }
}
