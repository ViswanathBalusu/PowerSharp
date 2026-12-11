// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Equations;

/// <summary>
/// A function applied to an argument, such as sin x (<c>m:func</c>, <c>CT_Func</c> of ECMA-376-1 section 22.1.2; spec 19 section 3.3,
/// FR-MTH-027, SR-MTH-027).
/// </summary>
/// <remarks>
/// <para>
/// The structure has the arguments <see cref="Name"/> and <see cref="Base"/> and declares no property of its own; its control
/// properties format the structure's own glyphs.
/// </para>
/// </remarks>
public sealed class MathFunction : MathNode
{
    /// <summary>Initializes a detached function with an empty name and base.</summary>
    public MathFunction()
    {
        Name = CreateArgument();
        Base = CreateArgument();
    }

    /// <summary>Gets the function name (<c>m:fName</c>), for example the run <c>sin</c>.</summary>
    public MathArgument Name { get; }

    /// <summary>Gets the argument the function is applied to (<c>m:e</c>).</summary>
    public MathArgument Base { get; }

    /// <inheritdoc/>
    internal override void CollectArguments(List<MathArgument> arguments)
    {
        arguments.Add(Name);
        arguments.Add(Base);
    }

    /// <summary>Creates a detached deep copy: both arguments, the control properties and the preserved content (FR-MTH-009).</summary>
    /// <returns>The copy, which has no owner.</returns>
    public override MathFunction Clone()
    {
        var copy = new MathFunction();
        copy.Name.CopyFrom(Name);
        copy.Base.CopyFrom(Base);
        CopyCommonTo(copy);
        return copy;
    }
}
