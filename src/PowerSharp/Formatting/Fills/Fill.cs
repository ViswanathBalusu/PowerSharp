// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formatting;

// The fill records of spec 10 section 3.3 (IR-FMT-001, FR-FMT-001, FR-FMT-003). The six fill kinds of EG_FillProperties are
// a closed hierarchy: the base constructor is not accessible outside the assembly, so a switch expression over the records
// is exhaustive. A declared fill that is null means "inherit" (FR-FMT-001); it is never represented by a record. The records
// are immutable and carry value equality, so one instance can be shared by shapes, groups, backgrounds, text runs, table
// cells, chart elements, SmartArt, line fills and fill overlays (FR-FMT-003). GradientFill, PatternFill and PictureFill are
// added by T10.01.02, T10.01.03 and T10.01.04 together with their static helpers.

/// <summary>
/// A fill as a file declares it (<c>EG_FillProperties</c>): <see cref="NoFill"/>, <see cref="GroupFill"/>, <see cref="SolidFill"/> and,
/// in later tasks, gradient, pattern and picture fills. A <see langword="null"/> declared fill means "inherit" and is never a
/// <see cref="Fill"/>. Fills are immutable records with value equality and are shared between every owner kind.
/// </summary>
[ModelHierarchy]
public abstract record Fill
{
    private protected Fill()
    {
    }

    /// <summary>Gets the shared "no fill" value (<c>a:noFill</c>).</summary>
    public static NoFill None => NoFill.Shared;

    /// <summary>Gets the shared "use the fill of the parent group" value (<c>a:grpFill</c>).</summary>
    public static GroupFill Group => GroupFill.Shared;

    /// <summary>Creates a solid fill (<c>a:solidFill</c>).</summary>
    /// <param name="color">The declared color with its ordered transforms.</param>
    /// <returns>A solid fill of <paramref name="color"/>.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="color"/> is <see langword="null"/>.</exception>
    public static SolidFill Solid(ColorSpec color)
    {
        return new SolidFill(color);
    }
}

/// <summary>The fill that paints nothing (<c>a:noFill</c>). All instances are equal; <see cref="Fill.None"/> is the shared one.</summary>
public sealed record NoFill : Fill
{
    internal static readonly NoFill Shared = new();
}

/// <summary>The fill that uses the fill of the enclosing group shape (<c>a:grpFill</c>). All instances are equal; <see cref="Fill.Group"/> is the shared one.</summary>
public sealed record GroupFill : Fill
{
    internal static readonly GroupFill Shared = new();
}
