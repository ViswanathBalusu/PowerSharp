// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Equations;

/// <summary>
/// A box that groups its content and controls how it breaks and aligns (<c>m:box</c>, <c>CT_Box</c> of ECMA-376-1 section 22.1.2;
/// spec 19 section 3.3, FR-MTH-023, SR-MTH-023).
/// </summary>
/// <remarks>
/// <para>
/// The structure has the argument <see cref="Base"/>. Every property is declared or <see langword="null"/>; the
/// <c>Effective</c> properties report the defaults: <see cref="NoBreak"/> is on, the other flags are off and there is no manual break.
/// </para>
/// </remarks>
public sealed class MathBox : MathNode
{
    /// <summary>The value of <see cref="NoBreak"/> of an <c>m:box</c> without <c>m:noBreak</c>: on (SR-MTH-023).</summary>
    internal const bool DefaultNoBreak = true;

    private bool? _operatorEmulator;
    private bool? _noBreak;
    private bool? _differential;
    private MathBreak? _break;
    private bool? _alignmentPoint;

    /// <summary>Initializes a detached box with an empty base that declares no property.</summary>
    public MathBox()
    {
        Base = CreateArgument();
    }

    /// <summary>Gets or sets the declared flag that makes the box act as an operator for spacing (<c>m:boxPr/m:opEmu</c>).</summary>
    public bool? OperatorEmulator
    {
        get => _operatorEmulator;
        set => ModelProperty.Set(this, ref _operatorEmulator, value);
    }

    /// <summary>Gets or sets the declared flag that forbids a line break inside the box (<c>m:noBreak</c>).</summary>
    public bool? NoBreak
    {
        get => _noBreak;
        set => ModelProperty.Set(this, ref _noBreak, value);
    }

    /// <summary>Gets or sets the declared flag that marks the box as a differential, such as the d of dx (<c>m:diff</c>).</summary>
    public bool? Differential
    {
        get => _differential;
        set => ModelProperty.Set(this, ref _differential, value);
    }

    /// <summary>
    /// Gets or sets the manual line break before the box (<c>m:brk</c>), with the character of the next line that aligns with the
    /// alignment point (1 to 255), or <see langword="null"/> for no break.
    /// </summary>
    public MathBreak? Break
    {
        get => _break;
        set => ModelProperty.Set(this, ref _break, value);
    }

    /// <summary>Gets or sets the declared flag that makes the box an alignment point (<c>m:aln</c>).</summary>
    public bool? AlignmentPoint
    {
        get => _alignmentPoint;
        set => ModelProperty.Set(this, ref _alignmentPoint, value);
    }

    /// <summary>Gets <see cref="OperatorEmulator"/> when declared, otherwise the default <see langword="false"/>.</summary>
    public bool EffectiveOperatorEmulator => _operatorEmulator ?? false;

    /// <summary>Gets <see cref="NoBreak"/> when declared, otherwise the default <see langword="true"/>.</summary>
    public bool EffectiveNoBreak => _noBreak ?? DefaultNoBreak;

    /// <summary>Gets <see cref="Differential"/> when declared, otherwise the default <see langword="false"/>.</summary>
    public bool EffectiveDifferential => _differential ?? false;

    /// <summary>Gets <see cref="AlignmentPoint"/> when declared, otherwise the default <see langword="false"/>.</summary>
    public bool EffectiveAlignmentPoint => _alignmentPoint ?? false;

    /// <summary>Gets the argument that carries the box content (<c>m:e</c>).</summary>
    public MathArgument Base { get; }

    /// <inheritdoc/>
    internal override void CollectArguments(List<MathArgument> arguments)
    {
        arguments.Add(Base);
    }

    /// <summary>Creates a detached deep copy: the declared values, the base, the control properties and the preserved content (FR-MTH-009).</summary>
    /// <returns>The copy, which has no owner.</returns>
    public override MathBox Clone()
    {
        var copy = new MathBox
        {
            _operatorEmulator = _operatorEmulator,
            _noBreak = _noBreak,
            _differential = _differential,
            _break = _break,
            _alignmentPoint = _alignmentPoint,
        };
        copy.Base.CopyFrom(Base);
        CopyCommonTo(copy);
        return copy;
    }
}
