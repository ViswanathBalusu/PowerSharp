// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Packaging.Opc;

/// <summary>
/// One relationship of a relationships part: the typed, identified link from a source part (or from the package) to a target
/// (ECMA-376-2:2021 clause 9.3.2, FR-PKG-150).
/// </summary>
/// <param name="Id">The identifier, an <c>xsd:ID</c> that is unique within the relationships part (FR-PKG-151).</param>
/// <param name="Type">The relationship type, a URI compared case-sensitively (FR-PKG-156).</param>
/// <param name="Target">
/// The target exactly as written: a relative reference for an internal target (<c>slides/slide1.xml</c>, <c>../media/image1.png</c>,
/// <c>ppt/presentation.xml</c> for a package relationship), or an absolute URI for an external one. Neither is ever normalized, so a
/// relationship that is read and written again keeps its text (FR-PKG-160).
/// </param>
/// <param name="TargetMode">Whether the target is a part of the package or an external resource.</param>
public sealed record Relationship(string Id, string Type, string Target, TargetMode TargetMode)
{
    /// <summary>
    /// Gets the part that an internal target denotes, resolved against the source part (FR-PKG-153), or <see langword="null"/> for an external
    /// target and for an internal target that does not resolve to a valid part name (reported with PS0632 when read). The part does not have to
    /// exist: a relationship to a missing part is a dangling relationship that is kept (FR-PKG-154).
    /// </summary>
    public PartName? ResolvedTarget { get; init; }

    /// <summary>
    /// Gets the fragment of an internal target as written, without the <c>#</c> (FR-PKG-162), or <see langword="null"/> when the target has
    /// none or does not resolve. <see cref="Target"/> still holds the whole text.
    /// </summary>
    public string? Fragment { get; init; }

    /// <summary>
    /// Gets the type as the relationships part wrote it when reading changed <see cref="Type"/> (a Strict type read as its Transitional
    /// counterpart, FR-PKG-302), or <see langword="null"/> when the type is as written.
    /// </summary>
    public string? OriginalType { get; init; }
}
