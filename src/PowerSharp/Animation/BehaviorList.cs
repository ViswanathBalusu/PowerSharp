// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;

namespace PowerSharp.Animation;

/// <summary>
/// The behaviors of an effect or of another time container (spec 20 section 3.5, FR-ANI-073, FR-ANI-074): a typed view over the
/// behavior nodes among the child nodes of the container, reached through <see cref="CommonTimeNode.Behaviors"/>, with the creation
/// methods <see cref="AddAnimate"/>, <see cref="AddColor"/>, <see cref="AddEffect"/>, <see cref="AddMotion"/>,
/// <see cref="AddRotation"/>, <see cref="AddScale"/>, <see cref="AddSet"/> and <see cref="AddCommand"/>.
/// </summary>
/// <remarks>
/// <para>
/// The list is a view and holds no nodes of its own: the behaviors are children of the container (<c>p:childTnLst</c>) and stay in the
/// order they have there, between and after any nested containers. Enumerating, counting and indexing the list skip the nodes that
/// are not behaviors, and nothing allocates on read.
/// </para>
/// <para>
/// A creation method appends one new behavior to the child nodes and returns it attached. The behavior has the ID that the timing
/// gives it (a container that is not in a timing yet leaves it to the timing it is added to, FR-ANI-006), no other attribute, and an
/// explicit <see cref="BehaviorNode.Target"/>: the target that was passed, or else the target of the effect
/// (<see cref="GetEffectiveTarget"/>), because PowerPoint requires an explicit target on every behavior (FR-ANI-074). The behavior is
/// attached whole, so one creation method records one change of the presentation. A container that is a leaf, which cannot have
/// child nodes, throws <see cref="InvalidOperationException"/> and nothing changes (FR-ANI-005).
/// </para>
/// </remarks>
public sealed class BehaviorList : IReadOnlyList<BehaviorNode>
{
    private readonly TimeNode _owner;

    /// <summary>Initializes the view of the behaviors of <paramref name="owner"/>.</summary>
    /// <param name="owner">The effect or container whose child nodes the view lists.</param>
    internal BehaviorList(TimeNode owner)
    {
        _owner = owner;
    }

    /// <summary>Gets the number of behaviors among the child nodes of the container.</summary>
    public int Count
    {
        get
        {
            int count = 0;
            if (_owner.ChildrenOrNull is { } children)
            {
                foreach (TimeNode node in children)
                {
                    if (node is BehaviorNode)
                    {
                        count++;
                    }
                }
            }

            return count;
        }
    }

    /// <summary>Gets the behavior at <paramref name="index"/>, counted among the behaviors only.</summary>
    /// <param name="index">The zero-based position.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="Count"/>.</exception>
    public BehaviorNode this[int index]
    {
        get
        {
            if (index >= 0 && _owner.ChildrenOrNull is { } children)
            {
                int position = 0;
                foreach (TimeNode node in children)
                {
                    if (node is BehaviorNode behavior && position++ == index)
                    {
                        return behavior;
                    }
                }
            }

            throw new ArgumentOutOfRangeException(nameof(index), index, "The index is not a position of a behavior of the container.");
        }
    }

    /// <summary>
    /// Returns the target that a behavior of this container gets when it declares none and that the creation methods preset: the target
    /// of the effect (FR-ANI-074). The effect is the nearest node, starting with the container and going up, that is an effect (it
    /// declares a preset or has the node type of an effect); a container that has none is its own effect. Its target is the first
    /// explicit target of a behavior in its subtree, in document order. An effect that has none lets the next effect above answer.
    /// </summary>
    /// <returns>The target, or <see langword="null"/> when no behavior of the effect has an explicit target yet.</returns>
    public AnimationTarget? GetEffectiveTarget()
    {
        return BehaviorTargets.Resolve(_owner);
    }

    /// <summary>Appends a new animate behavior (<c>p:anim</c>).</summary>
    /// <param name="target">What it animates; <see langword="null"/> for the target of the effect (<see cref="GetEffectiveTarget"/>).</param>
    /// <returns>The attached behavior, with its ID and target but without attributes.</returns>
    /// <exception cref="InvalidOperationException">The container is a leaf node, which cannot have child nodes.</exception>
    public AnimateBehavior AddAnimate(AnimationTarget? target = null)
    {
        return Append(new AnimateBehavior(), target);
    }

    /// <summary>Appends a new color behavior (<c>p:animClr</c>).</summary>
    /// <param name="target">What it animates; <see langword="null"/> for the target of the effect (<see cref="GetEffectiveTarget"/>).</param>
    /// <returns>The attached behavior, with its ID and target but without attributes.</returns>
    /// <exception cref="InvalidOperationException">The container is a leaf node, which cannot have child nodes.</exception>
    public AnimateColorBehavior AddColor(AnimationTarget? target = null)
    {
        return Append(new AnimateColorBehavior(), target);
    }

    /// <summary>Appends a new filter effect behavior (<c>p:animEffect</c>).</summary>
    /// <param name="target">What it animates; <see langword="null"/> for the target of the effect (<see cref="GetEffectiveTarget"/>).</param>
    /// <returns>The attached behavior, with its ID and target but without attributes.</returns>
    /// <exception cref="InvalidOperationException">The container is a leaf node, which cannot have child nodes.</exception>
    public AnimateEffectBehavior AddEffect(AnimationTarget? target = null)
    {
        return Append(new AnimateEffectBehavior(), target);
    }

    /// <summary>Appends a new motion behavior (<c>p:animMotion</c>).</summary>
    /// <param name="target">What it animates; <see langword="null"/> for the target of the effect (<see cref="GetEffectiveTarget"/>).</param>
    /// <returns>The attached behavior, with its ID and target but without attributes.</returns>
    /// <exception cref="InvalidOperationException">The container is a leaf node, which cannot have child nodes.</exception>
    public AnimateMotionBehavior AddMotion(AnimationTarget? target = null)
    {
        return Append(new AnimateMotionBehavior(), target);
    }

    /// <summary>Appends a new rotation behavior (<c>p:animRot</c>).</summary>
    /// <param name="target">What it animates; <see langword="null"/> for the target of the effect (<see cref="GetEffectiveTarget"/>).</param>
    /// <returns>The attached behavior, with its ID and target but without attributes.</returns>
    /// <exception cref="InvalidOperationException">The container is a leaf node, which cannot have child nodes.</exception>
    public AnimateRotationBehavior AddRotation(AnimationTarget? target = null)
    {
        return Append(new AnimateRotationBehavior(), target);
    }

    /// <summary>Appends a new scale behavior (<c>p:animScale</c>).</summary>
    /// <param name="target">What it animates; <see langword="null"/> for the target of the effect (<see cref="GetEffectiveTarget"/>).</param>
    /// <returns>The attached behavior, with its ID and target but without attributes.</returns>
    /// <exception cref="InvalidOperationException">The container is a leaf node, which cannot have child nodes.</exception>
    public AnimateScaleBehavior AddScale(AnimationTarget? target = null)
    {
        return Append(new AnimateScaleBehavior(), target);
    }

    /// <summary>Appends a new set behavior (<c>p:set</c>).</summary>
    /// <param name="target">What it animates; <see langword="null"/> for the target of the effect (<see cref="GetEffectiveTarget"/>).</param>
    /// <returns>The attached behavior, with its ID and target but without attributes.</returns>
    /// <exception cref="InvalidOperationException">The container is a leaf node, which cannot have child nodes.</exception>
    public SetBehavior AddSet(AnimationTarget? target = null)
    {
        return Append(new SetBehavior(), target);
    }

    /// <summary>Appends a new command behavior (<c>p:cmd</c>).</summary>
    /// <param name="target">What it animates; <see langword="null"/> for the target of the effect (<see cref="GetEffectiveTarget"/>).</param>
    /// <returns>The attached behavior, with its ID and target but without attributes.</returns>
    /// <exception cref="InvalidOperationException">The container is a leaf node, which cannot have child nodes.</exception>
    public CommandBehavior AddCommand(AnimationTarget? target = null)
    {
        return Append(new CommandBehavior(), target);
    }

    /// <summary>Returns an enumerator over the behaviors, in order.</summary>
    /// <returns>The enumerator.</returns>
    public IEnumerator<BehaviorNode> GetEnumerator()
    {
        if (_owner.ChildrenOrNull is not { } children)
        {
            yield break;
        }

        foreach (TimeNode node in children)
        {
            if (node is BehaviorNode behavior)
            {
                yield return behavior;
            }
        }
    }

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    // The target is set while the behavior is still detached, so that the creation is one recorded change: the attachment.
    private T Append<T>(T behavior, AnimationTarget? target)
        where T : BehaviorNode
    {
        AnimationTarget? preset = target ?? BehaviorTargets.Resolve(_owner);
        if (preset is not null)
        {
            behavior.Target = preset;
        }

        _owner.Children.Add(behavior);
        return behavior;
    }
}

// The inheritance of the target of the effect (FR-ANI-074): a behavior that declares none animates the target of the effect that
// contains it. The effect has no target of its own in the tree; its target is the one its behaviors name.
internal static class BehaviorTargets
{
    /// <summary>
    /// Resolves the target that a behavior without one inherits, for a behavior or a creation in <paramref name="container"/>:
    /// starting with the container and going up, the first effect that has a behavior with an explicit target answers; with no effect
    /// among the ancestors, the container itself is the effect. Reading never changes the tree.
    /// </summary>
    /// <param name="container">The time node that holds, or is going to hold, the behavior.</param>
    /// <returns>The target, or <see langword="null"/> when there is none.</returns>
    internal static AnimationTarget? Resolve(TimeNode container)
    {
        bool sawEffect = false;
        TimeNode node = container;
        while (true)
        {
            if (IsEffect(node))
            {
                sawEffect = true;
                if (FirstTarget(node) is { } target)
                {
                    return target;
                }
            }

            if (node.Parent is not TimeNode parent)
            {
                break;
            }

            node = parent;
        }

        return sawEffect ? null : FirstTarget(container);
    }

    // An effect par declares a preset (presetClass) and PowerPoint gives it a node type of the effect kinds (spec 20 section 6.2).
    internal static bool IsEffect(TimeNode node)
    {
        CommonTimeNode timing = node.Timing;
        return timing.PresetClass is not null
            || timing.NodeType is TimeNodeType.ClickEffect or TimeNodeType.WithEffect or TimeNodeType.AfterEffect;
    }

    // The first explicit target of a behavior in the subtree, in document order: the child nodes (p:childTnLst) in order, each
    // before the next, then the sub nodes (p:subTnLst). Iterative, so that a deeply nested tree of a file cannot overflow the stack.
    private static AnimationTarget? FirstTarget(TimeNode root)
    {
        if (root.ChildrenOrNull is null && root.SubNodesOrNull is null)
        {
            return null;
        }

        var pending = new Stack<TimeNode>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            TimeNode node = pending.Pop();
            if (node is BehaviorNode { Target: { } target })
            {
                return target;
            }

            PushReversed(pending, node.SubNodesOrNull);
            PushReversed(pending, node.ChildrenOrNull);
        }

        return null;
    }

    private static void PushReversed(Stack<TimeNode> pending, TimeNodeList? list)
    {
        if (list is null)
        {
            return;
        }

        for (int i = list.Count - 1; i >= 0; i--)
        {
            pending.Push(list[i]);
        }
    }
}
