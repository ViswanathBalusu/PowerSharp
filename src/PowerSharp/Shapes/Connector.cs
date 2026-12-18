// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Shapes;

/// <summary>
/// A line or connector whose ends may be glued to the connection sites of other shapes (ECMA-376 Part 1, PresentationML
/// <c>p:cxnSp</c>; spec 09 sections 3.3, 3.4 and 4.11, IR-SHP-001, FR-SHP-002). A connector holds no text (FR-SHP-192).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Start"/> and <see cref="End"/> name the shape and site each end is glued to (<c>p:cNvCxnSpPr/a:stCxn</c> and
/// <c>a:endCxn</c>, FR-SHP-180); <see langword="null"/> means the end is free. Ends are references by shape ID, so gluing an
/// end does not move the connector: the connector engine recomputes the geometry when an attached shape moves or when the
/// connector is rerouted (S09.11).
/// </para>
/// <para>
/// The other members of spec 09 section 3.4 are added by the tasks that own them: the geometry (S09.03 to S09.05),
/// <c>Reroute</c> (S09.11), the formatting (<c>Format</c>, chapter 10) and the style reference (<c>Style</c>, chapter 08).
/// </para>
/// </remarks>
public sealed partial class Connector : Shape
{
    private ConnectionEnd? _start;
    private ConnectionEnd? _end;

    /// <summary>Initializes a detached connector without an ID whose ends are free.</summary>
    internal Connector()
    {
    }

    /// <summary>Gets <see cref="ShapeKind.Connector"/>.</summary>
    public override ShapeKind Kind => ShapeKind.Connector;

    /// <summary>
    /// Gets or sets the shape and connection site the start of the connector is glued to (<c>a:stCxn</c>, FR-SHP-180), or
    /// <see langword="null"/> when the start is free; assigning <see langword="null"/> detaches it. The geometry is not changed.
    /// </summary>
    /// <remarks>
    /// While the connector is part of a shape tree the end must name another shape of that tree, at any depth, that is not a
    /// group: groups have no connection sites (FR-SHP-188). Whether the site index exists on the target's geometry is checked
    /// when the end is resolved (FR-SHP-182). A detached connector accepts any end. An end read from a file is kept as read
    /// even when its shape is missing (spec 09 section 3.7).
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The connector is in a shape tree and the end names no shape of it, names a group or names the connector itself.
    /// Nothing changes.
    /// </exception>
    public ConnectionEnd? Start
    {
        get => _start;
        set
        {
            ThrowIfInvalidTarget(value);
            ModelProperty.Set(this, ref _start, value);
        }
    }

    /// <summary>
    /// Gets or sets the shape and connection site the end of the connector is glued to (<c>a:endCxn</c>, FR-SHP-180), or
    /// <see langword="null"/> when the end is free; assigning <see langword="null"/> detaches it. The geometry is not changed.
    /// </summary>
    /// <remarks>The same rules as for <see cref="Start"/> apply.</remarks>
    /// <exception cref="ArgumentException">
    /// The connector is in a shape tree and the end names no shape of it, names a group or names the connector itself.
    /// Nothing changes.
    /// </exception>
    public ConnectionEnd? End
    {
        get => _end;
        set
        {
            ThrowIfInvalidTarget(value);
            ModelProperty.Set(this, ref _end, value);
        }
    }

    /// <summary>
    /// Sets both ends as a file declares them (<c>a:stCxn</c>, <c>a:endCxn</c>), without checking their targets: an end whose
    /// shape is missing is kept as read and reported when it is resolved (FR-SHP-182). Records one change when an end differs.
    /// </summary>
    /// <param name="start">The start, or <see langword="null"/> when the file declares none.</param>
    /// <param name="end">The end, or <see langword="null"/> when the file declares none.</param>
    internal void SetEndsAsRead(ConnectionEnd? start, ConnectionEnd? end)
    {
        if (_start == start && _end == end)
        {
            return;
        }

        ModelProperty.WillSet(this, ref _start);
        _start = start;
        ModelProperty.WillSet(this, ref _end);
        _end = end;
        OnChanged(ChangeKind.Property);
    }

    private void ThrowIfInvalidTarget(ConnectionEnd? value)
    {
        if (value is not { } end || Tree is not { } tree)
        {
            return;
        }

        string id = end.ShapeId.ToString(CultureInfo.InvariantCulture);
        Shape? target = tree.FindById(end.ShapeId);
        if (target is null)
        {
            throw new ArgumentException(
                "The tree of " + DiagnosticName + " has no shape with ID " + id + " to glue the end to.",
                nameof(value));
        }

        if (ReferenceEquals(target, this))
        {
            throw new ArgumentException("A connector cannot be glued to itself (ID " + id + ").", nameof(value));
        }

        if (target is GroupShape)
        {
            throw new ArgumentException(
                "Shape " + id + " is a group, and groups have no connection sites; glue the end to a shape inside the group.",
                nameof(value));
        }
    }
}
