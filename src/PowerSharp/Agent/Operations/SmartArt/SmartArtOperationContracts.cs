// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.AgentInterface.Operations.Text;

namespace PowerSharp.AgentInterface.Operations.SmartArt;

/// <summary>A node of a tree that an operation gives (spec 18 section 12.3, <c>NodeSpec</c>).</summary>
public sealed record SmartArtNodeSpecJson
{
    /// <summary>Gets the text; a line break starts a new paragraph.</summary>
    public required string Text { get; init; }

    /// <summary>Gets whether the node is an assistant.</summary>
    public bool? IsAssistant { get; init; }

    /// <summary>Gets the key of an existing node, whose formatting is kept (<c>setSmartArtNodes</c> only).</summary>
    public long? Id { get; init; }

    /// <summary>Gets the children.</summary>
    public IReadOnlyList<SmartArtNodeSpecJson>? Children { get; init; }
}

/// <summary>Adds a diagram (FR-SMA-311).</summary>
public sealed record AddSmartArtOperation() : DeckOperation("addSmartArt")
{
    /// <summary>Gets the slide, layout or master that receives the frame.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the layout, or <c>auto</c> for the one that is recommended for the nodes; <c>BasicBlockList</c> when left out.</summary>
    public string? Layout { get; init; }

    /// <summary>Gets the place of the frame.</summary>
    public required BoundsJson Bounds { get; init; }

    /// <summary>Gets the nodes; the layout's default number of empty nodes when left out.</summary>
    public IReadOnlyList<SmartArtNodeSpecJson>? Nodes { get; init; }

    /// <summary>Gets the nodes as nested list text, one line per node, instead of <see cref="Nodes"/>.</summary>
    public string? Outline { get; init; }

    /// <summary>Gets the color style.</summary>
    public string? ColorStyle { get; init; }

    /// <summary>Gets the quick style.</summary>
    public string? QuickStyle { get; init; }

    /// <summary>Gets whether the diagram runs from right to left.</summary>
    public bool? Reversed { get; init; }

    /// <summary>Gets the name of the shape.</summary>
    public string? Name { get; init; }

    /// <summary>Gets the alternative text.</summary>
    public string? AltText { get; init; }
}

/// <summary>Replaces the node tree (FR-SMA-312).</summary>
public sealed record SetSmartArtNodesOperation() : DeckOperation("setSmartArtNodes")
{
    /// <summary>Gets the frame.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the nodes; give them or <see cref="Outline"/>.</summary>
    public IReadOnlyList<SmartArtNodeSpecJson>? Nodes { get; init; }

    /// <summary>Gets the nodes as nested list text, one line per node.</summary>
    public string? Outline { get; init; }
}

/// <summary>Changes the color style, the quick style or both (FR-SMA-313).</summary>
public sealed record SetSmartArtStyleOperation() : DeckOperation("setSmartArtStyle")
{
    /// <summary>Gets the frame.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the color style.</summary>
    public string? ColorStyle { get; init; }

    /// <summary>Gets the quick style.</summary>
    public string? QuickStyle { get; init; }
}

/// <summary>Changes the layout (FR-SMA-313).</summary>
public sealed record SetSmartArtLayoutOperation() : DeckOperation("setSmartArtLayout")
{
    /// <summary>Gets the frame.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the layout, or <c>auto</c> for the one that is recommended for the nodes of the diagram.</summary>
    public required string Layout { get; init; }

    /// <summary>Gets whether formatting is kept for shapes that the new layout has too; kept when left out.</summary>
    public bool? KeepNodeFormatting { get; init; }
}

/// <summary>Turns the direction of a diagram (FR-SMA-313).</summary>
public sealed record SetSmartArtReversedOperation() : DeckOperation("setSmartArtReversed")
{
    /// <summary>Gets the frame.</summary>
    public required string Target { get; init; }

    /// <summary>Gets whether the diagram runs from right to left.</summary>
    public required bool Reversed { get; init; }
}

/// <summary>Adds a node (FR-SMA-314).</summary>
public sealed record AddSmartArtNodeOperation() : DeckOperation("addSmartArtNode")
{
    /// <summary>Gets the frame, for a node of the top level, or the node that receives a child.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the zero-based place among the siblings; the end when left out.</summary>
    public int? Position { get; init; }

    /// <summary>Gets the text.</summary>
    public string? Text { get; init; }

    /// <summary>Gets whether the node is an assistant.</summary>
    public bool? IsAssistant { get; init; }

    /// <summary>Gets the children of the new node.</summary>
    public IReadOnlyList<SmartArtNodeSpecJson>? Children { get; init; }
}

/// <summary>What a deletion does with the children of the node.</summary>
public enum SmartArtDeleteMode
{
    /// <summary>They are deleted with the node.</summary>
    Subtree,

    /// <summary>They take its place.</summary>
    PromoteChildren,
}

/// <summary>Deletes a node (FR-SMA-314).</summary>
public sealed record DeleteSmartArtNodeOperation() : DeckOperation("deleteSmartArtNode")
{
    /// <summary>Gets the node.</summary>
    public required string Target { get; init; }

    /// <summary>Gets what happens to the children; <c>subtree</c> when left out.</summary>
    [JsonConverter(typeof(SmartArtDeleteModeConverter))]
    public SmartArtDeleteMode? Mode { get; init; }
}

internal sealed class SmartArtDeleteModeConverter() : JsonStringEnumConverter<SmartArtDeleteMode>(System.Text.Json.JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>Moves a node with its subtree (FR-SMA-314).</summary>
public sealed record MoveSmartArtNodeOperation() : DeckOperation("moveSmartArtNode")
{
    /// <summary>Gets the node.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the new parent: a node, or the frame for the top level.</summary>
    public required string Parent { get; init; }

    /// <summary>Gets the zero-based place that the node has afterwards.</summary>
    public required int Position { get; init; }
}

/// <summary>Moves a node up one level (FR-SMA-314).</summary>
public sealed record PromoteSmartArtNodeOperation() : DeckOperation("promoteSmartArtNode")
{
    /// <summary>Gets the node.</summary>
    public required string Target { get; init; }
}

/// <summary>Moves a node under its previous sibling (FR-SMA-314).</summary>
public sealed record DemoteSmartArtNodeOperation() : DeckOperation("demoteSmartArtNode")
{
    /// <summary>Gets the node.</summary>
    public required string Target { get; init; }
}

/// <summary>Makes a node an assistant or a normal node (FR-SMA-314).</summary>
public sealed record SetSmartArtNodeAssistantOperation() : DeckOperation("setSmartArtNodeAssistant")
{
    /// <summary>Gets the node.</summary>
    public required string Target { get; init; }

    /// <summary>Gets whether it is an assistant.</summary>
    public required bool IsAssistant { get; init; }
}

/// <summary>A branch style of an organization chart.</summary>
public enum SmartArtBranch
{
    /// <summary>The subordinates stand side by side.</summary>
    Standard,

    /// <summary>They hang on both sides.</summary>
    BothHanging,

    /// <summary>They hang on the left.</summary>
    LeftHanging,

    /// <summary>They hang on the right.</summary>
    RightHanging,

    /// <summary>The layout chooses.</summary>
    Initial,
}

internal sealed class SmartArtBranchConverter() : JsonStringEnumConverter<SmartArtBranch>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>Sets or removes the branch style of a node of an organization chart (FR-SMA-318).</summary>
public sealed record SetOrgChartBranchOperation() : DeckOperation("setOrgChartBranch")
{
    /// <summary>Gets the node.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the branch style; <see langword="null"/> removes it, so that the node takes that of its parent.</summary>
    [JsonConverter(typeof(SmartArtBranchConverter))]
    public SmartArtBranch? Branch { get; init; }
}

/// <summary>Sets the fill, outline and effects of the background of a diagram (FR-SMA-313); what is left out stays.</summary>
public sealed record SetSmartArtBackgroundOperation() : DeckOperation("setSmartArtBackground")
{
    /// <summary>Gets the SmartArt frame.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the fill, as in <c>setFill</c>.</summary>
    public FillSpecJson? Fill { get; init; }

    /// <summary>Gets the outline of the whole diagram, as in <c>setLine</c>.</summary>
    public LineSpecJson? Line { get; init; }

    /// <summary>Gets the effects, as in <c>setEffects</c>.</summary>
    public EffectsSpecJson? Effects { get; init; }
}

/// <summary>Replaces a shape with text by a diagram whose nodes are its paragraphs (FR-SMA-266, FR-SMA-268).</summary>
public sealed record ConvertTextToSmartArtOperation() : DeckOperation("convertTextToSmartArt")
{
    /// <summary>Gets the shape.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the layout; <c>auto</c>, the recommended one, when left out.</summary>
    public string? Layout { get; init; }

    /// <summary>Gets the color style.</summary>
    public string? ColorStyle { get; init; }

    /// <summary>Gets the quick style.</summary>
    public string? QuickStyle { get; init; }
}

/// <summary>Replaces a diagram by a bulleted text box of its nodes (FR-SMA-267, FR-SMA-268).</summary>
public sealed record ConvertSmartArtToTextOperation() : DeckOperation("convertSmartArtToText")
{
    /// <summary>Gets the SmartArt frame.</summary>
    public required string Target { get; init; }

    /// <summary>Gets whether nodes that the layout does not show are written too.</summary>
    public bool? IncludeHiddenNodes { get; init; }
}

/// <summary>Replaces a diagram by a group of the shapes of its drawing (FR-SMA-319).</summary>
public sealed record ConvertSmartArtToShapesOperation() : DeckOperation("convertSmartArtToShapes")
{
    /// <summary>Gets the SmartArt frame.</summary>
    public required string Target { get; init; }
}

/// <summary>Lays a diagram out again and stores the drawing (FR-SMA-319).</summary>
public sealed record RefreshSmartArtDrawingOperation() : DeckOperation("refreshSmartArtDrawing")
{
    /// <summary>Gets the SmartArt frame, or <c>deck</c> for every diagram of the presentation.</summary>
    public required string Target { get; init; }
}

/// <summary>Replaces the text of a node (FR-SMA-315).</summary>
public sealed record SetSmartArtNodeTextOperation() : DeckOperation("setSmartArtNodeText")
{
    /// <summary>Gets the node.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the text; a line break starts a new paragraph. Give it or <see cref="Paragraphs"/>.</summary>
    public string? Text { get; init; }

    /// <summary>Gets the paragraphs, as in <c>setText</c>.</summary>
    public IReadOnlyList<TextParagraphJson>? Paragraphs { get; init; }

    /// <summary>Gets the text that the node must have now.</summary>
    public string? ExpectText { get; init; }
}

/// <summary>Where a shape of a node sits relative to the place the layout gives it; what is left out stays.</summary>
public sealed record SmartArtPlacementJson
{
    /// <summary>Gets the width in EMU.</summary>
    public long? SizeX { get; init; }

    /// <summary>Gets the height in EMU.</summary>
    public long? SizeY { get; init; }

    /// <summary>Gets the horizontal scale in percent.</summary>
    public double? ScaleX { get; init; }

    /// <summary>Gets the vertical scale in percent.</summary>
    public double? ScaleY { get; init; }

    /// <summary>Gets the horizontal offset along the flow, in percent.</summary>
    public double? LinearFactorX { get; init; }

    /// <summary>Gets the vertical offset along the flow, in percent.</summary>
    public double? LinearFactorY { get; init; }

    /// <summary>Gets the horizontal offset from the neighbor, in percent.</summary>
    public double? NeighborFactorX { get; init; }

    /// <summary>Gets the vertical offset from the neighbor, in percent.</summary>
    public double? NeighborFactorY { get; init; }

    /// <summary>Gets the scale of the radius of a circular layout, in percent.</summary>
    public double? RadialScale { get; init; }

    /// <summary>Gets the increment of the radius, in percent.</summary>
    public double? RadialIncrement { get; init; }

    /// <summary>Gets the rotation in degrees.</summary>
    [JsonPropertyName("angle")]
    public double? Degrees { get; init; }

    /// <summary>Gets whether the shape is mirrored horizontally.</summary>
    public bool? FlipHorizontal { get; init; }

    /// <summary>Gets whether the shape is mirrored vertically.</summary>
    public bool? FlipVertical { get; init; }

    /// <summary>Gets whether the text has a size of its own, which the layout does not fit.</summary>
    public bool? CustomText { get; init; }
}

/// <summary>Changes the shapes of a node (FR-SMA-316).</summary>
public sealed record SetSmartArtNodeFormatOperation() : DeckOperation("setSmartArtNodeFormat")
{
    /// <summary>Gets the fill, as in <c>setFill</c>.</summary>
    public FillSpecJson? Fill { get; init; }

    /// <summary>Gets the outline, as in <c>setLine</c>.</summary>
    public LineSpecJson? Line { get; init; }

    /// <summary>Gets the effects, as in <c>setEffects</c>.</summary>
    public EffectsSpecJson? Effects { get; init; }

    /// <summary>Gets the node.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the shape: <c>primary</c> (when left out), <c>all</c> or a presentation name.</summary>
    public string? Shape { get; init; }

    /// <summary>Gets the geometry preset.</summary>
    public string? Geometry { get; init; }

    /// <summary>Gets the placement.</summary>
    public SmartArtPlacementJson? Placement { get; init; }

    /// <summary>Gets whether the formatting of the node is removed first.</summary>
    public bool? Reset { get; init; }
}

/// <summary>Shows a picture for a node (FR-SMA-317).</summary>
public sealed record SetSmartArtNodePictureOperation() : DeckOperation("setSmartArtNodePicture")
{
    /// <summary>Gets the node.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the picture.</summary>
    public required Pictures.ImageSourceSpecJson Image { get; init; }
}
