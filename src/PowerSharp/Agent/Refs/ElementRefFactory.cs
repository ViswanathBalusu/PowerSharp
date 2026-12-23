// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace PowerSharp.AgentInterface;

/// <summary>
/// Builds the canonical ref of a model node (spec 38 section 4.2, FR-AIX-100): the inverse of resolution. <see cref="ElementRef.Of(object)"/>
/// and <see cref="RefResolver.Of(object)"/> are the public entry points.
/// </summary>
/// <remarks>
/// <para>
/// A page gives the scope (<c>slide:</c>, <c>layout:</c>, <c>master:</c>, <c>notesMaster</c>, <c>notes:</c>, <c>handoutMaster</c>), a section gives <c>section:</c> and the presentation
/// gives <c>deck</c>. Every other node is addressed by one step from an ancestor: the factory walks up the owners of the node, asks the
/// registered step resolvers whether one of them leads from that ancestor to the node
/// (<see cref="IRefStepResolver.TryGetStep(object, object, out RefStep)"/>), and repeats from that ancestor until it reaches a page or a section.
/// The ancestor need not be the parent: a shape in a group is addressed directly under its page. The nearest ancestor that a resolver
/// accepts wins, and resolvers are asked in registration order, so the result does not depend on anything but the model and the
/// registration.
/// </para>
/// <para>
/// Nothing is allocated on the way except the ref and its step array; the steps are collected in an inline buffer. The ref is made of
/// ids and positions only, never of document text. A node is not addressable while it is detached, when its page is not part of the
/// presentation, or when no registered resolver addresses its type.
/// </para>
/// </remarks>
internal static class ElementRefFactory
{
    // No ref of the model comes near this depth: shape, text, paragraph and run are four steps, a chart point six.
    private const int MaxSteps = 16;

    /// <summary>Tries to create the canonical ref of a node.</summary>
    /// <param name="resolver">The resolver whose step resolvers address the node.</param>
    /// <param name="node">The node: the presentation, a page or a node inside a page.</param>
    /// <param name="reference">The ref, or <see langword="null"/> when the node has none.</param>
    /// <param name="problem">Why the node has no ref (type names only, no document text), or <see langword="null"/> on success.</param>
    /// <returns><see langword="true"/> when the node has a canonical ref.</returns>
    internal static bool TryCreate(RefResolver resolver, object node, [NotNullWhen(true)] out ElementRef? reference, [NotNullWhen(false)] out string? problem)
    {
        reference = null;
        if (node is Presentation)
        {
            reference = ElementRef.Deck;
            problem = null;
            return true;
        }

        // A SmartArt node is a view of its data point, which is the node of the model.

        if (node is PowerSharp.SmartArt.SmartArtNode smartArtNode)

        {

            node = smartArtNode.Point;

        }


        if (ChartRefFormatter.TryCreate(resolver, node, out reference, out bool isChartPoint) || isChartPoint)
        {
            problem = reference is null ? "The series of the point has no canonical ref." : null;
            return reference is not null;
        }

        if (node is not ModelNode start)
        {
            problem = "A " + node.GetType().Name + " is not a node of the document model, so it has no ref.";
            return false;
        }

        var buffer = default(StepBuffer);
        Span<RefStep> steps = buffer;
        int count = 0;
        ModelNode current = start;
        while (current is not (SlideBase or Section))
        {
            if (!TryFindStep(resolver, current, out ModelNode? ancestor, out RefStep step))
            {
                problem = "A " + current.GetType().Name + " has no canonical ref: it is detached, or no registered step resolver addresses it.";
                return false;
            }

            if (count == MaxSteps)
            {
                problem = "The ref of a " + start.GetType().Name + " would have more than " + MaxSteps.ToString(System.Globalization.CultureInfo.InvariantCulture) + " steps.";
                return false;
            }

            steps[count++] = step;
            current = ancestor;
        }

        if (!DocumentModelRefResolver.TryGetScope(current, out RefScope scope, out problem))
        {
            return false;
        }

        steps[..count].Reverse();
        reference = new ElementRef(scope, steps[..count]);
        return true;
    }

    // The nearest ancestor from which a registered resolver leads to the node, with that resolver's step.
    private static bool TryFindStep(RefResolver resolver, ModelNode node, [NotNullWhen(true)] out ModelNode? ancestor, out RefStep step)
    {
        IRefStepResolver[] resolvers = resolver.Registered;
        for (ModelNode? candidate = node.Parent; candidate is not null; candidate = candidate.Parent)
        {
            foreach (IRefStepResolver stepResolver in resolvers)
            {
                if (stepResolver.TryGetStep(candidate, node, out step))
                {
                    ancestor = candidate;
                    return true;
                }
            }
        }

        ancestor = null;
        step = default;
        return false;
    }

    [InlineArray(MaxSteps)]
    private struct StepBuffer
    {
        private RefStep _element0;
    }
}
