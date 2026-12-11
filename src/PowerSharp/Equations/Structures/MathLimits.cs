// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Equations;

/// <summary>
/// A base with a limit below it, such as the limit of a function (<c>m:limLow</c>, <c>CT_LimLow</c> of ECMA-376-1 section 22.1.2;
/// spec 19 section 3.3, FR-MTH-029, SR-MTH-029).
/// </summary>
/// <remarks>
/// <para>
/// The structure has the arguments <see cref="Base"/> and <see cref="Limit"/> and declares no property of its own.
/// </para>
/// </remarks>
public sealed class MathLowerLimit : MathNode
{
    /// <summary>Initializes a detached lower limit with an empty base and limit.</summary>
    public MathLowerLimit()
    {
        Base = CreateArgument();
        Limit = CreateArgument();
    }

    /// <summary>Gets the base (<c>m:e</c>).</summary>
    public MathArgument Base { get; }

    /// <summary>Gets the limit below the base (<c>m:lim</c>).</summary>
    public MathArgument Limit { get; }

    /// <inheritdoc/>
    internal override void CollectArguments(List<MathArgument> arguments)
    {
        arguments.Add(Base);
        arguments.Add(Limit);
    }

    /// <summary>Creates a detached deep copy: both arguments, the control properties and the preserved content (FR-MTH-009).</summary>
    /// <returns>The copy, which has no owner.</returns>
    public override MathLowerLimit Clone()
    {
        var copy = new MathLowerLimit();
        copy.Base.CopyFrom(Base);
        copy.Limit.CopyFrom(Limit);
        CopyCommonTo(copy);
        return copy;
    }
}

/// <summary>
/// A base with a limit above it (<c>m:limUpp</c>, <c>CT_LimUpp</c> of ECMA-376-1 section 22.1.2; spec 19 section 3.3, FR-MTH-029,
/// SR-MTH-029).
/// </summary>
/// <remarks>
/// <para>
/// The structure has the arguments <see cref="Base"/> and <see cref="Limit"/> and declares no property of its own.
/// </para>
/// </remarks>
public sealed class MathUpperLimit : MathNode
{
    /// <summary>Initializes a detached upper limit with an empty base and limit.</summary>
    public MathUpperLimit()
    {
        Base = CreateArgument();
        Limit = CreateArgument();
    }

    /// <summary>Gets the base (<c>m:e</c>).</summary>
    public MathArgument Base { get; }

    /// <summary>Gets the limit above the base (<c>m:lim</c>).</summary>
    public MathArgument Limit { get; }

    /// <inheritdoc/>
    internal override void CollectArguments(List<MathArgument> arguments)
    {
        arguments.Add(Base);
        arguments.Add(Limit);
    }

    /// <summary>Creates a detached deep copy: both arguments, the control properties and the preserved content (FR-MTH-009).</summary>
    /// <returns>The copy, which has no owner.</returns>
    public override MathUpperLimit Clone()
    {
        var copy = new MathUpperLimit();
        copy.Base.CopyFrom(Base);
        copy.Limit.CopyFrom(Limit);
        CopyCommonTo(copy);
        return copy;
    }
}
