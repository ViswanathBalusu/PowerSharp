// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Tags;

namespace PowerSharp.Rendering.Tests.Scene.Testing;

/// <summary>Writes the tree of structure tags of a display list: one line for each element, with its role and attributes, indented by depth.</summary>
internal static class StructureDump
{
    public static string Of(DisplayList list)
    {
        var text = new StringBuilder();
        int depth = 0;
        foreach (Command command in list.Commands.ToArray())
        {
            if (command.Opcode == Opcode.EndTag)
            {
                depth--;
            }
            else if (command.Opcode == Opcode.BeginTag)
            {
                var tag = (StructureTag)list.Resources[command.AsBeginTag().Tag];
                _ = text.Append(' ', 2 * depth++).Append(tag.Role);
                Append(text, "title", tag.Title);
                Append(text, "alt", tag.AlternateText);
                Append(text, "actual", tag.ActualText);
                Append(text, "lang", tag.Language);
                _ = text.Append('\n');
            }
        }

        return text.ToString();
    }

    private static void Append(StringBuilder text, string name, string? value)
    {
        if (value is not null)
        {
            _ = text.Append(' ').Append(name).Append("=\"").Append(value).Append('"');
        }
    }
}
