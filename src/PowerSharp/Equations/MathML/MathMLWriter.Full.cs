// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;

namespace PowerSharp.Equations;

/// <content>The parts of the full profile and the annotation (chapter 19 section 6.5.1, FR-MTH-141, FR-MTH-142, T19.09.03).</content>
internal sealed partial class MathMLWriter
{
    private const string LatexEncoding = "application/x-tex";

    private bool Full => _options.Profile == MathMLProfile.Full;

    // <semantics><mrow>content</mrow><annotation encoding="application/x-tex">LaTeX</annotation></semantics>
    private void BeginSemantics()
    {
        if (_options.IncludeLatexAnnotation)
        {
            BeginElement("semantics");
            BeginElement("mrow");
        }
    }

    private void EndSemantics(MathContent content)
    {
        if (!_options.IncludeLatexAnnotation)
        {
            return;
        }

        _xml.WriteEndElement();
        BeginElement("annotation", "encoding", LatexEncoding);
        _xml.WriteString(Clean(LatexWriter.Write(content)));
        _xml.WriteEndElement();
        _xml.WriteEndElement();
    }

    // The notation of menclose for a border box; empty when it shows neither a side nor a strike.
    private static string Notation(MathBorderBox box)
    {
        var parts = new List<string>(8);
        if (!box.EffectiveHideTop && !box.EffectiveHideBottom && !box.EffectiveHideLeft && !box.EffectiveHideRight)
        {
            parts.Add("box");
        }
        else
        {
            Add(parts, !box.EffectiveHideTop, "top");
            Add(parts, !box.EffectiveHideBottom, "bottom");
            Add(parts, !box.EffectiveHideLeft, "left");
            Add(parts, !box.EffectiveHideRight, "right");
        }

        Add(parts, box.EffectiveStrikeHorizontal, "horizontalstrike");
        Add(parts, box.EffectiveStrikeVertical, "verticalstrike");
        Add(parts, box.EffectiveStrikeBottomLeftToTopRight, "updiagonalstrike");
        Add(parts, box.EffectiveStrikeTopLeftToBottomRight, "downdiagonalstrike");
        return string.Join(" ", parts);

        static void Add(List<string> parts, bool condition, string name)
        {
            if (condition)
            {
                parts.Add(name);
            }
        }
    }

    // columnalign of a matrix whose columns are not all centred; null otherwise.
    private static string? ColumnAlign(MathMatrix matrix)
    {
        string[] values = new string[matrix.ColumnCount];
        bool centred = true;
        for (int column = 0; column < values.Length; column++)
        {
            values[column] = matrix.GetColumnAlignment(column) switch
            {
                MathHorizontalAlignment.Left => "left",
                MathHorizontalAlignment.Right => "right",
                _ => "center",
            };
            centred &= values[column] == "center";
        }

        return centred ? null : string.Join(" ", values);
    }

    // One cell for each row, with a maligngroup where each alignment group starts.
    private void ExpandAlignedEquationArray(MathEquationArray array, int columns)
    {
        BeginElement("mtable");
        foreach (MathArgument row in array.Rows)
        {
            IReadOnlyList<MathNode> nodes = row.Nodes;
            Start("mtr");
            Start("mtd");
            if (columns == 1)
            {
                Nodes(nodes, 0, nodes.Count);
            }
            else
            {
                int from = 0;
                for (int i = 0; i <= nodes.Count; i++)
                {
                    if (i == nodes.Count || IsAlignmentPoint(nodes[i]))
                    {
                        Empty("maligngroup");
                        Nodes(nodes, from, i);
                        from = i;
                    }
                }
            }

            End();
            End();
        }

        End();
    }
}
