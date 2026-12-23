// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

namespace PowerSharp.Animation;

// Effects of the shapes of a SmartArt graphic (T20.12.05, FR-ANI-146, SR-ANI-212). The background cannot be animated in PowerPoint.
#pragma warning disable RS0026 // The overloads of spec 20 section 3.6 differ in the type of the first arguments; the options are optional in each.
public abstract partial class AnimationSequence
{
    /// <summary>
    /// Adds an effect of a node of a SmartArt graphic at the end. It joins the build of the graphic that has the same class of effect and does not animate the node yet, and starts a new build when there is
    /// none.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="preset">The preset, for example from <see cref="EffectPresets.Resolve"/>.</param>
    /// <param name="trigger">What starts it.</param>
    /// <param name="options">What differs from the preset.</param>
    /// <returns>The effect.</returns>
    /// <exception cref="ArgumentException">The node is hidden or not in a graphic on the page, the catalog has no template for the preset, or the preset does not take one of the options.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException">The structure of the timing is not canonical.</exception>
    public AnimationEffect AddEffect(SmartArtNode node, EffectPresetKey preset, EffectTrigger trigger, EffectOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.ParentNode is null || node.Diagram.Parent is not SmartArtFrame frame || node.IsHidden || TargetOf(node) is not { } target)
        {
            throw new ArgumentException("The node is not shown by a SmartArt graphic of the page.", nameof(node));
        }

        GraphicBuild? entry = FindBuild(frame, preset.Class, target, static build => build.Diagram?.Build == DiagramBuildKind.One);
        return InsertParts(frame, [(target, true)], id => entry ?? new GraphicBuild(frame.Id, id) { Diagram = new DiagramBuildProperties(DiagramBuildKind.One) }, preset, trigger, options)[0];
    }

    /// <summary>Adds the effects that let a SmartArt graphic come in, or do something else, node by node: one for each node, all with the same preset.</summary>
    /// <param name="graphic">The graphic.</param>
    /// <param name="build">
    /// The order: <see cref="DiagramBuildKind.AllAtOnce"/> starts all nodes together; <see cref="DiagramBuildKind.One"/> takes one after the other as in the text pane; <see cref="DiagramBuildKind.LevelOne"/>
    /// too, but one level after the other; and <see cref="DiagramBuildKind.LevelAtOnce"/> starts the nodes of a level together. To animate the graphic as one object, add an effect to the frame.
    /// </param>
    /// <param name="preset">The preset, for example from <see cref="EffectPresets.Resolve"/>.</param>
    /// <param name="trigger">What starts the first effect. Each other step starts on a click.</param>
    /// <param name="options">What differs from the preset.</param>
    /// <param name="reverse">Whether the last node comes first.</param>
    /// <returns>The effects in order.</returns>
    /// <exception cref="ArgumentException">The graphic is not on the page or shows no node, the catalog has no template for the preset, or the preset does not take one of the options.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException">The structure of the timing is not canonical.</exception>
    public IReadOnlyList<AnimationEffect> AddEffects(SmartArtFrame graphic, DiagramBuildKind build, EffectPresetKey preset, EffectTrigger trigger, EffectOptions? options = null, bool reverse = false)
    {
        ArgumentNullException.ThrowIfNull(graphic);
        ModelProperty.ThrowIfUndefined(build, nameof(build));
        List<(int Level, ShapeSubTarget Target)> nodes = [];
        if (graphic.Diagram is { } diagram)
        {
            foreach (SmartArtNode node in diagram.GetAllNodes())
            {
                if (node.ParentNode is not null && !node.IsHidden && TargetOf(node) is { } target && nodes.Count <= MaxParts)
                {
                    nodes.Add((node.Level, target));
                }
            }
        }

        ThrowIfPartsAreWrong(nodes.Count, nameof(graphic));
        if (build is DiagramBuildKind.LevelOne or DiagramBuildKind.LevelAtOnce)
        {
            nodes = [.. nodes.OrderBy(static node => node.Level)];
        }

        if (reverse)
        {
            nodes.Reverse();
        }

        List<(ShapeSubTarget Sub, bool IsHead)> steps = [.. nodes.Select((node, place) => (node.Target, place == 0 || build switch
        {
            DiagramBuildKind.AllAtOnce => false,
            DiagramBuildKind.LevelAtOnce => node.Level != nodes[place - 1].Level,
            _ => true,
        }))];
        return InsertParts(graphic, steps, id => new GraphicBuild(graphic.Id, id) { Diagram = new DiagramBuildProperties(build, reverse ? true : null) }, preset, trigger, options);
    }

    // The target is a shape: the presentation point that shows the text of the node, as in the drawing. Before the graphic has presentation points it is the node itself.
    private static DiagramElementSubTarget? TargetOf(SmartArtNode node)
    {
        IReadOnlyList<SmartArtDrawingShape> shapes = node.GetDrawingShapes();
        string id = (shapes.FirstOrDefault(static shape => shape.Text is not null) ?? (shapes.Count > 0 ? shapes[0] : null))?.ModelId ?? node.ModelId;
        return Guid.TryParse(id, out Guid modelId) || Guid.TryParse(node.ModelId, out modelId) ? new DiagramElementSubTarget(modelId) : null;
    }
}
