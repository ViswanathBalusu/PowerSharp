// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formats.Ppt.Actions;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Text;

namespace PowerSharp.Tests.Formats.Ppt.Actions;

/// <summary>Maps one <c>InteractiveInfo</c> container of a document with external hyperlinks, two slides (256 and 257) and the custom show "Short".</summary>
internal sealed class ActionDeck : System.IDisposable
{
    private readonly List<byte[]> _hyperlinks = [];
    private readonly List<byte[]> _extensions = [];
    private readonly CollectingDiagnosticsSink _sink = new();

    internal ActionDeck()
    {
        Slides = [Presentation.Slides.Add(Presentation.Layouts[0]), Presentation.Slides.Add(Presentation.Layouts[0])];
        Show = Presentation.CustomShows.Add("Short", [Slides[1]]);
    }

    internal Presentation Presentation { get; } = Presentation.Create();

    internal Slide[] Slides { get; }

    internal CustomShow Show { get; }

    internal Dictionary<uint, HyperlinkSound> Sounds { get; } = [];

    internal string[] Codes => [.. _sink.Diagnostics.Select(static d => d.Code.Value)];

    internal static byte[] Info(
        int action, uint sound = 0, uint hyperlink = 0, int verb = 0, int jump = 0, int flags = 0, int kind = 0xFF, string? name = null, ushort instance = 0)
    {
        byte[] atom = PptRecords.Atom(0x0FF3, new ByteWriter().U32(sound, hyperlink).U8(action, verb, jump, flags, kind, 0, 0, 0).ToArray());
        return PptRecords.Container(0x0FF2, instance, name is null ? [atom] : [atom, PptRecords.CString(2, name)]);
    }

    internal ActionDeck AddHyperlink(uint id, string? friendlyName, string? target, string? location, string? screenTip = null, uint flags = 0)
    {
        List<byte[]> children = [PptRecords.Atom(0x0FD3, PptRecords.U32(id))];
        Add(children, 0, friendlyName);
        Add(children, 1, target);
        Add(children, 3, location);
        _hyperlinks.Add(PptRecords.Container(0x0FD7, 0, [.. children]));
        if (screenTip is not null || flags != 0)
        {
            children = [PptRecords.Atom(0x0FD3, PptRecords.U32(id))];
            Add(children, 0, screenTip);
            children.Add(PptRecords.Atom(0x1018, PptRecords.U32(flags)));
            _extensions.Add(PptRecords.Container(0x0FE4, 0, [.. children]));
        }

        return this;
    }

    internal Hyperlink? Map(byte[] info)
    {
        byte[] list = PptRecords.Container(0x0409, 0, [PptRecords.Atom(0x040A, PptRecords.U32(9)), .. _hyperlinks]);
        byte[] extension = PptRecords.Container(0x138B, 0, [.. _extensions]);
        var reporter = new DiagnosticsReporter(_sink);
        var reader = new RecordReader(
            new ReadOnlySequence<byte>(PptRecords.Container(PptRecords.DocumentType, 0, list, extension, info)), reporter, "PowerPoint Document");
        RecordEntry[] records = [.. Children(reader)];
        ExternalObjectIndex index = ExternalObjectReader.Read(reader, records[0], reporter);
        var special = new SpecialActionMapper(Presentation.CustomShows);
        var external = new ExHyperlinkMapper(
            reader, index, records[1], id => id is 256 or 257 ? Slides[id - 256] : null, Slides, special);
        return new InteractiveInfoMapper(external, special, id => Sounds.GetValueOrDefault(id), reporter).Map(reader, records[2]);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Presentation.Dispose();
    }

    private static List<RecordEntry> Children(RecordReader reader)
    {
        var records = new List<RecordEntry>();
        foreach (RecordEntry document in reader.Root())
        {
            foreach (RecordEntry child in reader.Children(document))
            {
                records.Add(child);
            }
        }

        return records;
    }

    private static void Add(List<byte[]> children, ushort instance, string? text)
    {
        if (text is not null)
        {
            children.Add(PptRecords.CString(instance, text));
        }
    }
}
