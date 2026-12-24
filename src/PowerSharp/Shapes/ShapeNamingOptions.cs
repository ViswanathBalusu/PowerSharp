// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Shapes;

/// <summary>
/// The display names that the default names of new shapes are made of (spec 09 section 6.16): a new shape is called <c>"&lt;display name&gt; &lt;ID - 1&gt;"</c>, for example
/// <c>Rectangle 4</c>. The defaults are the English names of PowerPoint; set <see cref="Presentation.ShapeNaming"/> to use names in another language or in the terms of a team.
/// </summary>
/// <remarks>The object is immutable and can be shared by any number of presentations. How the <c>name</c> attribute of <c>p:cNvPr</c> (ECMA-376 Part 1) of a new shape is chosen.</remarks>
/// <example>
/// <code>
/// presentation.ShapeNaming = new ShapeNamingOptions
/// {
///     TextBox = "Textfeld",
///     PresetNames = new Dictionary&lt;PresetShape, string&gt; { [PresetShape.Rectangle] = "Rechteck" },
/// };
/// </code>
/// </example>
public sealed record ShapeNamingOptions
{
    private readonly FrozenDictionary<PresetShape, string> _presetNames = FrozenDictionary<PresetShape, string>.Empty;
    private readonly string _textBox = "TextBox";
    private readonly string _ink = "Ink";
    private readonly string _group = "Group";

    /// <summary>Initializes options that give every shape its English default name.</summary>
    public ShapeNamingOptions()
    {
    }

    /// <summary>Gets the options that give every shape its English default name.</summary>
    public static ShapeNamingOptions Default { get; } = new();

    /// <summary>
    /// Gets the display names that replace the English ones of auto shapes and lines, by preset; a preset that is not in the dictionary keeps its English name. A line has the name of
    /// <see cref="PresetShape.Line"/>. The default is empty; the dictionary is copied.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value or a name is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A name is empty, white space or contains U+0000.</exception>
    public IReadOnlyDictionary<PresetShape, string> PresetNames
    {
        get => _presetNames;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            foreach (KeyValuePair<PresetShape, string> name in value)
            {
                _ = Check(name.Value, nameof(PresetNames));
            }

            _presetNames = value.ToFrozenDictionary();
        }
    }

    /// <summary>Gets the display name of a text box, by default <c>TextBox</c>.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value is empty, white space or contains U+0000.</exception>
    public string TextBox
    {
        get => _textBox;
        init => _textBox = Check(value, nameof(TextBox));
    }

    /// <summary>Gets the display name of ink, by default <c>Ink</c>.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value is empty, white space or contains U+0000.</exception>
    public string Ink
    {
        get => _ink;
        init => _ink = Check(value, nameof(Ink));
    }

    /// <summary>Gets the display name of a group, by default <c>Group</c>.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value is empty, white space or contains U+0000.</exception>
    public string Group
    {
        get => _group;
        init => _group = Check(value, nameof(Group));
    }

    /// <summary>Returns whether the other options give every shape the same name; the order of <see cref="PresetNames"/> does not matter.</summary>
    /// <param name="other">The other options.</param>
    /// <returns><see langword="true"/> when all names are the same.</returns>
    public bool Equals(ShapeNamingOptions? other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (other is null || _textBox != other._textBox || _ink != other._ink || _group != other._group || _presetNames.Count != other._presetNames.Count)
        {
            return false;
        }

        foreach (KeyValuePair<PresetShape, string> name in _presetNames)
        {
            if (!other._presetNames.TryGetValue(name.Key, out string? value) || value != name.Value)
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(_textBox, _ink, _group, _presetNames.Count);
    }

    /// <summary>Returns the display name of a preset: the one of <see cref="PresetNames"/>, else the English one.</summary>
    /// <param name="preset">The preset.</param>
    /// <returns>The name.</returns>
    internal string GetPresetName(PresetShape preset)
    {
        return _presetNames.TryGetValue(preset, out string? name) ? name : PresetDisplayNames.Get(preset);
    }

    private static string Check(string value, string paramName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, paramName);
        return value.Contains('\0', StringComparison.Ordinal)
            ? throw new ArgumentException("A shape name cannot contain U+0000.", paramName)
            : value;
    }
}
