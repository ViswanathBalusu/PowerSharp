// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Equations;

/// <summary>
/// A base with a subscript and a superscript before it (<c>m:sPre</c>, <c>CT_SPre</c> of ECMA-376-1 section 22.1.2; spec 19 section
/// 3.3, FR-MTH-034, SR-MTH-035).
/// </summary>
/// <remarks>
/// <para>
/// The structure has the arguments <see cref="Subscript"/>, <see cref="Superscript"/> and <see cref="Base"/> and declares no
/// property of its own.
/// </para>
/// </remarks>
public sealed class MathPreSubSuperscript : MathNode
{
    /// <summary>Initializes a detached structure with empty arguments.</summary>
    public MathPreSubSuperscript()
    {
        Subscript = CreateArgument();
        Superscript = CreateArgument();
        Base = CreateArgument();
    }

    /// <summary>Gets the subscript before the base (<c>m:sub</c>).</summary>
    public MathArgument Subscript { get; }

    /// <summary>Gets the superscript before the base (<c>m:sup</c>).</summary>
    public MathArgument Superscript { get; }

    /// <summary>Gets the base (<c>m:e</c>).</summary>
    public MathArgument Base { get; }

    /// <inheritdoc/>
    internal override void CollectArguments(List<MathArgument> arguments)
    {
        arguments.Add(Subscript);
        arguments.Add(Superscript);
        arguments.Add(Base);
    }

    /// <summary>Creates a detached deep copy: the three arguments, the control properties and the preserved content (FR-MTH-009).</summary>
    /// <returns>The copy, which has no owner.</returns>
    public override MathPreSubSuperscript Clone()
    {
        var copy = new MathPreSubSuperscript();
        copy.Subscript.CopyFrom(Subscript);
        copy.Superscript.CopyFrom(Superscript);
        copy.Base.CopyFrom(Base);
        CopyCommonTo(copy);
        return copy;
    }
}

/// <summary>
/// A base with a subscript (<c>m:sSub</c>, <c>CT_SSub</c> of ECMA-376-1 section 22.1.2; spec 19 section 3.3, FR-MTH-034,
/// SR-MTH-036).
/// </summary>
/// <remarks>
/// <para>
/// The structure has the arguments <see cref="Base"/> and <see cref="Subscript"/> and declares no property of its own.
/// </para>
/// </remarks>
public sealed class MathSubscript : MathNode
{
    /// <summary>Initializes a detached subscript with an empty base and subscript.</summary>
    public MathSubscript()
    {
        Base = CreateArgument();
        Subscript = CreateArgument();
    }

    /// <summary>Gets the base (<c>m:e</c>).</summary>
    public MathArgument Base { get; }

    /// <summary>Gets the subscript (<c>m:sub</c>).</summary>
    public MathArgument Subscript { get; }

    /// <inheritdoc/>
    internal override void CollectArguments(List<MathArgument> arguments)
    {
        arguments.Add(Base);
        arguments.Add(Subscript);
    }

    /// <summary>Creates a detached deep copy: both arguments, the control properties and the preserved content (FR-MTH-009).</summary>
    /// <returns>The copy, which has no owner.</returns>
    public override MathSubscript Clone()
    {
        var copy = new MathSubscript();
        copy.Base.CopyFrom(Base);
        copy.Subscript.CopyFrom(Subscript);
        CopyCommonTo(copy);
        return copy;
    }
}

/// <summary>
/// A base with a superscript (<c>m:sSup</c>, <c>CT_SSup</c> of ECMA-376-1 section 22.1.2; spec 19 section 3.3, FR-MTH-034,
/// SR-MTH-036).
/// </summary>
/// <remarks>
/// <para>
/// The structure has the arguments <see cref="Base"/> and <see cref="Superscript"/> and declares no property of its own.
/// </para>
/// </remarks>
public sealed class MathSuperscript : MathNode
{
    /// <summary>Initializes a detached superscript with an empty base and superscript.</summary>
    public MathSuperscript()
    {
        Base = CreateArgument();
        Superscript = CreateArgument();
    }

    /// <summary>Gets the base (<c>m:e</c>).</summary>
    public MathArgument Base { get; }

    /// <summary>Gets the superscript (<c>m:sup</c>).</summary>
    public MathArgument Superscript { get; }

    /// <inheritdoc/>
    internal override void CollectArguments(List<MathArgument> arguments)
    {
        arguments.Add(Base);
        arguments.Add(Superscript);
    }

    /// <summary>Creates a detached deep copy: both arguments, the control properties and the preserved content (FR-MTH-009).</summary>
    /// <returns>The copy, which has no owner.</returns>
    public override MathSuperscript Clone()
    {
        var copy = new MathSuperscript();
        copy.Base.CopyFrom(Base);
        copy.Superscript.CopyFrom(Superscript);
        CopyCommonTo(copy);
        return copy;
    }
}

/// <summary>
/// A base with a subscript and a superscript after it (<c>m:sSubSup</c>, <c>CT_SSubSup</c> of ECMA-376-1 section 22.1.2; spec 19
/// section 3.3, FR-MTH-034, SR-MTH-036).
/// </summary>
/// <remarks>
/// <para>
/// The structure has the arguments <see cref="Base"/>, <see cref="Subscript"/> and <see cref="Superscript"/>.
/// <see cref="AlignScripts"/> is declared or <see langword="null"/>; <see cref="EffectiveAlignScripts"/> reports
/// <see langword="false"/> when none is declared.
/// </para>
/// </remarks>
public sealed class MathSubSuperscript : MathNode
{
    private bool? _alignScripts;

    /// <summary>Initializes a detached structure with empty arguments that declares no property.</summary>
    public MathSubSuperscript()
    {
        Base = CreateArgument();
        Subscript = CreateArgument();
        Superscript = CreateArgument();
    }

    /// <summary>Gets or sets the declared flag that aligns the subscript and the superscript with each other (<c>m:sSubSupPr/m:alnScr</c>).</summary>
    public bool? AlignScripts
    {
        get => _alignScripts;
        set => ModelProperty.Set(this, ref _alignScripts, value);
    }

    /// <summary>Gets <see cref="AlignScripts"/> when declared, otherwise the default <see langword="false"/>.</summary>
    public bool EffectiveAlignScripts => _alignScripts ?? false;

    /// <summary>Gets the base (<c>m:e</c>).</summary>
    public MathArgument Base { get; }

    /// <summary>Gets the subscript (<c>m:sub</c>).</summary>
    public MathArgument Subscript { get; }

    /// <summary>Gets the superscript (<c>m:sup</c>).</summary>
    public MathArgument Superscript { get; }

    /// <inheritdoc/>
    internal override void CollectArguments(List<MathArgument> arguments)
    {
        arguments.Add(Base);
        arguments.Add(Subscript);
        arguments.Add(Superscript);
    }

    /// <summary>Creates a detached deep copy: the declared values, the three arguments, the control properties and the preserved content (FR-MTH-009).</summary>
    /// <returns>The copy, which has no owner.</returns>
    public override MathSubSuperscript Clone()
    {
        var copy = new MathSubSuperscript { _alignScripts = _alignScripts };
        copy.Base.CopyFrom(Base);
        copy.Subscript.CopyFrom(Subscript);
        copy.Superscript.CopyFrom(Superscript);
        CopyCommonTo(copy);
        return copy;
    }
}
