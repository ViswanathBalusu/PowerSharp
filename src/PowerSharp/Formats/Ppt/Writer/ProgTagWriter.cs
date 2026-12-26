// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>Writes programmable tags, the containers that hold the string tags of a page or shape and the records of later versions, and the strings of other containers (FR-PPT-335).</summary>
internal static class ProgTagWriter
{
    /// <summary>The name of the tag for the records of PowerPoint 2000.</summary>
    internal const string Tag9 = "___PPT9";

    /// <summary>The name of the tag for the records of PowerPoint 2002.</summary>
    internal const string Tag10 = "___PPT10";

    /// <summary>The name of the tag for the records of PowerPoint 2003.</summary>
    internal const string Tag11 = "___PPT11";

    /// <summary>The name of the tag for the records of PowerPoint 2007.</summary>
    internal const string Tag12 = "___PPT12";

    /// <summary>Opens a <c>ProgBinaryTag</c> and its data.</summary>
    /// <param name="writer">The writer, in a <c>ProgTags</c> container.</param>
    /// <param name="name">The name.</param>
    internal static void BeginBinary(RecordWriter writer, string name)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.BeginContainer((ushort)RecordType.ProgBinaryTag);
        WriteString(writer, 0, name);
        writer.BeginBlob((ushort)RecordType.BinaryTagDataBlob);
    }

    /// <summary>Closes the data and the tag that <see cref="BeginBinary"/> opened.</summary>
    /// <param name="writer">The writer.</param>
    internal static void EndBinary(RecordWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.EndContainer();
        writer.EndContainer();
    }

    /// <summary>Writes a <c>ProgBinaryTag</c> with records that are written already, or nothing without records.</summary>
    /// <param name="writer">The writer, in a <c>ProgTags</c> container.</param>
    /// <param name="name">The name.</param>
    /// <param name="records">The records.</param>
    internal static void WriteBinary(RecordWriter writer, string name, ReadOnlySpan<byte> records)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (records.IsEmpty)
        {
            return;
        }

        writer.BeginContainer((ushort)RecordType.ProgBinaryTag);
        WriteString(writer, 0, name);
        writer.WriteAtom((ushort)RecordType.BinaryTagDataBlob, records);
        writer.EndContainer();
    }

    /// <summary>Writes a <c>ProgStringTag</c> for each string tag, in the order of the model.</summary>
    /// <param name="writer">The writer, in a <c>ProgTags</c> container.</param>
    /// <param name="tags">The tags.</param>
    internal static void WriteStrings(RecordWriter writer, TagCollection tags)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(tags);
        foreach (Tag tag in tags)
        {
            WriteString(writer, tag.Name, tag.Value);
        }
    }

    /// <summary>Writes a <c>ProgStringTag</c>.</summary>
    /// <param name="writer">The writer, in a <c>ProgTags</c> container.</param>
    /// <param name="name">The name.</param>
    /// <param name="value">The value.</param>
    internal static void WriteString(RecordWriter writer, string name, string value)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.BeginContainer((ushort)RecordType.ProgStringTag);
        WriteString(writer, 0, name);
        WriteString(writer, 1, value);
        writer.EndContainer();
    }

    /// <summary>Writes a <c>CString</c>.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="instance">What the string is in its container.</param>
    /// <param name="text">The text.</param>
    internal static void WriteString(RecordWriter writer, ushort instance, string text)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(text);
        writer.WriteAtom((ushort)RecordType.CString, Encoding.Unicode.GetBytes(text), instance: instance);
    }

    /// <summary>Writes records into a buffer, so that the caller can leave a tag out that would be empty.</summary>
    /// <param name="reporter">The reporter of the save.</param>
    /// <param name="write">Writes the records.</param>
    /// <returns>The bytes of the records.</returns>
    internal static byte[] Capture(DiagnosticsReporter reporter, Action<RecordWriter> write)
    {
        ArgumentNullException.ThrowIfNull(write);
        using var content = new MemoryStream();
        write(new RecordWriter(content, reporter));
        return content.ToArray();
    }
}
