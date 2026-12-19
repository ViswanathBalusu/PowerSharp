// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// The geometry of a freeform shape (<c>a:custGeom</c>, ECMA-376 Part 1 section 20.1.9.8): adjust values, guides, adjust handles,
/// connection sites, the text rectangle and the paths (spec 09 section 3.5, FR-SHP-160).
/// </summary>
/// <remarks>
/// <para>
/// <b>Model.</b> Every child of <c>a:custGeom</c> has a member, in schema order: <see cref="AdjustValues"/> (<c>avLst</c>),
/// <see cref="Guides"/> (<c>gdLst</c>), <see cref="Handles"/> (<c>ahLst</c>), <see cref="ConnectionSites"/> (<c>cxnLst</c>),
/// <see cref="TextRect"/> (<c>rect</c>) and <see cref="Paths"/> (<c>pathLst</c>). Coordinates are literals or guide references;
/// the formulas keep their original text (<see cref="GuideFormula.OriginalText"/>). Geometry that has no connection sites behaves
/// as having none (FR-SHP-167), and one with no text rectangle uses the whole shape.
/// </para>
/// <para>
/// <b>Value semantics.</b> The lists are copied when the geometry is created and cannot be changed through the properties, so a
/// value can be shared between shapes and threads, and a <see langword="with"/> expression returns a new value
/// (spec 09 section 3.5). Equality compares every member, the lists element by element in order.
/// </para>
/// <para>
/// <b>Validation.</b> Construction accepts any content, so that a damaged file can still be modeled; <see cref="Validate"/> and
/// <see cref="TryValidate"/> check that the geometry could be written and drawn: no missing commands or points, no negative path
/// extents and no literals the file format cannot hold. A message names the path and the command by zero-based index.
/// </para>
/// <para>
/// <b>Limits.</b> Geometry that a file declared with more guides, path commands, paths, connection sites or handles than the limits of the load allow holds only the
/// first ones; it stays in the file as it was, and evaluates to empty geometry with <c>PS0907</c> (FR-SHP-303). So does a copy
/// made with a <see langword="with"/> expression or an editing method, and it is not equal to geometry with the same members that
/// was complete. New geometry made with the constructor or the builder is complete.
/// </para>
/// </remarks>
public sealed partial record CustomGeometry : ShapeGeometry
{
    private ReadOnlyCollection<GeometryGuide> _adjustValues;
    private ReadOnlyCollection<GeometryGuide> _guides;
    private ReadOnlyCollection<AdjustHandle> _handles;
    private ReadOnlyCollection<ConnectionSite> _connectionSites;
    private ReadOnlyCollection<GeometryPath> _paths;

    /// <summary>Initializes custom geometry.</summary>
    /// <param name="adjustValues">The adjust values (<c>avLst</c>), in file order; copied.</param>
    /// <param name="guides">The guides (<c>gdLst</c>), in file order; copied.</param>
    /// <param name="handles">The adjust handles (<c>ahLst</c>), in file order; copied.</param>
    /// <param name="connectionSites">The connection sites (<c>cxnLst</c>), in file order; copied.</param>
    /// <param name="textRect">The text rectangle (<c>rect</c>), or <see langword="null"/> for the whole shape.</param>
    /// <param name="paths">The paths (<c>pathLst</c>), in file order, which is paint order; copied.</param>
    /// <exception cref="ArgumentNullException">A list is <see langword="null"/>.</exception>
    public CustomGeometry(
        IReadOnlyList<GeometryGuide> adjustValues,
        IReadOnlyList<GeometryGuide> guides,
        IReadOnlyList<AdjustHandle> handles,
        IReadOnlyList<ConnectionSite> connectionSites,
        GeometryTextRect? textRect,
        IReadOnlyList<GeometryPath> paths)
    {
        _adjustValues = GeometryLists.Copy(adjustValues, nameof(adjustValues));
        _guides = GeometryLists.Copy(guides, nameof(guides));
        _handles = GeometryLists.Copy(handles, nameof(handles));
        _connectionSites = GeometryLists.Copy(connectionSites, nameof(connectionSites));
        _paths = GeometryLists.Copy(paths, nameof(paths));
        TextRect = textRect;
    }

    /// <summary>Creates a builder of custom geometry from <see cref="PowerSharp.Primitives.Length"/> and <see cref="PowerSharp.Primitives.Angle"/> values (IR-SHP-008).</summary>
    /// <returns>A new, empty builder.</returns>
    public static CustomGeometryBuilder CreateBuilder()
    {
        return new CustomGeometryBuilder();
    }

    /// <summary>Gets the adjust values (<c>avLst</c>), in file order.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
    public IReadOnlyList<GeometryGuide> AdjustValues
    {
        get => _adjustValues;
        init => _adjustValues = GeometryLists.Copy(value, nameof(value));
    }

    /// <summary>Gets the guides (<c>gdLst</c>), in file order; a guide sees the adjust values and the guides before it (FR-SHP-118).</summary>
    /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
    public IReadOnlyList<GeometryGuide> Guides
    {
        get => _guides;
        init => _guides = GeometryLists.Copy(value, nameof(value));
    }

    /// <summary>Gets the adjust handles (<c>ahLst</c>), in file order.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
    public IReadOnlyList<AdjustHandle> Handles
    {
        get => _handles;
        init => _handles = GeometryLists.Copy(value, nameof(value));
    }

    /// <summary>Gets the connection sites (<c>cxnLst</c>), in file order; a site is numbered by its index.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
    public IReadOnlyList<ConnectionSite> ConnectionSites
    {
        get => _connectionSites;
        init => _connectionSites = GeometryLists.Copy(value, nameof(value));
    }

    /// <summary>Gets the text rectangle (<c>rect</c>), or <see langword="null"/> when the geometry declares none.</summary>
    public GeometryTextRect? TextRect { get; init; }

    /// <summary>Gets the paths (<c>pathLst</c>), in file order, which is paint order.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
    public IReadOnlyList<GeometryPath> Paths
    {
        get => _paths;
        init => _paths = GeometryLists.Copy(value, nameof(value));
    }

    /// <summary>
    /// Gets a value indicating whether the geometry holds only a part of what the file declared, because the rest is over a
    /// geometry limit, so that it evaluates to empty geometry (FR-SHP-303). It takes part in equality, because callers cache the
    /// evaluation under the geometry (spec 09 section 6.4).
    /// </summary>
    internal bool ExceedsLimit { get; init; }

    /// <summary>Tells whether another custom geometry has equal members, the lists element by element in order.</summary>
    /// <param name="other">The other geometry.</param>
    /// <returns><see langword="true"/> when they are equal.</returns>
    public bool Equals(CustomGeometry? other)
    {
        return other is not null
            && (ReferenceEquals(this, other)
                || (ExceedsLimit == other.ExceedsLimit
                    && EqualityComparer<GeometryTextRect?>.Default.Equals(TextRect, other.TextRect)
                    && GeometryLists.SequenceEqual(_adjustValues, other._adjustValues)
                    && GeometryLists.SequenceEqual(_guides, other._guides)
                    && GeometryLists.SequenceEqual(_handles, other._handles)
                    && GeometryLists.SequenceEqual(_connectionSites, other._connectionSites)
                    && GeometryLists.SequenceEqual(_paths, other._paths)));
    }

    /// <summary>Gets a hash code of the members and the lists.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(TextRect);
        GeometryLists.AddTo(ref hash, _adjustValues);
        GeometryLists.AddTo(ref hash, _guides);
        GeometryLists.AddTo(ref hash, _handles);
        GeometryLists.AddTo(ref hash, _connectionSites);
        GeometryLists.AddTo(ref hash, _paths);
        hash.Add(ExceedsLimit);
        return hash.ToHashCode();
    }
}
