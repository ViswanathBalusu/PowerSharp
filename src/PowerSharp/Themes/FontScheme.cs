// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Themes;

/// <summary>
/// The fonts of a theme (<c>a:fontScheme</c>, ECMA-376 part 1 section 20.1.4.1.18, spec 08 sections 3.3 and 4.3, FR-THM-040,
/// INV-THM-2): a name and two collections, the major fonts for headings and the minor fonts for body text, each with Latin, East
/// Asian and complex-script fonts and a list of script fonts.
/// </summary>
/// <remarks>
/// A new scheme has an empty name, the Latin typeface <c>Arial</c> in both collections (the default that spec 08 section 13 question
/// 4 proposes, decision D-027, until the default theme of S08.07 supplies a designed font scheme), and empty East Asian and
/// complex-script typefaces. The scheme owns both collections for its whole life: they are never <see langword="null"/> and never
/// replaced.
/// </remarks>
public sealed class FontScheme : ModelNode
{
    /// <summary>The Latin typeface of both collections of a new scheme (open question 4 of spec 08, D-027); one place to change it.</summary>
    internal const string DefaultLatinTypeface = "Arial";

    private readonly ThemeFontCollection _major;
    private readonly ThemeFontCollection _minor;
    private string _name = string.Empty;

    /// <summary>Initializes a scheme with an empty name and the fonts described in the remarks of the type.</summary>
    public FontScheme()
        : this(new ThemeFontCollection(DefaultLatinTypeface), new ThemeFontCollection(DefaultLatinTypeface))
    {
    }

    private FontScheme(ThemeFontCollection major, ThemeFontCollection minor)
    {
        _major = Adopt(major);
        _minor = Adopt(minor);
    }

    /// <summary>
    /// Gets or sets the name (<c>a:fontScheme@name</c>), kept as given. It may be empty, never <see langword="null"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string Name
    {
        get => _name;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (ModelProperty.Set(this, ref _name, value))
            {
                ThemeEdits.Note(this);
            }
        }
    }

    /// <summary>Gets the major fonts, used for headings (<c>a:majorFont</c>).</summary>
    public ThemeFontCollection Major => _major;

    /// <summary>Gets the minor fonts, used for body text (<c>a:minorFont</c>).</summary>
    public ThemeFontCollection Minor => _minor;

    /// <inheritdoc/>
    internal override string DiagnosticName => "FontScheme '" + _name + "'";

    /// <summary>
    /// Creates a detached scheme with the same name and a deep copy of both collections and of the preserved content, so that the copy
    /// is independent of this scheme (FR-THM-002).
    /// </summary>
    /// <returns>The copy, which has no owner.</returns>
    public FontScheme Clone()
    {
        var copy = new FontScheme(_major.Clone(), _minor.Clone())
        {
            _name = _name,
        };
        ThemeCloning.CopyPreserved(this, copy);
        return copy;
    }
}
