// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Animation;

/// <summary>What an effect, a behavior or a media node acts on (<c>p:tgtEl</c>, FR-ANI-090). Targets are immutable values; assign another one to change it.</summary>
[ModelHierarchy]
public abstract record AnimationTarget
{
    private protected AnimationTarget()
    {
    }

    /// <summary>
    /// Finds what the target names on a page: the shape, and the paragraphs, the text, the series and category or the SmartArt node of a part (FR-ANI-092). Nothing is read from media or from
    /// outside.
    /// </summary>
    /// <param name="owner">The page whose timing has the target: a slide, a layout or a master.</param>
    /// <returns>What was found, or what is missing.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="owner"/> is <see langword="null"/>.</exception>
    public TargetResolution Resolve(SlideBase owner)
    {
        System.ArgumentNullException.ThrowIfNull(owner);
        return TargetResolver.Resolve(this, owner);
    }
}

/// <summary>The slide itself (<c>p:sldTgt</c>).</summary>
public sealed record SlideTarget : AnimationTarget;

/// <summary>An ink shape (<c>p:inkTgt</c>).</summary>
/// <param name="ShapeId">The shape ID (<see cref="Shapes.Shape.Id"/>) of the ink on the same page.</param>
public sealed record InkTarget(uint ShapeId) : AnimationTarget;

/// <summary>A shape, or a part of it (<c>p:spTgt</c>, FR-ANI-091).</summary>
/// <param name="ShapeId">The shape ID (<see cref="Shapes.Shape.Id"/>) of the shape on the same page.</param>
/// <param name="Sub">The part of the shape, or <see langword="null"/> for the whole shape.</param>
public sealed record ShapeTarget(uint ShapeId, ShapeSubTarget? Sub = null) : AnimationTarget;
