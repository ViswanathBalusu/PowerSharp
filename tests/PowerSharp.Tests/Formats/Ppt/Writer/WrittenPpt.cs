// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>A record of a written document stream, with its header fields and the records inside.</summary>
internal sealed record WrittenRecord(RecordType Type, int Version, int Instance, byte[] Body)
{
    /// <summary>Gets the records inside a container.</summary>
    internal WrittenRecord[] Children => Version == 0xF ? Parse(Body) : [];

    /// <summary>Gets this record and all records inside it, outer first.</summary>
    internal IEnumerable<WrittenRecord> All => Children.SelectMany(static child => child.All).Prepend(this);

    /// <summary>Gets the types of the records inside.</summary>
    internal RecordType[] ChildTypes => [.. Children.Select(static child => child.Type)];

    /// <summary>Gets the first record inside with a type and, when given, an instance.</summary>
    internal WrittenRecord this[RecordType type, int? instance = null] => Children.First(child => child.Type == type && (instance is null || child.Instance == instance));

    internal bool Has(RecordType type)
    {
        return All.Any(record => record.Type == type);
    }

    /// <summary>Gets the records in the data of the binary tag with a name.</summary>
    internal WrittenRecord[] Tag(string name)
    {
        foreach (WrittenRecord tag in All.Where(static record => record.Type == RecordType.ProgBinaryTag))
        {
            if (System.Text.Encoding.Unicode.GetString(tag[RecordType.CString].Body) == name)
            {
                return Parse(tag[RecordType.BinaryTagDataBlob].Body);
            }
        }

        return [];
    }

    internal uint Number(int offset)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(Body.AsSpan(offset));
    }

    /// <summary>Checks the values of a list.</summary>
    internal static void AreEqual<T>(IEnumerable<T> actual, params T[] expected)
    {
        T[] values = [.. actual];
        CollectionAssert.AreEqual(expected, values, string.Join(' ', values));
    }

    internal static WrittenRecord[] Parse(byte[] data)
    {
        var records = new List<WrittenRecord>();
        for (int at = 0; at < data.Length;)
        {
            ushort head = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at));
            var type = (RecordType)BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at + 2));
            int length = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at + 4));
            records.Add(new WrittenRecord(type, head & 0xF, head >> 4, data.AsSpan(at + 8, length).ToArray()));
            at += 8 + length;
        }

        return [.. records];
    }
}

/// <summary>A presentation that was written with <see cref="PptPresentationWriter"/> and read again with the loader of the library.</summary>
internal sealed class WrittenPpt
{
    private WrittenPpt(byte[] file, byte[] stream, string[] writeCodes)
    {
        File = file;
        Records = WrittenRecord.Parse(stream);
        WriteCodes = writeCodes;
        var sink = new CollectingDiagnosticsSink();
        Presentation = Presentation.Load(file, new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        ReadMessages = [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value + " " + string.Join(",", diagnostic.Arguments.Select(static argument => argument.Value)))];
        ReadCodes = [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
    }

    /// <summary>Gets the bytes of the file.</summary>
    internal byte[] File { get; }

    /// <summary>Gets the records of the document stream.</summary>
    internal WrittenRecord[] Records { get; }

    /// <summary>Gets the codes of the diagnostics of the write.</summary>
    internal string[] WriteCodes { get; }

    /// <summary>Gets the codes of the diagnostics of the read.</summary>
    internal string[] ReadCodes { get; }

    /// <summary>Gets the diagnostics of the read, for the message of a failed test.</summary>
    internal string[] ReadMessages { get; }

    /// <summary>Gets what the reader made of the file.</summary>
    internal Presentation Presentation { get; }

    /// <summary>Gets the document container.</summary>
    internal WrittenRecord Document => Records[0];

    /// <summary>Gets the environment.</summary>
    internal WrittenRecord Environment => Document[RecordType.Environment];

    /// <summary>Gets the main masters and content masters.</summary>
    internal WrittenRecord[] MainMasters => [.. Records.Where(static record => record.Type == RecordType.MainMaster)];

    /// <summary>Gets the slides, title masters and handout masters.</summary>
    internal WrittenRecord[] Slides => [.. Records.Where(static record => record.Type == RecordType.Slide)];

    /// <summary>Gets the notes master and the notes pages.</summary>
    internal WrittenRecord[] Notes => [.. Records.Where(static record => record.Type == RecordType.Notes)];

    /// <summary>Reads the records of the document stream of a file of the corpus.</summary>
    /// <param name="name">The name of the deck.</param>
    /// <returns>The records at the top of the stream.</returns>
    internal static WrittenRecord[] ReadCorpus(string name)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var file = CompoundFile.Open(new MemoryStream(PptCorpus.LoadBytes(name), writable: false), scope);
        using Stream stream = file.Root.GetStream("PowerPoint Document")!.OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return WrittenRecord.Parse(copy.ToArray());
    }

    internal static WrittenPpt Write(Presentation presentation, PptSaveOptions? options = null, PptContentStage? stage = null, PowerSharp.Formats.LayoutServices? services = null)
    {
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        PptPackageParts parts = PptPresentationWriter.Write(presentation, options ?? new PptSaveOptions(), scope, stage, services);
        using var output = new MemoryStream();
        PptPackageWriter.Write(parts, DocumentFormat.Ppt, PptPackageWriter.DefaultRootClassId, output, scope);
        using Stream document = parts.PowerPointDocument.OpenRead();
        using var copy = new MemoryStream();
        document.CopyTo(copy);
        return new WrittenPpt(output.ToArray(), copy.ToArray(), [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)]);
    }
}
