// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Animation;

/// <summary>What an effect, a behavior or a media node acts on (<c>p:tgtEl</c>, FR-ANI-090). Targets are immutable values; assign another one to change it.</summary>
[ModelHierarchy]
public abstract record AnimationTarget
{
    private protected AnimationTarget()
    {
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
