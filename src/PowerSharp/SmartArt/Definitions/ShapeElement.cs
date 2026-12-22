// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.ComponentModel;
using PowerSharp.Primitives;

namespace PowerSharp.SmartArt;

/// <summary>One adjustment of a layout shape (<c>dgm:adj</c>).</summary>
/// <param name="Index">The one-based index of the adjustment (<c>@idx</c>).</param>
/// <param name="Value">The value (<c>@val</c>).</param>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed record ShapeAdjustment(int Index, double Value)
{
    /// <summary>Gets what the element keeps only to be written back.</summary>
    public DefinitionPreservation Preservation { get; internal init; } = DefinitionPreservation.None;
}

/// <summary>The output shape of a layout node (<c>dgm:shape</c>; SR-SMA-055).</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class ShapeElement : LayoutElement
{
    private readonly IReadOnlyList<ShapeAdjustment> _adjustments = [];

    internal ShapeElement()
    {
    }

    /// <summary>Gets the shape type (<c>@type</c>): a preset name, <c>none</c> (the default) or <c>conn</c>.</summary>
    public string Type { get; internal init; } = "none";

    /// <summary>Gets the rotation (<c>@rot</c>).</summary>
    public Angle Rotation { get; internal init; }

    /// <summary>Gets the offset of the z-order (<c>@zOrderOff</c>).</summary>
    public int ZOrderOffset { get; internal init; }

    /// <summary>Gets a value indicating whether the geometry is hidden (<c>@hideGeom</c>).</summary>
    public bool HideGeometry { get; internal init; }

    /// <summary>Gets a value indicating whether text entry is locked (<c>@lkTxEntry</c>).</summary>
    public bool LockTextEntry { get; internal init; }

    /// <summary>Gets a value indicating whether the shape is a picture placeholder (<c>@blipPhldr</c>).</summary>
    public bool PicturePlaceholder { get; internal init; }

    /// <summary>Gets the relationship ID of the picture (<c>@r:blip</c>), or <see langword="null"/> when absent.</summary>
    public string? BlipRelationshipId { get; internal init; }

    /// <summary>Gets the adjustments (<c>dgm:adjLst</c>) in document order.</summary>
    public IReadOnlyList<ShapeAdjustment> Adjustments
    {
        get => _adjustments;
        internal init => _adjustments = DefinitionList.Copy(value);
    }
}
