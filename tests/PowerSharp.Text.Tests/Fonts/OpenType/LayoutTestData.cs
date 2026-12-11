// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts.OpenType.Layout;

namespace PowerSharp.Text.Tests.Fonts.OpenType;

/// <summary>
/// Writes OpenType layout structures byte by byte, with placeholders for offsets that are patched once the target is written, so that
/// tests build exactly the tables they need and can break any field.
/// </summary>
internal sealed class TableWriter
{
    private readonly List<byte> _bytes = [];

    /// <summary>Gets the position of the next byte.</summary>
    public int Position => _bytes.Count;

    /// <summary>Writes <c>uint16</c> values.</summary>
    public TableWriter U16(params int[] values)
    {
        foreach (int value in values)
        {
            _bytes.Add((byte)(value >> 8));
            _bytes.Add((byte)value);
        }

        return this;
    }

    /// <summary>Writes a <c>uint32</c>.</summary>
    public TableWriter U32(uint value)
    {
        U16((int)(value >> 16), (int)(value & 0xFFFF));
        return this;
    }

    /// <summary>Writes a tag.</summary>
    public TableWriter Tag(string tag)
    {
        return U32(SfntTestFonts.Tag(tag));
    }

    /// <summary>Writes raw bytes.</summary>
    public TableWriter Bytes(params byte[] bytes)
    {
        _bytes.AddRange(bytes);
        return this;
    }

    /// <summary>Writes a zero <c>Offset16</c> and returns its position.</summary>
    public int Offset16()
    {
        int at = Position;
        U16(0);
        return at;
    }

    /// <summary>Writes a zero <c>Offset32</c> and returns its position.</summary>
    public int Offset32()
    {
        int at = Position;
        U32(0);
        return at;
    }

    /// <summary>Patches an <c>Offset16</c> at <paramref name="at"/> to point from <paramref name="from"/> to the current position.</summary>
    public void Here16(int at, int from)
    {
        Set16(at, Position - from);
    }

    /// <summary>Patches an <c>Offset32</c> at <paramref name="at"/> to point from <paramref name="from"/> to the current position.</summary>
    public void Here32(int at, int from)
    {
        Set32(at, (uint)(Position - from));
    }

    /// <summary>Sets a <c>uint16</c> at a position.</summary>
    public void Set16(int at, int value)
    {
        _bytes[at] = (byte)(value >> 8);
        _bytes[at + 1] = (byte)value;
    }

    /// <summary>Sets a <c>uint32</c> at a position.</summary>
    public void Set32(int at, uint value)
    {
        Set16(at, (int)(value >> 16));
        Set16(at + 2, (int)(value & 0xFFFF));
    }

    /// <summary>Writes a coverage table of format 1 and returns its position.</summary>
    public int Coverage1(params int[] glyphs)
    {
        int at = Position;
        U16(1, glyphs.Length).U16(glyphs);
        return at;
    }

    /// <summary>Writes a coverage table of format 2 from (start, end, start index) ranges and returns its position.</summary>
    public int Coverage2(params (int Start, int End, int Index)[] ranges)
    {
        int at = Position;
        U16(2, ranges.Length);
        foreach ((int start, int end, int index) in ranges)
        {
            U16(start, end, index);
        }

        return at;
    }

    /// <summary>Writes a class definition of format 1 and returns its position.</summary>
    public int ClassDef1(int startGlyph, params int[] classes)
    {
        int at = Position;
        U16(1, startGlyph, classes.Length).U16(classes);
        return at;
    }

    /// <summary>Writes a class definition of format 2 from (start, end, class) ranges and returns its position.</summary>
    public int ClassDef2(params (int Start, int End, int Class)[] ranges)
    {
        int at = Position;
        U16(2, ranges.Length);
        foreach ((int start, int end, int value) in ranges)
        {
            U16(start, end, value);
        }

        return at;
    }

    /// <summary>Gets the bytes.</summary>
    public byte[] ToArray()
    {
        return [.. _bytes];
    }
}

/// <summary>Contexts, reporters and small tables for the layout table tests.</summary>
internal static class LayoutTestData
{
    /// <summary>A context over bytes with a collecting reporter.</summary>
    public static (LayoutContext Context, CollectingDiagnosticsSink Sink) Context(byte[] data, string structure = "TEST")
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        return (new LayoutContext(data, reporter, "font.ttf", 1000, structure), sink);
    }

    /// <summary>The PS1202 diagnostics of a sink.</summary>
    public static IReadOnlyList<Diagnostic> Faults(CollectingDiagnosticsSink sink)
    {
        return SfntTestFonts.Of(sink, "PS1202");
    }

    /// <summary>The fault text of a PS1202 diagnostic.</summary>
    public static string Fault(Diagnostic diagnostic)
    {
        return diagnostic.Arguments.Single(static pair => pair.Key == "fault").Value;
    }

    /// <summary>The record paths and fault texts of the PS1202 diagnostics of a sink, one per line, for assertion messages.</summary>
    public static string Describe(CollectingDiagnosticsSink sink)
    {
        return string.Join(Environment.NewLine, Faults(sink).Select(static d => d.Location?.RecordPath + ": " + Fault(d)));
    }

    /// <summary>Reads a big-endian <c>uint16</c> of a byte array.</summary>
    public static int U16(byte[] data, int position)
    {
        return BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(position));
    }

    /// <summary>
    /// Writes a GSUB or GPOS table: a header (version 1.0, or 1.1 when <paramref name="variations"/> is given), a script list with
    /// <c>DFLT</c> (default language: all features) and <c>latn</c> (language <c>TRK </c>: feature 0 required, all features),
    /// a feature list with one feature per entry of <paramref name="features"/>, the lookup list, and the lookups written by
    /// <paramref name="lookups"/>; each writer gets the writer and the position of its lookup table and writes the lookup.
    /// </summary>
    public static byte[] LayoutTable(
        IReadOnlyList<(string Tag, int[] Lookups)> features,
        IReadOnlyList<Action<TableWriter, int>> lookups,
        Action<TableWriter, int>? variations = null)
    {
        var w = new TableWriter();
        w.U16(1, variations is null ? 0 : 1);
        int scriptListField = w.Offset16();
        int featureListField = w.Offset16();
        int lookupListField = w.Offset16();
        int variationsField = variations is null ? -1 : w.Offset32();

        // Script list.
        w.Here16(scriptListField, 0);
        int scriptList = w.Position;
        w.U16(2);
        w.Tag("DFLT");
        int dfltField = w.Offset16();
        w.Tag("latn");
        int latnField = w.Offset16();

        w.Here16(dfltField, scriptList);
        int dflt = w.Position;
        int dfltDefault = w.Offset16();
        w.U16(0);
        w.Here16(dfltDefault, dflt);
        w.U16(0, 0xFFFF, features.Count);
        w.U16([.. Enumerable.Range(0, features.Count)]);

        w.Here16(latnField, scriptList);
        int latn = w.Position;
        w.U16(0, 1);
        w.Tag("TRK ");
        int trkField = w.Offset16();
        w.Here16(trkField, latn);
        w.U16(0, 0, features.Count);
        w.U16([.. Enumerable.Range(0, features.Count)]);

        // Feature list.
        w.Here16(featureListField, 0);
        int featureList = w.Position;
        w.U16(features.Count);
        var featureFields = new List<int>();
        foreach ((string tag, int[] _) in features)
        {
            w.Tag(tag);
            featureFields.Add(w.Offset16());
        }

        for (int i = 0; i < features.Count; i++)
        {
            w.Here16(featureFields[i], featureList);
            w.U16(0, features[i].Lookups.Length);
            w.U16(features[i].Lookups);
        }

        // Lookup list.
        w.Here16(lookupListField, 0);
        int lookupList = w.Position;
        w.U16(lookups.Count);
        var lookupFields = new List<int>();
        for (int i = 0; i < lookups.Count; i++)
        {
            lookupFields.Add(w.Offset16());
        }

        for (int i = 0; i < lookups.Count; i++)
        {
            w.Here16(lookupFields[i], lookupList);
            lookups[i](w, w.Position);
        }

        if (variations is not null)
        {
            w.Here32(variationsField, 0);
            variations(w, w.Position);
        }

        return w.ToArray();
    }

    /// <summary>
    /// Writes a lookup table with one subtable per entry of <paramref name="subtables"/>; each writer gets the writer and writes its
    /// subtable at the current position.
    /// </summary>
    public static Action<TableWriter, int> Lookup(int type, int flags, params Action<TableWriter>[] subtables)
    {
        return Lookup(type, flags, -1, subtables);
    }

    /// <summary>Writes a lookup table with a mark filtering set; see <see cref="Lookup(int, int, Action{TableWriter}[])"/>.</summary>
    public static Action<TableWriter, int> Lookup(int type, int flags, int markFilteringSet, params Action<TableWriter>[] subtables)
    {
        return (w, lookup) =>
        {
            w.U16(type, flags, subtables.Length);
            var fields = new List<int>();
            foreach (Action<TableWriter> _ in subtables)
            {
                fields.Add(w.Offset16());
            }

            if (markFilteringSet >= 0)
            {
                w.U16(markFilteringSet);
            }

            for (int i = 0; i < subtables.Length; i++)
            {
                w.Here16(fields[i], lookup);
                subtables[i](w);
            }
        };
    }

    /// <summary>Writes an extension subtable (format 1) whose target is written right after it by <paramref name="target"/>.</summary>
    public static Action<TableWriter> Extension(int extensionType, Action<TableWriter> target)
    {
        return w =>
        {
            int extension = w.Position;
            w.U16(1, extensionType);
            int field = w.Offset32();
            w.Here32(field, extension);
            target(w);
        };
    }
}
