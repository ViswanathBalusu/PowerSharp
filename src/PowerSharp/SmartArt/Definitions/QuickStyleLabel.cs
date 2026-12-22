// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formatting;
using PowerSharp.RichText;
using PowerSharp.Themes;

namespace PowerSharp.SmartArt;

/// <summary>The formatting of the shapes with one style label (<c>dgm:styleLbl</c> of a quick-style definition; SR-SMA-092).</summary>
/// <param name="Name">The name (<c>@name</c>), such as <c>node1</c>.</param>
/// <param name="Scene">The 3D scene (<c>dgm:scene3d</c>), or <see langword="null"/> when absent.</param>
/// <param name="Shape3D">The 3D format of the shape (<c>dgm:sp3d</c>), or <see langword="null"/> when absent.</param>
/// <param name="TextProperties">The 3D format of the text (<c>dgm:txPr</c>), or <see langword="null"/> when absent or empty.</param>
/// <param name="Style">The references into the theme (<c>dgm:style</c>), or <see langword="null"/> when absent. The label keeps a copy.</param>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed record QuickStyleLabel(
    string Name,
    Scene3D? Scene = null,
    Shape3D? Shape3D = null,
    Text3DSpec? TextProperties = null,
    ShapeStyleReference? Style = null)
{
    private readonly ShapeStyleReference? _style = Style?.Copy();

    /// <summary>Gets a copy of the references into the theme (<c>dgm:style</c>), or <see langword="null"/> when absent. A change to the copy does not change the label.</summary>
    public ShapeStyleReference? Style
    {
        get => _style?.Copy();
        init => _style = value?.Copy();
    }

    /// <summary>Gets what the element keeps only to be written back.</summary>
    public DefinitionPreservation Preservation { get; internal init; } = DefinitionPreservation.None;

    // The node of the label itself, for the writer.
    internal ShapeStyleReference? OwnStyle => _style;

    // What the reads of the 3D elements kept beside them, for the writer.
    internal ThreeDReadDetails? SceneDetails { get; init; }

    internal ThreeDReadDetails? ShapeDetails { get; init; }

    internal ThreeDReadDetails? TextDetails { get; init; }
}
