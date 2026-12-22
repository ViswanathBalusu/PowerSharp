// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Equations;
using PowerSharp.Primitives;

namespace PowerSharp.RichText;

/// <summary>How plain text renders a field.</summary>
public enum FieldTextMode
{
    /// <summary>The cached text of the field (the default).</summary>
    Cached = 0,

    /// <summary>The value that the field evaluates to. Needs the field evaluation of S11.05, which does not exist yet.</summary>
    Evaluated = 1,
}

/// <summary>Options of <see cref="TextBody.GetPlainText(PlainTextOptions?)"/> (FR-TXT-321, FR-TXT-322).</summary>
public sealed record PlainTextOptions : OptionsBase
{
    /// <summary>Gets the options with every default.</summary>
    public static PlainTextOptions Default { get; } = new();

    /// <summary>Gets the text between two paragraphs.</summary>
    public string ParagraphSeparator { get; init; } = "\n";

    /// <summary>Gets the text of a line break.</summary>
    public string LineBreak { get; init; } = "\n";

    /// <summary>
    /// Gets a value indicating whether each paragraph is indented by two spaces per level and starts with its bullet and a space:
    /// the bullet string, the label of an automatic number, or U+2022 for a picture.
    /// </summary>
    public bool IncludeBullets { get; init; }

    /// <summary>Gets how fields are rendered.</summary>
    public FieldTextMode Fields { get; init; } = FieldTextMode.Cached;

    /// <summary>Gets how math is rendered.</summary>
    public MathTextMode Math { get; init; } = MathTextMode.Linear;

    /// <inheritdoc/>
    public override void Validate()
    {
        RequireNotNull(ParagraphSeparator, nameof(ParagraphSeparator));
        RequireNotNull(LineBreak, nameof(LineBreak));
        if (!Enum.IsDefined(Fields))
        {
            ThrowInvalid(nameof(Fields), "The value is not a member of FieldTextMode.");
        }

        if (!Enum.IsDefined(Math))
        {
            ThrowInvalid(nameof(Math), "The value is not a member of MathTextMode.");
        }
    }
}
