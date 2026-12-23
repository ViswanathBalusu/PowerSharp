// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml;
using PowerSharp.Formats.Pptx.Preservation;

namespace PowerSharp.Formats.Pptx.Parts;

/// <summary>
/// Keeps the unknown attributes and children of an element that the model holds as a value and not as a node, such as <c>a:normAutofit</c>, <c>a:gd</c> or <c>p:scale</c>, on the node that owns the value
/// (FR-PPTX-100, FR-PPTX-101, SR-TXT-163, SR-TXT-164), and writes them back into that element.
/// </summary>
/// <remarks>
/// <para>
/// A payload carries the path from the element of the node to the element that held it (<see cref="PreservedPayload.Element"/>): the local names with <c>/</c> between them, and in brackets what tells one
/// repeated element from another, such as the name of a guide (<see cref="Key"/>). An attribute is at the <see cref="PreservedAnchor.Attributes"/> anchor of the node, so the writer of the element of the node
/// calls <see cref="WriteOwnAttributes"/>, which leaves it out; a child is at <see cref="PreservedAnchor.PartLevel"/>, which no writer of a gap writes.
/// </para>
/// <para>The writer asks for the content of an element when it writes that element. Content of an element that the model no longer has is not written.</para>
/// </remarks>
internal static class ValueElementContent
{
    /// <summary>Makes the last step of a path for a repeated element.</summary>
    /// <param name="element">The path of the element without what tells it from the others.</param>
    /// <param name="key">What tells it from the others.</param>
    /// <param name="seen">The number of elements seen so far for each path; the second element of one key gets a path of its own.</param>
    /// <returns>The path.</returns>
    public static string Key(string element, string key, Dictionary<string, int> seen)
    {
        string path = element + "[" + key + "]";
        int count = seen.TryGetValue(path, out int before) ? before + 1 : 1;
        seen[path] = count;
        return count == 1 ? path : string.Create(CultureInfo.InvariantCulture, $"{path}#{count}");
    }

    /// <summary>Keeps the attributes of the element the reader is on that the mapper does not read.</summary>
    /// <param name="recorder">The recorder of the part, whose current target is the node, or <see langword="null"/> to drop them.</param>
    /// <param name="path">The path of the element.</param>
    /// <param name="known">The names of the attributes that the mapper reads; they are in no namespace unless they have the prefix <c>r:</c>.</param>
    public static void ReadAttributes(PreservedXmlRecorder? recorder, string path, params string[] known)
    {
        if (recorder is null)
        {
            return;
        }

        if (RecordUnknown(recorder, (namespaceUri, localName) => namespaceUri.Length == 0
            ? Array.IndexOf(known, localName) >= 0
            : string.Equals(namespaceUri, PptxNames.Relationships, StringComparison.Ordinal) && Array.IndexOf(known, "r:" + localName) >= 0) is { } added)
        {
            Move(recorder, added, path);
        }
    }

    /// <summary>
    /// Keeps the unknown attributes of an element of a long list: as <see cref="ReadAttributes(PreservedXmlRecorder?, string, string[])"/>, but the path is made only when there is one.
    /// </summary>
    /// <param name="recorder">The recorder; <see langword="null"/> keeps nothing.</param>
    /// <param name="path">Makes the path of the element from its index.</param>
    /// <param name="index">The index.</param>
    /// <param name="isKnown">Tells for a namespace and a local name whether the attribute is known.</param>
    public static void ReadAttributes(PreservedXmlRecorder? recorder, Func<int, string> path, int index, Func<string, string, bool> isKnown)
    {
        if (recorder is not null && RecordUnknown(recorder, isKnown) is { } added)
        {
            Move(recorder, added, path(index));
        }
    }

    // Records the unknown attributes on the current node and takes them off it again; null when there is none.
    private static List<PreservedPayload>? RecordUnknown(PreservedXmlRecorder recorder, Func<string, string, bool> isKnown)
    {
        // What markup compatibility took from this element is held until now and arrives with the unknown attributes.
        ModelNode node = recorder.Target;
        int before = node.PreservedOrNull?.Count ?? 0;
        _ = recorder.RecordUnknownAttributes(isKnown);
        if (node.PreservedOrNull is not { } content || content.Count == before)
        {
            return null;
        }

        var added = new List<PreservedPayload>();
        while (content.Count > before)
        {
            added.Add(content[before]);
            content.RemoveAt(before);
        }

        return added;
    }

    private static void Move(PreservedXmlRecorder recorder, List<PreservedPayload> added, string path)
    {
        PreservedContent content = recorder.Target.Preserved;
        foreach (PreservedPayload payload in added)
        {
            content.Add(payload.InElement(path, 0));
        }
    }

    /// <summary>Keeps the child element the reader is on, which the mapper does not read. The reader ends on the end of the child.</summary>
    /// <param name="recorder">The recorder of the part, whose current target is the node, or <see langword="null"/> to drop it.</param>
    /// <param name="path">The path of the element that holds the child.</param>
    /// <param name="position">The number of children of that element in front of it that the mapper read.</param>
    public static void ReadChild(PreservedXmlRecorder? recorder, string path, int position)
    {
        if (recorder is null)
        {
            return;
        }

        PreservedPayload payload = recorder.RecordElement(PreservedAnchor.PartLevel);
        PreservedContent content = recorder.Target.Preserved;
        if (ReferenceEquals(content[content.Count - 1], payload))
        {
            content.RemoveAt(content.Count - 1);
        }
        else
        {
            _ = content.Remove(payload);
        }

        content.Add(payload.InElement(path, position));
    }

    /// <summary>Keeps the unknown attributes and every child of the element the reader is on, of which the mapper reads no child. The reader ends on the end of the element.</summary>
    /// <param name="recorder">The recorder of the part, whose current target is the node, or <see langword="null"/> to drop them.</param>
    /// <param name="reader">The reader, on the start tag of the element.</param>
    /// <param name="path">The path of the element.</param>
    /// <param name="known">The names of the attributes that the mapper reads.</param>
    public static void ReadLeaf(PreservedXmlRecorder? recorder, PptxPartReader reader, string path, params string[] known)
    {
        if (recorder is null)
        {
            return;
        }

        ReadAttributes(recorder, path, known);
        _ = reader.MoveToElement();
        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
        while (reader.Read() && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth))
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                ReadChild(recorder, path, 0);
            }
        }
    }

    /// <summary>Writes the preserved attributes of the element of a node itself, without those of the elements inside it.</summary>
    /// <param name="writer">The part writer, in the start tag of the element.</param>
    /// <param name="emitter">The emitter of the part, or <see langword="null"/> to write nothing.</param>
    /// <param name="node">The node.</param>
    public static void WriteOwnAttributes(PptxXmlWriter writer, PreservedXmlEmitter? emitter, ModelNode node)
    {
        if (emitter is not null && node.HasPreserved)
        {
            _ = emitter.WriteAttributes(writer.Writer, node, static payload => payload.Element is null);
        }
    }

    /// <summary>Writes the attributes that were kept for an element.</summary>
    /// <param name="writer">The part writer, in the start tag of the element.</param>
    /// <param name="emitter">The emitter of the part, or <see langword="null"/> to write nothing.</param>
    /// <param name="node">The node that owns the element.</param>
    /// <param name="path">The path of the element.</param>
    public static void WriteAttributes(PptxXmlWriter writer, PreservedXmlEmitter? emitter, ModelNode node, string path)
    {
        if (emitter is not null && node.HasPreserved)
        {
            _ = emitter.WriteAttributes(writer.Writer, node, payload => string.Equals(payload.Element?.Path, path, StringComparison.Ordinal));
        }
    }

    /// <summary>Writes the children that were kept for an element at one position.</summary>
    /// <param name="writer">The part writer, in the content of the element.</param>
    /// <param name="emitter">The emitter of the part, or <see langword="null"/> to write nothing.</param>
    /// <param name="node">The node that owns the element.</param>
    /// <param name="path">The path of the element.</param>
    /// <param name="position">The number of children that the mapper has written into the element.</param>
    /// <param name="isLast"><see langword="true"/> behind the last child of the mapper, to write those of the later positions too.</param>
    public static void WriteChildren(PptxXmlWriter writer, PreservedXmlEmitter? emitter, ModelNode node, string path, int position, bool isLast = false)
    {
        if (emitter is null || node.PreservedOrNull is not { } content)
        {
            return;
        }

        foreach (PreservedPayload payload in content)
        {
            if (payload.Kind != PreservedKind.Attribute && payload.Element is { } element && string.Equals(element.Path, path, StringComparison.Ordinal)
                && (element.Position == position || (isLast && element.Position > position)))
            {
                _ = emitter.WritePayload(writer.Writer, payload);
            }
        }
    }

    /// <summary>Writes the attributes and the children that were kept for an element of which the mapper writes no child.</summary>
    /// <param name="writer">The part writer, in the start tag of the element.</param>
    /// <param name="emitter">The emitter of the part, or <see langword="null"/> to write nothing.</param>
    /// <param name="node">The node that owns the element.</param>
    /// <param name="path">The path of the element.</param>
    public static void WriteLeaf(PptxXmlWriter writer, PreservedXmlEmitter? emitter, ModelNode node, string path)
    {
        WriteAttributes(writer, emitter, node, path);
        WriteChildren(writer, emitter, node, path, 0, isLast: true);
    }
}
