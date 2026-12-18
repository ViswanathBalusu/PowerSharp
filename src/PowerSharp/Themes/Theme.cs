// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Themes;

/// <summary>
/// A theme (<c>a:theme</c>, ECMA-376 part 1 section 20.1.6.9, spec 08 sections 3.1 and 3.3, FR-THM-001): the named set of colors,
/// fonts and formats that a slide master, the notes master or the handout master owns (INV-THM-1).
/// </summary>
/// <remarks>
/// <para>
/// This type holds the name and the <see cref="Colors"/> of the theme. The font scheme, the format scheme, the object defaults,
/// the extra color schemes, the custom colors and the theme family are added by the stories that follow (T08.01.02 and
/// T08.01.03) with the shape that spec 08 section 3.3 gives them; loading and saving, the accessibility check and the color
/// variants come with the theme parts of S08.01 and S08.07.
/// </para>
/// <para>
/// The theme owns its color scheme for its whole life: <see cref="Colors"/> is never <see langword="null"/>, never replaced, and
/// has this theme as its <see cref="ModelNode.Parent"/>. To take over the colors of another scheme, use
/// <see cref="ColorScheme.CopyFrom"/>.
/// </para>
/// </remarks>
public sealed class Theme : ModelNode
{
    private readonly ColorScheme _colors;
    private string _name = string.Empty;

    /// <summary>Initializes a theme with an empty name and a color scheme of the neutral palette that <see cref="ColorScheme"/> describes.</summary>
    public Theme()
    {
        _colors = Adopt(new ColorScheme());
    }

    private Theme(ColorScheme colors)
    {
        _colors = Adopt(colors);
    }

    /// <summary>
    /// Gets or sets the name (<c>a:theme@name</c>), kept as given. It may be empty, never <see langword="null"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string Name
    {
        get => _name;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            ModelProperty.Set(this, ref _name, value);
        }
    }

    /// <summary>Gets the color scheme of the theme (<c>a:themeElements/a:clrScheme</c>): twelve slot colors, always present.</summary>
    public ColorScheme Colors => _colors;

    /// <inheritdoc/>
    internal override string DiagnosticName => "Theme '" + _name + "'";

    /// <summary>
    /// Creates a detached theme with the same name and a deep copy of every component, including preserved content, so that the copy
    /// is independent of this theme (FR-THM-002).
    /// </summary>
    /// <returns>The copy, which has no owner.</returns>
    public Theme Clone()
    {
        var copy = new Theme(_colors.Clone())
        {
            _name = _name,
        };
        ThemeCloning.CopyPreserved(this, copy);
        return copy;
    }
}

/// <summary>Helpers shared by the theme types for copying a node.</summary>
internal static class ThemeCloning
{
    /// <summary>
    /// Copies the preserved content of <paramref name="source"/> onto the detached <paramref name="copy"/>; payloads are immutable,
    /// so the copy shares them (spec 01 section 6.4).
    /// </summary>
    /// <param name="source">The node whose preserved content is copied.</param>
    /// <param name="copy">The detached copy.</param>
    internal static void CopyPreserved(ModelNode source, ModelNode copy)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(copy);
        PreservedContent? preserved = source.PreservedOrNull;
        if (preserved is not { Count: > 0 })
        {
            return;
        }

        foreach (PreservedPayload payload in preserved)
        {
            copy.Preserved.Add(payload);
        }
    }
}
