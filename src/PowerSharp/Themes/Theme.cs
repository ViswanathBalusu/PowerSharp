// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Themes;

/// <summary>
/// A theme (<c>a:theme</c>, ECMA-376 part 1 section 20.1.6.9, spec 08 sections 3.1 and 3.3, FR-THM-001): the named set of colors,
/// fonts and formats that a slide master, the notes master or the handout master owns (INV-THM-1).
/// </summary>
/// <remarks>
/// <para>
/// A theme holds its name, its <see cref="Colors"/>, <see cref="Fonts"/> and <see cref="Formats"/> schemes, its
/// <see cref="ObjectDefaults"/>, the color variants in <see cref="ExtraColorSchemes"/>, the <see cref="CustomColors"/> and the
/// optional <see cref="Family"/>. Loading and saving, the accessibility check and the application of color variants come with the
/// theme parts of S08.01 and S08.07.
/// </para>
/// <para>
/// The theme owns its components for its whole life: the properties above, except <see cref="Family"/>, are never
/// <see langword="null"/>, never replaced, and have this theme as their <see cref="ModelNode.Parent"/>. To take over the content of
/// another scheme, copy it (<see cref="ColorScheme.CopyFrom"/>) or edit the members.
/// </para>
/// <para>
/// Editing the theme (its name or anything inside its components) clears <see cref="Family"/>, because an edited theme is no longer
/// the theme of that family (FR-THM-005); set the property again to keep or change it. Clearing the family is part of the edit: it
/// records no mutation of its own and is undone with the edit by a transaction. Changes to the preserved content of a component do not count as edits.
/// </para>
/// </remarks>
public sealed class Theme : ModelNode
{
    private readonly ColorScheme _colors;
    private readonly FontScheme _fonts;
    private readonly FormatScheme _formats;
    private readonly ObjectDefaults _objectDefaults;
    private readonly ExtraColorSchemeCollection _extraColorSchemes;
    private readonly CustomColorCollection _customColors;
    private string _name = string.Empty;
    private ThemeFamily? _family;

    /// <summary>
    /// Initializes a theme with an empty name, the neutral color palette that <see cref="ColorScheme"/> describes, the font scheme
    /// and the format scheme with the defaults of <see cref="FontScheme"/> and <see cref="FormatScheme"/>, no object defaults, no
    /// variants and no custom colors.
    /// </summary>
    public Theme()
        : this(new ColorScheme(), new FontScheme(), new FormatScheme(), new ObjectDefaults())
    {
    }

    private Theme(ColorScheme colors, FontScheme fonts, FormatScheme formats, ObjectDefaults objectDefaults)
    {
        _colors = Adopt(colors);
        _fonts = Adopt(fonts);
        _formats = Adopt(formats);
        _objectDefaults = Adopt(objectDefaults);
        _extraColorSchemes = new ExtraColorSchemeCollection(this);
        _customColors = Adopt(new CustomColorCollection());
    }

    /// <summary>
    /// Gets or sets the name (<c>a:theme@name</c>), kept as given. It may be empty, never <see langword="null"/>. Changing it clears
    /// <see cref="Family"/>.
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
                ClearFamilyForEdit();
            }
        }
    }

    /// <summary>Gets the color scheme of the theme (<c>a:themeElements/a:clrScheme</c>): twelve slot colors, always present.</summary>
    public ColorScheme Colors => _colors;

    /// <summary>Gets the font scheme of the theme (<c>a:themeElements/a:fontScheme</c>): major and minor fonts, always present.</summary>
    public FontScheme Fonts => _fonts;

    /// <summary>Gets the format scheme of the theme (<c>a:themeElements/a:fmtScheme</c>): the four style lists, always present.</summary>
    public FormatScheme Formats => _formats;

    /// <summary>Gets the defaults that new objects get from the theme (<c>a:objectDefaults</c>), always present; each default may be absent.</summary>
    public ObjectDefaults ObjectDefaults => _objectDefaults;

    /// <summary>Gets the color variants of the theme (<c>a:extraClrSchemeLst</c>), in file order.</summary>
    public ExtraColorSchemeCollection ExtraColorSchemes => _extraColorSchemes;

    /// <summary>Gets the custom colors of the theme (<c>a:custClrLst</c>), in file order.</summary>
    public CustomColorCollection CustomColors => _customColors;

    /// <summary>
    /// Gets or sets the theme family (<c>thm15:themeFamily</c>), or <see langword="null"/> when the theme belongs to none. Every edit
    /// of the theme sets it to <see langword="null"/>; assign it again afterwards to keep a family (FR-THM-005).
    /// </summary>
    /// <exception cref="ArgumentException">The name of the family is <see langword="null"/>.</exception>
    public ThemeFamily? Family
    {
        get => _family;
        set
        {
            if (value is not null && value.Name is null)
            {
                throw new ArgumentException("The name of a theme family must not be null.", nameof(value));
            }

            if (Equals(_family, value))
            {
                return;
            }

            _ = ModelProperty.Set(this, ref _family, value);
        }
    }

    /// <inheritdoc/>
    internal override string DiagnosticName => "Theme '" + _name + "'";

    /// <summary>
    /// The extra color schemes are items of a collection of this theme, but the anchors of the preserved content of the theme count
    /// the children of the theme part, not the variants, so they do not move when a variant is added or removed.
    /// </summary>
    /// <param name="collection">One of the collections of this node.</param>
    /// <returns>-1.</returns>
    internal override int PreservedChildBase(object collection)
    {
        return -1;
    }

    /// <summary>
    /// Creates a detached theme with the same name and a deep copy of every component, including preserved content, so that the copy
    /// is independent of this theme (FR-THM-002). The family is copied too.
    /// </summary>
    /// <returns>The copy, which has no owner.</returns>
    public Theme Clone()
    {
        var copy = new Theme(_colors.Clone(), _fonts.Clone(), _formats.Clone(), _objectDefaults.Clone())
        {
            _name = _name,
            _family = _family,
        };
        copy._extraColorSchemes.CopyFrom(_extraColorSchemes);
        copy._customColors.CopyFrom(_customColors);
        ThemeCloning.CopyPreserved(this, copy);
        return copy;
    }

    /// <summary>
    /// Loads a theme from a <c>.thmx</c> package, a theme XML document, or a presentation or template package, whose first slide master gives the
    /// theme (FR-THM-160). The input is untrusted and read with the secure readers.
    /// </summary>
    /// <param name="stream">The input; it is read to its end and stays open.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>A theme that has no owner.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="UnsupportedFormatException">The input is none of these.</exception>
    /// <exception cref="CorruptDocumentException">The input is damaged.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit was exceeded.</exception>
    public static Theme Load(Stream stream, ThemeLoadOptions? options = null)
    {
        return ThemeFile.Load(stream, options ?? ThemeLoadOptions.Default);
    }

    /// <summary>Saves the theme as a <c>.thmx</c> package: a theme manager part and the theme part, without a thumbnail (FR-THM-161, SR-THM-051).</summary>
    /// <param name="stream">The output; it stays open.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    public void Save(Stream stream)
    {
        ThemeFile.Save(this, stream);
    }

    /// <summary>
    /// Copies the colors of <paramref name="variant"/> into <see cref="Colors"/> and, when the variant has a color map and the theme belongs to a
    /// slide, notes or handout master, sets the color map of that master (FR-THM-084). It is one change of the presentation.
    /// </summary>
    /// <param name="variant">The variant, normally one of <see cref="ExtraColorSchemes"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="variant"/> is <see langword="null"/>.</exception>
    public void ApplyColorVariant(ExtraColorScheme variant)
    {
        ArgumentNullException.ThrowIfNull(variant);
        using var batch = ChangeBatch.Begin(Parent ?? this);
        _colors.CopyFrom(variant.Colors);
        if (variant.Map is not { } map)
        {
            return;
        }

        switch (Parent)
        {
            case SlideMaster master:
                master.ColorMap = map;
                break;
            case NotesMaster notes:
                notes.ColorMap = map;
                break;
            case HandoutMaster handout:
                handout.ColorMap = map;
                break;
            default:
                break;
        }
    }

    /// <summary>
    /// Measures the contrast of the text and accent colors of the theme and of its color variants, and how far apart the accents are (FR-THM-181, FR-THM-182).
    /// </summary>
    /// <returns>The measured values; the theme does not change.</returns>
    public ThemeAccessibilityReport CheckAccessibility()
    {
        return new ThemeAccessibilityReport(this);
    }

    /// <summary>Sets the family a reader of a file read, without clearing it or recording a change; the readers call it after the other components.</summary>
    /// <param name="family">The family, or <see langword="null"/>.</param>
    internal void SetFamilyForRead(ThemeFamily? family)
    {
        _family = family;
    }

    /// <summary>Clears <see cref="Family"/> as part of an edit that is recorded by the caller.</summary>
    internal void ClearFamilyForEdit()
    {
        if (_family is null)
        {
            return;
        }

        ModelJournal.UnversionedFieldChanging(this, ref _family);
        _family = null;
    }
}

/// <summary>Helpers shared by the theme types for copying a node.</summary>
internal static class ThemeCloning
{
    /// <summary>
    /// Copies the preserved content of <paramref name="source"/> onto the detached <paramref name="copy"/>; payloads are immutable,
    /// so the copy shares them (spec 01 section 6.4). The copy also carries the targets of the relationship identifiers in those payloads
    /// (<see cref="ThemeRelationshipTargets"/>), which the identifiers alone do not name once the copy leaves the part of its source.
    /// </summary>
    /// <param name="source">The node whose preserved content is copied.</param>
    /// <param name="copy">The detached copy.</param>
    internal static void CopyPreserved(ModelNode source, ModelNode copy)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(copy);
        ThemeRelationshipTargets.Copy(source, copy);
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

/// <summary>Helpers shared by the theme types for edits and limits.</summary>
internal static class ThemeEdits
{
    /// <summary>
    /// Notes that a node of a theme was edited: clears the family of the theme that is <paramref name="node"/> or the nearest
    /// ancestor of <paramref name="node"/> (FR-THM-005). A node outside any theme changes nothing.
    /// </summary>
    /// <param name="node">The node that changed.</param>
    internal static void Note(ModelNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        for (ModelNode? current = node; current is not null; current = current.Parent)
        {
            if (current is Theme theme)
            {
                theme.ClearFamilyForEdit();
                return;
            }
        }
    }

    /// <summary>
    /// Throws the limit exception when a list that holds <paramref name="count"/> entries may not take another one. The limit is
    /// checked before anything changes; a node that belongs to no presentation reports to nobody, and the exception is what the caller
    /// gets either way.
    /// </summary>
    /// <param name="node">The node that holds the list.</param>
    /// <param name="limitId">The limit.</param>
    /// <param name="max">The configured limit.</param>
    /// <param name="count">The number of entries now.</param>
    /// <param name="reporter">The reporter of a load, or <see langword="null"/> to use the one of the presentation of <paramref name="node"/>.</param>
    /// <exception cref="ResourceLimitExceededException">The list already holds the most entries it may.</exception>
    internal static void EnsureRoom(ModelNode node, LimitId limitId, long max, int count, DiagnosticsReporter? reporter = null)
    {
        if (count < max)
        {
            return;
        }

        reporter ??= node.Presentation?.EditDiagnostics ?? new DiagnosticsReporter(DiagnosticsSinks.Null);
        reporter.ThrowLimitExceeded(limitId, max, (long)count + 1);
    }
}
