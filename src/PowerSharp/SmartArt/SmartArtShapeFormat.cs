// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.SmartArt;

/// <summary>
/// One shape of a node: the overrides on its presentation point (<c>dgm:spPr</c> and the <c>cust*</c> attributes) and its effective formatting (spec 18 section 3.4,
/// FR-SMA-060 to FR-SMA-063, FR-SMA-066). A member that is <see langword="null"/> is inherited from the styles of the diagram.
/// </summary>
/// <remarks>Every change makes the cached drawing stale.</remarks>
public sealed class SmartArtShapeFormat
{
    private readonly SmartArtPoint _point;

    internal SmartArtShapeFormat(SmartArtPoint point)
    {
        _point = point;
    }

    /// <summary>Gets the name of the layout node of the shape (<c>prSet@presName</c>).</summary>
    public string PresentationName => _point.PropertySet?.PresentationName ?? string.Empty;

    /// <summary>Gets the style label of the shape (<c>prSet@presStyleLbl</c>), or <see langword="null"/> for a point without an output shape.</summary>
    public string? StyleLabel => _point.PropertySet?.StyleLabel;

    /// <summary>Gets or sets the fill override.</summary>
    public Fill? Fill
    {
        get => _point.ShapeProperties?.Format.Fill;
        set => Change(format => format.Fill = value, value is null);
    }

    /// <summary>Gets or sets the line override; a member it leaves out is inherited.</summary>
    public LineProperties? Line
    {
        get => _point.ShapeProperties?.Format.Line;
        set => Change(format => format.Line = value, value is null);
    }

    /// <summary>Gets or sets the effects override.</summary>
    public EffectProperties? Effects
    {
        get => _point.ShapeProperties?.Format.Effects;
        set => Change(format => format.Effects = value, value is null);
    }

    /// <summary>Gets or sets the scene override.</summary>
    public Scene3D? Scene3D
    {
        get => _point.ShapeProperties?.Format.Scene3D;
        set => Change(format => format.Scene3D = value, value is null);
    }

    /// <summary>Gets or sets the shape 3D override.</summary>
    public Shape3D? Shape3D
    {
        get => _point.ShapeProperties?.Format.Shape3D;
        set => Change(format => format.Shape3D = value, value is null);
    }

    /// <summary>Gets the geometry that replaces the shape of the layout node, or <see langword="null"/> (FR-SMA-062).</summary>
    public ShapeGeometry? Geometry => _point.ShapeProperties?.Geometry;

    /// <summary>Gets or sets the placement that a person gave the shape; setting a record without values removes it.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public CustomPlacement Placement
    {
        get => CustomPlacement.From(_point.PropertySet?.CustomPlacement);
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            PointCustomPlacement placement = value.ToPoint();
            if (value == Placement || _point.PropertySet is not { } properties)
            {
                return;
            }

            SmartArtDiagram diagram = Diagram;
            using var batch = ChangeBatch.Begin(diagram);
            properties.CustomPlacement = placement;
            diagram.MarkStale(SmartArtStaleReason.NodeFormatting);
        }
    }

    internal SmartArtPoint Point => _point;

    internal bool HasOverrides => _point.PropertySet?.CustomPlacement is not null || HasShapeOverrides(_point);

    private SmartArtDiagram Diagram => _point.FindAncestor<SmartArtDiagram>()
        ?? throw new InvalidOperationException("The shape of the point " + _point.ModelId + " was removed from its diagram.");

    /// <summary>Replaces the shape of the layout node with a preset shape (<c>a:prstGeom</c>).</summary>
    /// <param name="preset">The shape.</param>
    public void SetGeometry(PresetShape preset)
    {
        SetGeometry(PresetGeometry.Create(preset));
    }

    /// <summary>Removes the geometry override, so that the layout node gives the shape again.</summary>
    public void ClearGeometry()
    {
        SetGeometry((ShapeGeometry?)null);
    }

    /// <summary>Returns the formatting that the shape is shown with, with the source level of each value (FR-SMA-066).</summary>
    /// <returns>The effective formatting, as of the presentation points that the diagram has.</returns>
    public SmartArtEffectiveFormat GetEffective()
    {
        return SmartArtEffectiveValues.Get(_point);
    }

    internal static bool HasShapeOverrides(SmartArtPoint point)
    {
        return point.ShapeProperties is { } properties
            && (properties.Fill is not null || properties.Line is not null || properties.Effects is not null
                || properties.Scene3D is not null || properties.Shape3D is not null || properties.Geometry is not null);
    }

    // Takes every override away.
    internal static void Clear(SmartArtPoint point)
    {
        if (point.ShapeProperties is { } shape && HasShapeOverrides(point))
        {
            shape.Format.Fill = null;
            shape.Format.Line = null;
            shape.Format.Effects = null;
            shape.Format.Scene3D = null;
            shape.Format.Shape3D = null;
            shape.Geometry = null;
        }

        if (point.PropertySet is { CustomPlacement: not null } properties)
        {
            properties.CustomPlacement = null;
        }
    }

    private void SetGeometry(ShapeGeometry? geometry)
    {
        if (Equals(Geometry, geometry))
        {
            return;
        }

        SmartArtDiagram diagram = Diagram;
        using var batch = ChangeBatch.Begin(diagram);
        Properties().Geometry = geometry;
        diagram.MarkStale(SmartArtStaleReason.NodeFormatting);
    }

    private void Change(Action<ShapeFormat> set, bool removes)
    {
        if (removes && _point.ShapeProperties is null)
        {
            return;
        }

        SmartArtDiagram diagram = Diagram;
        using var batch = ChangeBatch.Begin(diagram);
        set(Properties().Format);
        diagram.MarkStale(SmartArtStaleReason.NodeFormatting);
    }

    private SmartArtShapeProperties Properties()
    {
        return _point.ShapeProperties ?? (_point.ShapeProperties = new SmartArtShapeProperties());
    }
}
