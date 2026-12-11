// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp;

/// <summary>
/// The East Asian line-breaking characters of a presentation (<c>p:kinsoku</c>, <c>CT_Kinsoku</c> of ECMA-376 part 1 section
/// 19.2.1, spec 07 section 4.14, FR-DOM-265, SR-DOM-009): the language the lists are for, the characters that must not begin
/// a line and the characters that must not end one. A presentation has them as <see cref="Presentation.Kinsoku"/>, or
/// <see langword="null"/> when it declares none.
/// </summary>
/// <remarks>
/// The settings only hold the lists. Their effect on line breaking is that of the text layout (spec 12); whether the lists are
/// applied also depends on <see cref="PresentationSettings.StrictFirstAndLastChars"/>.
/// </remarks>
public sealed class KinsokuSettings : ModelNode
{
    private string? _language;
    private string _invalidLineStartChars = string.Empty;
    private string _invalidLineEndChars = string.Empty;

    /// <summary>Initializes settings that declare no language and empty lists.</summary>
    public KinsokuSettings()
    {
    }

    /// <summary>
    /// Gets or sets the declared <c>lang</c>: the language tag (for example <c>ja-JP</c>) the lists are for, or
    /// <see langword="null"/> when undeclared. The tag is kept as given.
    /// </summary>
    public string? Language
    {
        get => _language;
        set => ModelProperty.Set(this, ref _language, value);
    }

    /// <summary>
    /// Gets or sets <c>invalStChars</c>: the characters that must not begin a line. Empty when the list is empty, never
    /// <see langword="null"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string InvalidLineStartChars
    {
        get => _invalidLineStartChars;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            ModelProperty.Set(this, ref _invalidLineStartChars, value);
        }
    }

    /// <summary>
    /// Gets or sets <c>invalEndChars</c>: the characters that must not end a line. Empty when the list is empty, never
    /// <see langword="null"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string InvalidLineEndChars
    {
        get => _invalidLineEndChars;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            ModelProperty.Set(this, ref _invalidLineEndChars, value);
        }
    }

    /// <inheritdoc/>
    internal override string DiagnosticName => "KinsokuSettings";
}
