// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Tags;
using PowerSharp.Graphics.Text;

namespace PowerSharp.Rendering.Tests.Scene.Testing;

/// <summary>
/// Writes the tree of structure tags of a display list: one line for each element, with its role and attributes, and for each artifact, indented by depth.
/// </summary>
internal static class StructureDump
{
    /// <summary>Writes the tree.</summary>
    /// <param name="list">The display list.</param>
    /// <param name="text">Whether the text of the glyph runs follows its element on the same line.</param>
    /// <param name="attributes">Whether the attributes of lists and cells are written.</param>
    public static string Of(DisplayList list, bool text = false, bool attributes = false)
    {
        var result = new StringBuilder();
        int depth = 0;
        foreach (Command command in list.Commands.ToArray())
        {
            switch (command.Opcode)
            {
                case Opcode.EndTag or Opcode.EndArtifact:
                    depth--;
                    break;
                case Opcode.BeginTag:
                    var tag = (StructureTag)list.Resources[command.AsBeginTag().Tag];
                    _ = result.Append(' ', 2 * depth++).Append(tag.Role);
                    Append(result, "title", tag.Title);
                    Append(result, "alt", tag.AlternateText);
                    Append(result, "actual", tag.ActualText);
                    Append(result, "lang", tag.Language);
                    foreach (AssociatedContent content in tag.AssociatedContent.ToArray())
                    {
                        // MathML is long; its hash tells whether two builds or two versions differ.
                        Append(result, content.MediaType, "sha256:" + Convert.ToHexStringLower(SHA256.HashData(content.Bytes.Span)));
                    }

                    if (attributes)
                    {
                        Append(result, "scope", tag.HeaderScope?.ToString());
                        Append(result, "rows", tag.RowSpan?.ToString(CultureInfo.InvariantCulture));
                        Append(result, "columns", tag.ColumnSpan?.ToString(CultureInfo.InvariantCulture));
                        Append(result, "numbering", tag.ListNumbering?.ToString());
                    }

                    _ = result.Append('\n');
                    break;
                case Opcode.BeginArtifact:
                    _ = result.Append(' ', 2 * depth++).Append("Artifact ").Append(command.AsBeginArtifact().Kind).Append('\n');
                    break;
                case Opcode.DrawGlyphRun when text:
                    result.Length--;
                    _ = result.Append(" [").Append(((GlyphRun)list.Resources.GlyphRuns[command.AsDrawGlyphRun(list.Payloads).GlyphRun]).SourceText).Append("]\n");
                    break;
                default:
                    break;
            }
        }

        return result.ToString();
    }

    private static void Append(StringBuilder text, string name, string? value)
    {
        if (value is not null)
        {
            _ = text.Append(' ').Append(name).Append("=\"").Append(value.ReplaceLineEndings("\\n")).Append('"');
        }
    }
}
