// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.RichText;

namespace PowerSharp.Equations;

/// <summary>
/// The math-specific properties of a <see cref="MathRun"/>: literal text, normal text, alphabet, style, a manual break and an
/// alignment point (<c>m:rPr</c>, <c>CT_RPR</c> of ECMA-376-1 section 22.1.2; spec 19 section 3.3, FR-MTH-050, SR-MTH-051).
/// </summary>
/// <remarks>
/// <para>
/// Every property is declared or <see langword="null"/>; <see langword="null"/> means that the attribute is absent and the default
/// applies. <see cref="EffectiveLiteral"/>, <see cref="EffectiveNormalText"/>, <see cref="EffectiveScript"/> and
/// <see cref="EffectiveAlignmentPoint"/> report the defaults. The style has no fixed default: when <see cref="Style"/> is absent
/// it follows the content of the run (spec 19 section 6.6.3). The character formatting (font, size, color) is not here but in
/// <see cref="MathRun.DrawingProperties"/>. The run owns its properties from its creation and never replaces them.
/// </para>
/// </remarks>
public sealed class MathRunProperties : ModelNode
{
    /// <summary>The alphabet of a run without <c>m:scr</c>: Roman (spec 19 FR-MTH-050).</summary>
    internal const MathScript DefaultScript = MathScript.Roman;

    /// <summary>What a run without properties of its own declares: nothing. It is shared, so nothing may be set on it.</summary>
    internal static readonly MathRunProperties None = new();

    private bool? _literal;
    private bool? _normalText;
    private MathEnumSlot<MathScript>? _script;
    private MathEnumSlot<MathStyle>? _style;
    private MathBreak? _break;
    private bool? _alignmentPoint;

    /// <summary>Initializes properties that declare nothing. The run creates them.</summary>
    internal MathRunProperties()
    {
    }

    /// <summary>Gets or sets the declared flag that sets the run as literal text, without operator spacing or automatic functions (<c>m:lit</c>).</summary>
    public bool? Literal
    {
        get => _literal;
        set => ModelProperty.Set(this, ref _literal, value);
    }

    /// <summary>Gets or sets the declared flag that sets the run as normal text, in the font of the text around the equation (<c>m:nor</c>).</summary>
    public bool? NormalText
    {
        get => _normalText;
        set => ModelProperty.Set(this, ref _normalText, value);
    }

    /// <summary>
    /// Gets or sets the declared alphabet (<c>m:scr</c>), or <see langword="null"/>. A value that a file holds and the schema does
    /// not define reads as <see cref="MathScript.Unknown"/> and is written back as it was read.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="MathScript"/>; nothing changes.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="MathScript.Unknown"/> and the property holds no unknown token; nothing changes.</exception>
    public MathScript? Script
    {
        get => _script?.Value;
        set => MathProperties.SetEnum(this, MathTokens.Scripts, ref _script, value, nameof(value));
    }

    /// <summary>
    /// Gets or sets the declared style (<c>m:sty</c>), or <see langword="null"/>, which leaves it to the content (spec 19 section
    /// 6.6.3). A value that a file holds and the schema does not define reads as <see cref="MathStyle.Unknown"/> and is written back as it was read.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="MathStyle"/>; nothing changes.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="MathStyle.Unknown"/> and the property holds no unknown token; nothing changes.</exception>
    public MathStyle? Style
    {
        get => _style?.Value;
        set => MathProperties.SetEnum(this, MathTokens.Styles, ref _style, value, nameof(value));
    }

    /// <summary>
    /// Gets or sets the manual line break before the run (<c>m:brk</c>), with the character of the next line that aligns with the
    /// alignment point (1 to 255), or <see langword="null"/> for no break.
    /// </summary>
    public MathBreak? Break
    {
        get => _break;
        set => ModelProperty.Set(this, ref _break, value);
    }

    /// <summary>Gets or sets the declared flag that makes the run an alignment point (<c>m:aln</c>).</summary>
    public bool? AlignmentPoint
    {
        get => _alignmentPoint;
        set => ModelProperty.Set(this, ref _alignmentPoint, value);
    }

    /// <summary>Gets <see cref="Literal"/> when declared, otherwise the default <see langword="false"/>.</summary>
    public bool EffectiveLiteral => _literal ?? false;

    /// <summary>Gets <see cref="NormalText"/> when declared, otherwise the default <see langword="false"/>.</summary>
    public bool EffectiveNormalText => _normalText ?? false;

    /// <summary>Gets <see cref="Script"/> when declared with a schema member, otherwise the default <see cref="MathScript.Roman"/>.</summary>
    public MathScript EffectiveScript => MathProperties.Resolve(MathTokens.Scripts, _script, DefaultScript);

    /// <summary>Gets <see cref="AlignmentPoint"/> when declared, otherwise the default <see langword="false"/>.</summary>
    public bool EffectiveAlignmentPoint => _alignmentPoint ?? false;

    /// <inheritdoc/>
    internal override string DiagnosticName => "MathRunProperties";

    /// <summary>Gets the attribute value of <see cref="Script"/> for writers: the raw token of an unknown value, or <see langword="null"/> when none is declared.</summary>
    internal string? ScriptToken => MathProperties.ToToken(MathTokens.Scripts, _script);

    /// <summary>Gets the attribute value of <see cref="Style"/> for writers: the raw token of an unknown value, or <see langword="null"/> when none is declared.</summary>
    internal string? StyleToken => MathProperties.ToToken(MathTokens.Styles, _style);

    /// <summary>Marks the text body that holds the run layout-dirty before a change is recorded (FR-MTH-010).</summary>
    internal override void BeforeChangeRecorded()
    {
        TextBody.MarkLayoutDirty(this);
    }

    /// <summary>Creates detached properties that declare the same values and hold the same preserved content.</summary>
    /// <returns>The copy, which has no owner.</returns>
    internal MathRunProperties Clone()
    {
        var copy = new MathRunProperties
        {
            _literal = _literal,
            _normalText = _normalText,
            _script = _script,
            _style = _style,
            _break = _break,
            _alignmentPoint = _alignmentPoint,
        };
        MathCloning.CopyPreserved(this, copy);
        return copy;
    }

    /// <summary>Sets <see cref="Script"/> from the <c>m:val</c> attribute of a file; a token that the schema does not define is kept as <c>Unknown</c>. For readers.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetScriptFromToken(string token)
    {
        MathProperties.SetEnumFromToken(this, MathTokens.Scripts, ref _script, token, nameof(token));
    }

    /// <summary>Sets <see cref="Style"/> from the <c>m:val</c> attribute of a file; a token that the schema does not define is kept as <c>Unknown</c>. For readers.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetStyleFromToken(string token)
    {
        MathProperties.SetEnumFromToken(this, MathTokens.Styles, ref _style, token, nameof(token));
    }
}
