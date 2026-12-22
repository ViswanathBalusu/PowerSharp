// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.RichText;

namespace PowerSharp.Equations;

/// <summary>Formatting of every run and structure of a math item in one call (spec 19 section 3.3, FR-MTH-075, FR-MTH-010).</summary>
public sealed partial class MathItem
{
    /// <summary>
    /// Applies <paramref name="format"/> to the DrawingML character formatting of the whole item (FR-MTH-075): the
    /// <see cref="MathRun.DrawingProperties"/> of every math run, and the <see cref="MathNode.ControlProperties"/> of every
    /// structure. A run read from a file that has no drawing properties and a structure without control properties get properties
    /// that declare nothing first, so that <paramref name="format"/> sees a set to write to in every case. The control
    /// properties of an argument (the format of its end mark) are changed only where the argument already has them, so that applying
    /// a format does not add an <c>m:ctrlPr</c> to every argument of the equation. The call records one change and marks the text body
    /// layout-dirty, however many properties it touches; a call that changes no value records nothing.
    /// </summary>
    /// <param name="format">
    /// The change to make to one set of run properties, for example <c>properties =&gt; properties.Bold = true</c>. It is called once
    /// for each set, a structure before the nodes inside it and the zones in order, and must not change the structure of the equation. When it throws, the properties it was called for before
    /// keep the change, and the one change of the call is recorded all the same.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="format"/> is <see langword="null"/>.</exception>
    public void ApplyFormat(Action<RunProperties> format)
    {
        ArgumentNullException.ThrowIfNull(format);

        // The layout-dirty mark comes from the property sets that change, which mark their body before they record.
        using var batch = ChangeBatch.Begin(this);
        var zones = new List<MathZone>();
        if (Content is MathParagraph paragraph)
        {
            zones.AddRange(paragraph.Zones);
        }
        else
        {
            zones.Add((MathZone)Content);
        }

        // An explicit stack instead of recursion: the nesting limit bounds the depth, but a walk should not depend on it. Nodes are pushed
        // in reverse so that they are visited in document order.
        var pending = new Stack<MathNode>();
        var arguments = new List<MathArgument>();
        foreach (MathZone zone in zones)
        {
            PushReversed(pending, zone.Nodes);
            while (pending.Count > 0)
            {
                MathNode node = pending.Pop();
                if (node is MathRun run)
                {
                    format(run.GetOrCreateDrawingProperties());
                    continue;
                }

                if (node.ControlProperties is { } control)
                {
                    format(control);
                }

                arguments.Clear();
                node.CollectArguments(arguments);
                for (int i = 0; i < arguments.Count; i++)
                {
                    if (arguments[i].ControlPropertiesOrNull is { } endMark)
                    {
                        format(endMark);
                    }
                }

                // Last argument first, because the stack reverses the order.
                for (int i = arguments.Count - 1; i >= 0; i--)
                {
                    PushReversed(pending, arguments[i].Nodes);
                }
            }
        }
    }

    /// <summary>
    /// Applies a run-format patch to every math run and every structure's control properties of the item (FR-MTH-075), as
    /// <see cref="ApplyFormat(Action{RunProperties})"/> visits them. The call records one change.
    /// </summary>
    /// <param name="patch">The change.</param>
    /// <exception cref="ArgumentNullException"><paramref name="patch"/> or its <see cref="RunFormatPatch.Clear"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A value of the patch is not one that the run properties accept; nothing changes.</exception>
    public void ApplyFormat(RunFormatPatch patch)
    {
        ArgumentNullException.ThrowIfNull(patch);
        ArgumentNullException.ThrowIfNull(patch.Clear, nameof(patch));

        // Tried on a detached set first, which refuses invalid values before anything changes.
        TextRange.ApplyPatch(new RunProperties(), patch);
        ApplyFormat(properties => TextRange.ApplyPatch(properties, patch));
    }

    private static void PushReversed(Stack<MathNode> pending, IReadOnlyList<MathNode> nodes)
    {
        for (int i = nodes.Count - 1; i >= 0; i--)
        {
            pending.Push(nodes[i]);
        }
    }
}
