// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Shapes;

/// <summary>What the ID of a <c>cNvPr</c> in raw XML stands for.</summary>
internal enum RawShapeIdRole
{
    /// <summary>The ID of the element itself: the first one of its text.</summary>
    Own,

    /// <summary>The ID of a shape inside the element, such as a member of a group that was kept whole.</summary>
    Nested,

    /// <summary>The ID in a later branch of an <c>mc:AlternateContent</c> inside the element, which may repeat one of the first branch.</summary>
    Branch,

    /// <summary>The ID inside <c>a:graphicData</c>, such as the picture of an OLE object, which is not a shape of the tree.</summary>
    Object,
}

/// <summary>The <c>id</c> of one <c>cNvPr</c> in the text of an element that is kept as raw XML.</summary>
/// <param name="Start">The position of the value in the text.</param>
/// <param name="End">The position behind the value.</param>
/// <param name="Id">The ID.</param>
/// <param name="Name">The name that stands beside it, or the empty text.</param>
/// <param name="Role">What the ID stands for.</param>
internal readonly record struct RawShapeId(int Start, int End, uint Id, string Name, RawShapeIdRole Role);

/// <summary>Finds and replaces the shape IDs in elements that the model keeps as raw XML (T09.07.06, FR-SHP-271, FR-SHP-273).</summary>
internal static class RawShapeIds
{
    private const string CommonProperties = "cNvPr";

    /// <summary>Gets the element of a shape that is kept whole.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The element, or <see langword="null"/> when the shape is modeled.</returns>
    public static PreservedPayload? GetElement(Shape shape)
    {
        return shape switch
        {
            UnknownShape unknown => unknown.Element,
            UnknownContentPart part => part.Element,
            _ => null,
        };
    }

    /// <summary>Tells whether a payload of a tree or group is a group that nests too deep to be read, whose shapes are in the file without being in the model (FR-SHP-302).</summary>
    /// <param name="payload">The payload.</param>
    /// <returns><see langword="true"/> for a <c>p:grpSp</c>.</returns>
    public static bool IsKeptGroup(PreservedPayload payload)
    {
        return payload.Kind == PreservedKind.Element && payload.LocalName == PptxNames.GrpSp && payload.NamespaceUri == PptxNames.PresentationMl;
    }

    /// <summary>Lists the shapes of a tree and its kept groups (<see cref="IsKeptGroup"/>) in document order.</summary>
    /// <param name="tree">The tree.</param>
    /// <returns>For a shape, the shape and its element when it is kept as raw XML; for a kept group, the tree or group that holds it and its element.</returns>
    public static IEnumerable<(ModelNode Holder, Shape? Shape, PreservedPayload? Element)> Enumerate(ShapeTree tree)
    {
        var open = new Stack<(ModelNode Holder, ShapeCollection Shapes, bool HasKept, int Next)>();
        open.Push((tree, tree.Shapes, HasKeptGroup(tree), 0));
        while (open.TryPop(out (ModelNode Holder, ShapeCollection Shapes, bool HasKept, int Next) level))
        {
            if (level.HasKept)
            {
                foreach (PreservedPayload payload in level.Holder.Preserved.GetInGap(level.Next))
                {
                    if (IsKeptGroup(payload))
                    {
                        yield return (level.Holder, null, payload);
                    }
                }
            }

            if (level.Next >= level.Shapes.Count)
            {
                continue;
            }

            Shape shape = level.Shapes[level.Next];
            open.Push(level with { Next = level.Next + 1 });
            yield return (shape, shape, GetElement(shape));
            if (shape is GroupShape group)
            {
                open.Push((group, group.Shapes, HasKeptGroup(group), 0));
            }
        }
    }

    /// <summary>Finds the IDs of a payload.</summary>
    /// <param name="payload">The payload. Its text is well-formed, because it was recorded by an XML reader.</param>
    /// <returns>The IDs, in document order; a <c>cNvPr</c> without a readable ID is left out.</returns>
    public static List<RawShapeId> Find(PreservedPayload payload)
    {
        var found = new List<RawShapeId>();
        if (payload.Text is not { } text || !text.Contains(CommonProperties, StringComparison.Ordinal))
        {
            return found;
        }

        // For each open element: its local name, the branches it had so far, and the role of the IDs inside it.
        var open = new Stack<(string Name, int Branches, RawShapeIdRole Role)>();
        int position = 0;
        while ((position = text.IndexOf('<', position)) >= 0)
        {
            ReadOnlySpan<char> rest = text.AsSpan(position);
            string? terminator = rest.StartsWith("<!--", StringComparison.Ordinal) ? "-->"
                : rest.StartsWith("<![CDATA[", StringComparison.Ordinal) ? "]]>"
                : rest.StartsWith("<?", StringComparison.Ordinal) ? "?>"
                : rest.StartsWith("</", StringComparison.Ordinal) ? ">"
                : null;
            if (terminator is not null)
            {
                if (rest[1] == '/')
                {
                    _ = open.TryPop(out _);
                }

                int end = text.IndexOf(terminator, position, StringComparison.Ordinal);
                if (end < 0)
                {
                    return found;
                }

                position = end + terminator.Length;
                continue;
            }

            int nameStart = position + 1;
            position = SkipName(text, nameStart);
            string name = text[nameStart..position];
            name = name[(name.IndexOf(':', StringComparison.Ordinal) + 1)..];
            RawShapeIdRole role = GetRole(open, name);
            bool isEmpty = ReadAttributes(text, ref position, out (int Start, int End) id, out (int Start, int End) label);
            if (name == CommonProperties
                && id.End > id.Start
                && uint.TryParse(text.AsSpan(id.Start, id.End - id.Start), NumberStyles.None, CultureInfo.InvariantCulture, out uint value))
            {
                RawShapeIdRole own = found.Count == 0 && role == RawShapeIdRole.Nested ? RawShapeIdRole.Own : role;
                found.Add(new RawShapeId(id.Start, id.End, value, WebUtility.HtmlDecode(text[label.Start..label.End]), own));
            }

            if (!isEmpty)
            {
                open.Push((name, 0, role));
            }
        }

        return found;
    }

    /// <summary>Replaces IDs of a payload; a later branch that repeats a replaced ID gets the same new one.</summary>
    /// <param name="payload">The payload.</param>
    /// <param name="ids">What <see cref="Find"/> gave for the payload.</param>
    /// <param name="replacements">The new IDs, by the index in <paramref name="ids"/>.</param>
    /// <returns>The payload with the new IDs, or <paramref name="payload"/> itself when there is nothing to replace.</returns>
    public static PreservedPayload Replace(PreservedPayload payload, List<RawShapeId> ids, Dictionary<int, uint> replacements)
    {
        if (replacements.Count == 0 || payload.Text is not { } text)
        {
            return payload;
        }

        var byId = new Dictionary<uint, uint>();
        var edits = new List<(int Start, int End, string Value)>();
        for (int i = 0; i < ids.Count; i++)
        {
            if (replacements.TryGetValue(i, out uint id))
            {
                byId[ids[i].Id] = id;
            }
            else if (ids[i].Role != RawShapeIdRole.Branch || !byId.TryGetValue(ids[i].Id, out id))
            {
                continue;
            }

            edits.Add((ids[i].Start, ids[i].End, id.ToString(CultureInfo.InvariantCulture)));
        }

        var result = new StringBuilder(text.Length + 16);
        int copied = 0;
        foreach ((int start, int end, string value) in edits)
        {
            _ = result.Append(text, copied, start - copied).Append(value);
            copied = end;
        }

        _ = result.Append(text, copied, text.Length - copied);
        var references = new List<PreservedRelationshipReference>(payload.RelationshipReferences.Count);
        foreach (PreservedRelationshipReference reference in payload.RelationshipReferences)
        {
            int delta = 0;
            foreach ((int start, int end, string value) in edits)
            {
                delta += end <= reference.ValueStart ? value.Length - (end - start) : 0;
            }

            references.Add(reference with { ValueStart = reference.ValueStart + delta });
        }

        return payload.WithText(result.ToString(), references);
    }

    private static bool HasKeptGroup(ModelNode holder)
    {
        return holder.PreservedOrNull is { } content && content.Any(IsKeptGroup);
    }

    // The role of the IDs inside an element that starts now; a branch of an mc:AlternateContent is counted on its parent.
    private static RawShapeIdRole GetRole(Stack<(string Name, int Branches, RawShapeIdRole Role)> open, string name)
    {
        if (!open.TryPop(out (string Name, int Branches, RawShapeIdRole Role) parent))
        {
            return name == "graphicData" ? RawShapeIdRole.Object : RawShapeIdRole.Nested;
        }

        RawShapeIdRole role = parent.Role;
        if (parent.Name == "AlternateContent" && name is "Choice" or "Fallback")
        {
            role = parent.Branches++ > 0 && role == RawShapeIdRole.Nested ? RawShapeIdRole.Branch : role;
        }

        open.Push(parent);
        return name == "graphicData" ? RawShapeIdRole.Object : role;
    }

    // Reads the attributes of a start tag to behind its end; true for an empty element.
    private static bool ReadAttributes(string text, ref int position, out (int Start, int End) id, out (int Start, int End) name)
    {
        id = default;
        name = default;
        bool isEmpty = false;
        while (position < text.Length && text[position] != '>')
        {
            if (text[position] == '/' || char.IsWhiteSpace(text[position]))
            {
                isEmpty = text[position] == '/';
                position++;
                continue;
            }

            int nameStart = position;
            position = SkipName(text, position);
            ReadOnlySpan<char> attribute = text.AsSpan(nameStart, position - nameStart);
            int open = text.AsSpan(position).IndexOfAny('"', '\'');
            int close = open < 0 ? -1 : text.IndexOf(text[position + open], position + open + 1);
            if (close < 0)
            {
                position = text.Length;
                return isEmpty;
            }

            if (attribute.SequenceEqual("id"))
            {
                id = (position + open + 1, close);
            }
            else if (attribute.SequenceEqual("name"))
            {
                name = (position + open + 1, close);
            }

            position = close + 1;
        }

        return isEmpty;
    }

    private static int SkipName(string text, int position)
    {
        while (position < text.Length && text[position] is not ('>' or '/' or '=') && !char.IsWhiteSpace(text[position]))
        {
            position++;
        }

        return position;
    }
}