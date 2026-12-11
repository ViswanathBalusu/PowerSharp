// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// A preset text warp evaluated for one text box size (spec 09 section 3.6, FR-SHP-151; ECMA-376 Part 1 section 20.1.9.19,
/// <c>a:prstTxWarp</c>): the paths of its envelope in text-box local EMU, with their tight bounds, the adjust handles and the value
/// of every guide.
/// </summary>
/// <remarks>
/// <para>
/// A warp with two envelope paths (for example <see cref="PresetTextWarp.Plain"/>, <see cref="PresetTextWarp.Stop"/> or
/// <see cref="PresetTextWarp.CanUp"/>) has the upper edge first and the lower edge second; a warp with a single path
/// (<see cref="PresetTextWarp.ArchUp"/>, <see cref="PresetTextWarp.Circle"/>, ...) has that path only. A warp without an envelope
/// (<see cref="PresetTextWarp.NoShape"/>, and <see cref="PresetTextWarp.Unknown"/>, which is treated as it, FR-SHP-153) has no
/// paths. The envelope paths are the ones the text of the body is mapped onto (spec 24); the mapping is not part of this type.
/// </para>
/// <para>
/// The result is the one of <see cref="GeometryEvaluator.EvaluateWarp"/>; it is immutable and safe to share between threads.
/// </para>
/// </remarks>
public sealed class EvaluatedTextWarp
{
    private readonly EvaluatedGeometry _geometry;

    internal EvaluatedTextWarp(PresetTextWarp warp, EvaluatedGeometry geometry)
    {
        Warp = warp;
        _geometry = geometry;
    }

    /// <summary>Gets the warp that was evaluated, as given; <see cref="PresetTextWarp.Unknown"/> is evaluated as <see cref="PresetTextWarp.NoShape"/>.</summary>
    public PresetTextWarp Warp { get; }

    /// <summary>
    /// Gets the envelope paths in definition order, in text-box local EMU with arcs converted to cubic Béziers; empty for a warp
    /// without an envelope. A path with a coordinate that is not finite is left out (<c>PS0910</c>).
    /// </summary>
    public IReadOnlyList<EvaluatedPath> Paths => _geometry.Paths;

    /// <summary>Gets the tight bounds of the envelope paths; <see cref="EvaluatedRect.Empty"/> when there is no segment.</summary>
    public EvaluatedRect PathBounds => _geometry.PathBounds;

    /// <summary>
    /// Gets the adjust handles (<c>a:ahLst</c>) of the warp in list order, with the adjust values they are bound to and their
    /// evaluated limits.
    /// </summary>
    public IReadOnlyList<EvaluatedHandle> Handles => _geometry.Handles;

    /// <summary>Gets the value of a built-in guide, adjust value or guide of the warp (see <see cref="EvaluatedGeometry.GetGuide"/>).</summary>
    /// <param name="name">The name, for example <c>adj</c> or <c>stAng</c>.</param>
    /// <returns>The value: EMU for coordinates, 60,000ths of a degree for angles.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="System.ArgumentException">The warp defines no guide <paramref name="name"/> and it is not built in.</exception>
    public double GetGuide(string name)
    {
        return _geometry.GetGuide(name);
    }
}
