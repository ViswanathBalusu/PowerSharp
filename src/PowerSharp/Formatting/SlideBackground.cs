// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Threading;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;

namespace PowerSharp.Formatting;

/// <summary>
/// The declared properties of a background (<c>p:bgPr</c>, ECMA-376 Part 1 §19.3.1.2; spec 10 section 3.3, FR-FMT-072, SR-FMT-041): the fill that covers the page, the
/// effect properties and the <c>shadeToTitle</c> flag.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Effects"/> is the <c>EG_EffectProperties</c> child of <c>p:bgPr</c>: an <see cref="EffectList"/> (<c>a:effectLst</c>), an <see cref="EffectDag"/>
/// (<c>a:effectDag</c>) that a file declares, or <see langword="null"/> when the background declares no effects. A background without effects is written with an empty
/// <c>a:effectLst</c>, as PowerPoint does (SR-FMT-041), so <see langword="null"/> and <see cref="EffectList.Empty"/> write the same. An effect DAG is written as the file had
/// it; it can be replaced by a list or removed, not edited.
/// </para>
/// <para>
/// <see cref="ShadeToTitle"/> is preserved but not rendered (spec 10 section 6.16). The record is immutable and has value equality, so it can be shared between pages.
/// </para>
/// </remarks>
public sealed record BackgroundProperties
{
    private readonly Fill _fill;

    /// <summary>Initializes the properties of a background.</summary>
    /// <param name="fill">The fill of the background (the <c>EG_FillProperties</c> child of <c>p:bgPr</c>).</param>
    /// <param name="effects">The effect properties of the background (the <c>EG_EffectProperties</c> child of <c>p:bgPr</c>), or <see langword="null"/> for none.</param>
    /// <param name="shadeToTitle">The value of <c>p:bgPr@shadeToTitle</c>, which is <see langword="false"/> by default.</param>
    /// <exception cref="ArgumentNullException"><paramref name="fill"/> is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of <c>p:bgPr</c> (ECMA-376 Part 1).</remarks>
    public BackgroundProperties(Fill fill, EffectProperties? effects = null, bool shadeToTitle = false)
    {
        ArgumentNullException.ThrowIfNull(fill);
        _fill = fill;
        Effects = effects;
        ShadeToTitle = shadeToTitle;
    }

    /// <summary>Gets the fill of the background. <see cref="Fill.None"/> is a declared <c>a:noFill</c>.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of <c>p:bgPr</c> (ECMA-376 Part 1).</remarks>
    public Fill Fill
    {
        get => _fill;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _fill = value;
        }
    }

    /// <summary>
    /// Gets the effect properties of the background (<c>a:effectLst</c> or <c>a:effectDag</c>), or <see langword="null"/> when it declares none, which is written as an empty
    /// <c>a:effectLst</c> (SR-FMT-041).
    /// </summary>
    /// <remarks>Part of the mapping of <c>p:bgPr</c> (ECMA-376 Part 1).</remarks>
    public EffectProperties? Effects { get; init; }

    /// <summary>Gets a value indicating whether the background is shaded to the title (<c>shadeToTitle</c>, default <see langword="false"/>); preserved, not rendered.</summary>
    /// <remarks>Part of the mapping of <c>p:bgPr</c> (ECMA-376 Part 1).</remarks>
    public bool ShadeToTitle { get; init; }
}

/// <summary>
/// A reference to the background fill style list of the theme (<c>p:bgRef</c>, ECMA-376 Part 1 §19.3.1.3; spec 10 SR-FMT-042, spec 08 FR-THM-145): the index into the
/// theme's fill styles and the color that replaces <c>phClr</c> in the style. The index is the file's number: 1 to 999 select the fill style list, 1001 and above the background
/// fill style list, and 0 and 1000 mean no background (spec 24 FR-SCN-072).
/// </summary>
/// <remarks>The record is immutable and has value equality.</remarks>
public sealed record BackgroundStyleReference
{
    private readonly int _index;

    /// <summary>Initializes a reference to a background style.</summary>
    /// <param name="index">The value of <c>p:bgRef@idx</c>, from 0.</param>
    /// <param name="color">The color child of <c>p:bgRef</c>, or <see langword="null"/> when the reference declares none.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative.</exception>
    /// <remarks>Part of the mapping of <c>p:bgRef</c> (ECMA-376 Part 1).</remarks>
    public BackgroundStyleReference(int index, ColorSpec? color = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        _index = index;
        Color = color;
    }

    /// <summary>Gets the style index (<c>idx</c>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value assigned in an object initializer or <see langword="with"/> expression is negative.</exception>
    /// <remarks>Part of the mapping of <c>p:bgRef</c> (ECMA-376 Part 1).</remarks>
    public int Index
    {
        get => _index;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _index = value;
        }
    }

    /// <summary>Gets the declared color that stands for <c>phClr</c> in the referenced style, or <see langword="null"/> when none is declared.</summary>
    /// <remarks>Part of the mapping of <c>p:bgRef</c> (ECMA-376 Part 1).</remarks>
    public ColorSpec? Color { get; init; }
}

/// <summary>
/// The declared background of a page (<c>p:bg</c>, ECMA-376 Part 1 §19.3.1.1; spec 10 section 3.3, FR-FMT-072, FR-FMT-074, IR-FMT-003): either background properties
/// (<see cref="Properties"/>, <c>p:bgPr</c>: a fill, the effects and <c>shadeToTitle</c>) or a reference to the theme's background style
/// (<see cref="StyleReference"/>, <c>p:bgRef</c>: an index and a color). Every slide, layout, master, notes slide, notes master and handout master owns exactly one
/// <see cref="SlideBackground"/> for its whole life, reached through <see cref="SlideBase.Background"/>.
/// </summary>
/// <remarks>
/// <para>
/// A background declares nothing until a value is assigned: with neither <see cref="Properties"/> nor <see cref="StyleReference"/> the page inherits its background from its layout
/// or master. <see cref="Properties"/> and <see cref="StyleReference"/> are mutually exclusive (spec 10 section 3.4 invariant 2): assigning a value to one removes the other in the
/// same mutation, and assigning <see langword="null"/> to one leaves the other as it is. Assigning a value equal to the current one changes nothing.
/// </para>
/// <para>
/// <see cref="BlackWhiteMode"/> is <c>p:bg@bwMode</c>: <see langword="null"/> when the file declares none, which the schema reads as <see cref="BlackWhiteMode.White"/>. A token that is not
/// in the schema is <see cref="BlackWhiteMode.Unknown"/> and <see cref="BlackWhiteModeToken"/> keeps its spelling. The schema requires one of the two children, so a background with
/// neither is not written, and its black-and-white mode is not either.
/// </para>
/// <para>
/// Content of <c>p:bg</c> that the model does not understand, such as an element in an extension namespace, is kept in <see cref="ModelNode.Preserved"/> in the order of the file
/// (SR-FMT-111). What <c>p:bgPr</c> and <c>p:bgRef</c> hold that no record maps (the details of the fill and the effect list, the extension list, a second
/// color) is kept beside the records for the writer.
/// </para>
/// </remarks>
public sealed partial class SlideBackground : ModelNode
{
    private BackgroundProperties? _properties;
    private BackgroundStyleReference? _styleReference;
    private BlackWhiteMode? _blackWhiteMode;
    private string? _unknownBlackWhiteModeToken;
    private BackgroundReadDetails? _details;

    /// <summary>Initializes a background that declares nothing. The page that owns it creates it.</summary>
    /// <remarks>Part of the mapping of <c>p:bg</c> (ECMA-376 Part 1).</remarks>
    internal SlideBackground()
    {
    }

    /// <summary>
    /// Gets or sets the declared background properties (<c>p:bgPr</c>), or <see langword="null"/> when the background declares none. Assigning a value removes
    /// <see cref="StyleReference"/>; assigning <see langword="null"/> removes the properties, and what was kept of their effects and extensions with them.
    /// </summary>
    /// <remarks>Part of the mapping of <c>p:bg</c> (ECMA-376 Part 1).</remarks>
    public BackgroundProperties? Properties
    {
        get => _properties;
        set
        {
            if (Equals(_properties, value))
            {
                return;
            }

            BackgroundReadDetails? details = _details;
            if (value is null)
            {
                details = details?.WithoutProperties();
            }
            else
            {
                // The details of the fill and of the effects belong to the values that were read; what the file kept of the extensions stays with the properties.
                if (_properties is not null && !Equals(_properties.Fill, value.Fill))
                {
                    details = details?.WithoutFill();
                }

                if (_properties is not null && !Equals(_properties.Effects, value.Effects))
                {
                    details = details?.WithoutEffects();
                }

                if (_styleReference is not null)
                {
                    ModelProperty.WillSet(this, ref _styleReference);
                    _styleReference = null;
                    details = details?.WithoutReference();
                }
            }

            ModelProperty.WillSet(this, ref _properties);
            _properties = value;
            ChangeDetails(details);
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets or sets the declared style reference (<c>p:bgRef</c>), or <see langword="null"/> when the background declares none. Assigning a value removes
    /// <see cref="Properties"/>, and what was kept of its effects and extensions with it.
    /// </summary>
    /// <remarks>Part of the mapping of <c>p:bg</c> (ECMA-376 Part 1).</remarks>
    public BackgroundStyleReference? StyleReference
    {
        get => _styleReference;
        set
        {
            if (Equals(_styleReference, value))
            {
                return;
            }

            BackgroundReadDetails? details = _details;
            if (value is null)
            {
                details = details?.WithoutReference();
            }
            else if (_properties is not null)
            {
                ModelProperty.WillSet(this, ref _properties);
                _properties = null;
                details = details?.WithoutProperties();
            }

            ModelProperty.WillSet(this, ref _styleReference);
            _styleReference = value;
            ChangeDetails(details);
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets or sets the black-and-white mode of the background (<c>p:bg@bwMode</c>, FR-FMT-074); <see langword="null"/> when the file declares none. A token of a file that is not in the
    /// schema is <see cref="BlackWhiteMode.Unknown"/> and <see cref="BlackWhiteModeToken"/> keeps its spelling. Assigning a mode replaces such a token.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The value is not a member of <see cref="BlackWhiteMode"/>, or it is <see cref="BlackWhiteMode.Unknown"/> while the background does not hold an unknown token: an unknown mode only
    /// comes from a file token. Nothing changes.
    /// </exception>
    /// <remarks>Part of the mapping of <c>p:bg</c> (ECMA-376 Part 1).</remarks>
    public BlackWhiteMode? BlackWhiteMode
    {
        get => _blackWhiteMode;
        set
        {
            if (value is { } mode)
            {
                if (mode == PowerSharp.Shapes.BlackWhiteMode.Unknown && _blackWhiteMode == PowerSharp.Shapes.BlackWhiteMode.Unknown)
                {
                    return;
                }

                if ((uint)mode > (uint)PowerSharp.Shapes.BlackWhiteMode.Hidden)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(value),
                        value,
                        "The black-and-white mode must be a member of BlackWhiteMode other than Unknown: an unknown mode only comes from a token of a file.");
                }
            }

            if (_blackWhiteMode == value && _unknownBlackWhiteModeToken is null)
            {
                return;
            }

            ModelProperty.WillSet(this, ref _blackWhiteMode);
            _blackWhiteMode = value;
            ModelProperty.WillSet(this, ref _unknownBlackWhiteModeToken);
            _unknownBlackWhiteModeToken = null;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets the <c>bwMode</c> token of the background: the schema token of <see cref="BlackWhiteMode"/>, the raw token of an unknown mode with the spelling the file used, or
    /// <see langword="null"/> when the background declares no mode.
    /// </summary>
    /// <remarks>Part of the mapping of <c>p:bg</c> (ECMA-376 Part 1).</remarks>
    public string? BlackWhiteModeToken => _blackWhiteMode switch
    {
        null => null,
        PowerSharp.Shapes.BlackWhiteMode.Unknown => _unknownBlackWhiteModeToken ?? string.Empty,
        { } mode => BlackWhiteModeTokens.ToToken(mode),
    };

    /// <summary>Gets a value indicating whether the background declares properties or a style reference, so a writer has a <c>p:bg</c> to write.</summary>
    /// <remarks>Part of the mapping of <c>p:bg</c> (ECMA-376 Part 1).</remarks>
    internal bool HasContent => _properties is not null || _styleReference is not null;

    /// <summary>Gets what the reader kept of <c>p:bgPr</c> and <c>p:bgRef</c> beside the records, or <see langword="null"/> when the records hold them completely.</summary>
    /// <remarks>Part of the mapping of <c>p:bg</c> (ECMA-376 Part 1).</remarks>
    internal BackgroundReadDetails? ReadDetails => _details;

    /// <inheritdoc/>
    internal override string DiagnosticName => Parent is { } owner ? "the background of " + owner.DiagnosticName : nameof(SlideBackground);

    /// <summary>
    /// Returns the background of <paramref name="owner"/> held in <paramref name="slot"/>, creating and attaching it the first time; the first read from several threads at
    /// once yields one instance.
    /// </summary>
    /// <param name="owner">The page that owns the background.</param>
    /// <param name="slot">The field of <paramref name="owner"/> that holds it, <see langword="null"/> until it is first needed.</param>
    /// <returns>The background, never <see langword="null"/>.</returns>
    /// <remarks>Part of the mapping of <c>p:bg</c> (ECMA-376 Part 1).</remarks>
    internal static SlideBackground GetOrCreate(SlideBase owner, ref SlideBackground? slot)
    {
        SlideBackground? existing = Volatile.Read(ref slot);
        if (existing is not null)
        {
            return existing;
        }

        // Attaching a node that the page holds for its whole life is not a mutation and is not versioned (ModelNode.Adopt).
        var created = new SlideBackground();
        created.AttachTo(owner);
        return Interlocked.CompareExchange(ref slot, created, null) ?? created;
    }

    /// <summary>
    /// Sets the black-and-white mode from the <c>bwMode</c> attribute of a file: a schema token selects its member, any other spelling (including a different case) becomes
    /// <see cref="BlackWhiteMode.Unknown"/> and is kept in <see cref="BlackWhiteModeToken"/>.
    /// </summary>
    /// <param name="token">The attribute value, which may be empty.</param>
    /// <remarks>Part of the mapping of <c>p:bg</c> (ECMA-376 Part 1).</remarks>
    internal void SetBlackWhiteModeFromToken(string token)
    {
        BlackWhiteMode mode = BlackWhiteModeTokens.Parse(token);
        string? raw = mode == PowerSharp.Shapes.BlackWhiteMode.Unknown ? token : null;
        if (_blackWhiteMode == mode && string.Equals(_unknownBlackWhiteModeToken, raw, StringComparison.Ordinal))
        {
            return;
        }

        ModelProperty.WillSet(this, ref _blackWhiteMode);
        _blackWhiteMode = mode;
        ModelProperty.WillSet(this, ref _unknownBlackWhiteModeToken);
        _unknownBlackWhiteModeToken = raw;
        OnChanged(ChangeKind.Property);
    }

    /// <summary>Gives the background what the reader kept beside the records. Only the reader of the part calls it, right after it filled a new background.</summary>
    /// <param name="details">The details, or <see langword="null"/> for none.</param>
    /// <remarks>Part of the mapping of <c>p:bg</c> (ECMA-376 Part 1).</remarks>
    internal void SetReadDetails(BackgroundReadDetails? details)
    {
        if (ReferenceEquals(_details, details))
        {
            return;
        }

        ModelProperty.WillSet(this, ref _details);
        _details = details;
        OnChanged(ChangeKind.Property);
    }

    // Replaces the details when they differ, as part of the mutation that the caller records.
    private void ChangeDetails(BackgroundReadDetails? details)
    {
        if (!ReferenceEquals(_details, details))
        {
            ModelProperty.WillSet(this, ref _details);
            _details = details;
        }
    }
}

/// <summary>
/// What the reader of <c>p:bg</c> keeps beside <see cref="BackgroundProperties"/> and <see cref="BackgroundStyleReference"/>, which the writer gives back (spec 10 SR-FMT-041,
/// SR-FMT-111): the details of the fill and of the effect list, whether the file wrote <c>shadeToTitle</c>, the
/// children of <c>p:bgPr</c> that no record maps and the content of <c>p:bgRef</c> that no record maps. The object is immutable.
/// </summary>
/// <remarks>Maps to the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
internal sealed class BackgroundReadDetails
{
    /// <summary>Initializes the details.</summary>
    /// <param name="fill">What the fill records cannot hold of the fill of <c>p:bgPr</c>, or <see langword="null"/>.</param>
    /// <param name="shadeToTitleDeclared">Whether the file wrote <c>shadeToTitle</c>, which the writer leaves out at its default otherwise.</param>
    /// <param name="effects">What the effect records cannot hold of the <c>a:effectLst</c> of <c>p:bgPr</c>, or <see langword="null"/>.</param>
    /// <param name="propertiesExtras">The other children of <c>p:bgPr</c> after the fill, as raw XML in document order: the <c>p:extLst</c> and unknown elements.</param>
    /// <param name="referenceExtras">The children of <c>p:bgRef</c> that are not its color (a second color, unknown elements), as raw XML in document order.</param>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public BackgroundReadDetails(
        FillReadDetails? fill,
        bool shadeToTitleDeclared,
        EffectListReadDetails? effects,
        ImmutableArray<FillPreservedElement> propertiesExtras,
        ImmutableArray<FillPreservedElement> referenceExtras)
    {
        Fill = fill;
        ShadeToTitleDeclared = shadeToTitleDeclared;
        Effects = effects is { IsEmpty: false } ? effects : null;
        PropertiesExtras = propertiesExtras.IsDefault ? [] : propertiesExtras;
        ReferenceExtras = referenceExtras.IsDefault ? [] : referenceExtras;
    }

    /// <summary>Gets what the fill records cannot hold of the fill of <c>p:bgPr</c>, or <see langword="null"/>.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public FillReadDetails? Fill { get; }

    /// <summary>Gets a value indicating whether the file wrote <c>p:bgPr@shadeToTitle</c>.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public bool ShadeToTitleDeclared { get; }

    /// <summary>Gets what the effect records cannot hold of the effect list of <c>p:bgPr</c>, or <see langword="null"/> when they hold it completely.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public EffectListReadDetails? Effects { get; }

    /// <summary>Gets the other children of <c>p:bgPr</c> behind the effects, as raw XML in document order.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public ImmutableArray<FillPreservedElement> PropertiesExtras { get; }

    /// <summary>Gets the children of <c>p:bgRef</c> that no record maps, as raw XML in document order.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public ImmutableArray<FillPreservedElement> ReferenceExtras { get; }

    /// <summary>Gets a value indicating whether the details hold nothing the writer needs.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public bool IsEmpty =>
        Fill is null && !ShadeToTitleDeclared && Effects is null && PropertiesExtras.IsEmpty && ReferenceExtras.IsEmpty && EffectGraph is null;

    /// <summary>Gives the details without those of the fill, for properties that replaced the fill.</summary>
    /// <returns>The details, or <see langword="null"/> when nothing is left.</returns>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public BackgroundReadDetails? WithoutFill()
    {
        return Normalize(new BackgroundReadDetails(null, ShadeToTitleDeclared, Effects, PropertiesExtras, ReferenceExtras) { EffectGraph = EffectGraph });
    }

    /// <summary>
    /// Gets the effect graph of <c>p:bgPr</c> as read when it has <c>mc:AlternateContent</c> branches that the effects do not show, or <see langword="null"/>. It stays when the effects are replaced, so that the write
    /// can report that the branches are lost (<see cref="EffectDagMapping.ReportReplaced"/>).
    /// </summary>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public EffectDagSource? EffectGraph { get; init; }

    /// <summary>Gives the details without those of the effects (the details of the list), for properties that replaced the effects.</summary>
    /// <returns>The details, or <see langword="null"/> when nothing is left.</returns>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public BackgroundReadDetails? WithoutEffects()
    {
        return Normalize(new BackgroundReadDetails(Fill, ShadeToTitleDeclared, null, PropertiesExtras, ReferenceExtras) { EffectGraph = EffectGraph });
    }

    /// <summary>Gives the details of the style reference only, for a background that no longer has properties.</summary>
    /// <returns>The details, or <see langword="null"/> when nothing is left.</returns>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public BackgroundReadDetails? WithoutProperties()
    {
        return Normalize(new BackgroundReadDetails(null, shadeToTitleDeclared: false, null, [], ReferenceExtras) { EffectGraph = EffectGraph });
    }

    /// <summary>Gives the details of the properties only, for a background that no longer has a style reference.</summary>
    /// <returns>The details, or <see langword="null"/> when nothing is left.</returns>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    public BackgroundReadDetails? WithoutReference()
    {
        return Normalize(new BackgroundReadDetails(Fill, ShadeToTitleDeclared, Effects, PropertiesExtras, []) { EffectGraph = EffectGraph });
    }

    private static BackgroundReadDetails? Normalize(BackgroundReadDetails details)
    {
        return details.IsEmpty ? null : details;
    }
}
