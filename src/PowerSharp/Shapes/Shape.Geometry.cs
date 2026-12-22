// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.Shapes.Effective;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Shapes;

// The declared geometry of a shape (spec 09 sections 3.4 and 3.5, T09.28.01) and what a change of it does to connectors (T09.29.04, FR-SHP-088).
public abstract partial class Shape
{
    private ShapeGeometry? _geometry;

    /// <summary>
    /// Gets or sets the geometry that the shape declares (<c>a:prstGeom</c> or <c>a:custGeom</c> of <c>p:spPr</c>), or <see langword="null"/> when it
    /// declares none. It is the one place where the geometry is kept; the table of the readers and writers (<c>ShapeGeometryTable</c>) stores and
    /// takes it here. Auto shapes, connectors and pictures make it public; the other kinds have no geometry, and what is stored on one of them is
    /// not written.
    /// </summary>
    /// <remarks>
    /// A change of the geometry of a shape in a tree frees the connector ends of that tree that are glued to a connection site which the old geometry
    /// had and the new one has not, in the same change (FR-SHP-088). While a reader builds the tree the ends stay as the file declares them.
    /// </remarks>
    internal ShapeGeometry? DeclaredGeometry
    {
        get => _geometry;
        set
        {
            if (Equals(_geometry, value))
            {
                return;
            }

            // The sites may move with the geometry, and the connectors glued to them follow in the same change.
            using ChangeBatch follow = ConnectorUpdater.Begin(this);
            if (Tree is not { IsIdAssignmentDeferred: false } tree
                || FindLostEnds(tree, value) is not { } lost)
            {
                ModelProperty.Set(this, ref _geometry, value);
                return;
            }

            using var batch = ChangeBatch.Begin(tree);
            ModelProperty.Set(this, ref _geometry, value);
            foreach ((Connector connector, bool isStart) in lost)
            {
                if (isStart)
                {
                    connector.Start = null;
                }
                else
                {
                    connector.End = null;
                }
            }
        }
    }

    /// <summary>
    /// Gets or sets whether the shape came from a <c>p:sp</c> or <c>p:cxnSp</c> of a file. Such a shape without geometry is written without it, as it was
    /// read, whereas a new one gets its default (<c>GeometryMapping.WriteGeometry</c>). The reader sets it when it makes the shape; it is no state of the
    /// model, so it is neither journaled nor versioned.
    /// </summary>
    internal bool IsFromFile { get; set; }

    // The connector ends that lose their site when the declared geometry becomes the given one, or null when none does.
    private List<(Connector Connector, bool IsStart)>? FindLostEnds(ShapeTree tree, ShapeGeometry? value)
    {
        int before = CountSites(_geometry ?? InheritedGeometry());
        int after = CountSites(value ?? InheritedGeometry());
        if (after >= before)
        {
            return null;
        }

        List<(Connector, bool)>? lost = null;
        foreach (Shape shape in tree.Descendants())
        {
            if (shape is not Connector connector)
            {
                continue;
            }

            if (IsLost(connector.Start, before, after))
            {
                (lost ??= []).Add((connector, true));
            }

            if (IsLost(connector.End, before, after))
            {
                (lost ??= []).Add((connector, false));
            }
        }

        return lost;
    }

    private bool IsLost(ConnectionEnd? end, int before, int after)
    {
        return end is { } glued && glued.ShapeId == Id && glued.SiteIndex >= after && glued.SiteIndex < before;
    }

    /// <summary>Gets the geometry that applies now, also inside a change batch, where the value of the effective geometry is that before the batch.</summary>
    internal ShapeGeometry CurrentGeometry => _geometry ?? InheritedGeometry();

    // What applies when the shape declares no geometry. Read from the shapes, not from the resolved value, which is cached per version and therefore
    // stale inside a batch.
    private ShapeGeometry InheritedGeometry()
    {
        foreach (Shape level in GetPlaceholderChain())
        {
            if (!ReferenceEquals(level, this) && level.DeclaredGeometry is { } geometry)
            {
                return geometry;
            }
        }

        return EffectiveGeometryResolver.GetDefault(this);
    }

    // The number of sites does not depend on the size of the shape, so presets are evaluated in a box of one inch.
    private static int CountSites(ShapeGeometry geometry)
    {
        return geometry is CustomGeometry custom
            ? custom.ConnectionSites.Count
            : GeometryEvaluator.Evaluate(geometry, new Length(914_400), new Length(914_400)).ConnectionSites.Count;
    }
}
