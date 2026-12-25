// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.SmartArt;

namespace PowerSharp.RichText;

/// <summary>The node text of a diagram in pre-order of the node tree (spec 18 FR-SMA-240).</summary>
internal static class SmartArtTextScope
{
    /// <summary>Returns the nodes in pre-order.</summary>
    /// <param name="diagram">The diagram.</param>
    /// <param name="includeHidden">Whether nodes that the layout does not show are among them.</param>
    internal static IEnumerable<SmartArtNode> Nodes(SmartArtDiagram diagram, bool includeHidden)
    {
        foreach (SmartArtNode node in diagram.GetAllNodes())
        {
            if (includeHidden || !node.IsHidden)
            {
                yield return node;
            }
        }
    }

    /// <summary>Returns the text of a node, its paragraphs separated by line feeds, without creating a body for a node that has none.</summary>
    /// <param name="node">The node.</param>
    internal static string TextOf(SmartArtNode node)
    {
        return node.Point.TextBody is { } body ? AgentText.GetText(body) : string.Empty;
    }

    /// <summary>Returns one line per node, indented by two spaces for each level below the first.</summary>
    /// <param name="diagram">The diagram.</param>
    /// <param name="includeHidden">Whether nodes that the layout does not show have lines.</param>
    internal static string GetText(SmartArtDiagram diagram, bool includeHidden = false)
    {
        var builder = new StringBuilder();
        foreach (SmartArtNode node in Nodes(diagram, includeHidden))
        {
            if (builder.Length > 0)
            {
                _ = builder.Append('\n');
            }

            _ = builder.Append(' ', 2 * System.Math.Max(0, node.Level - 1));
            foreach (char c in TextOf(node))
            {
                // A node is one line: breaks and paragraph ends within it become spaces.
                _ = builder.Append(c is '\n' or '\r' or '\v' or '\u2028' or '\u2029' ? ' ' : c);
            }
        }

        return builder.ToString();
    }
}
