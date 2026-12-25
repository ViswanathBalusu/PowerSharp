// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Masters;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.RoundTrip;
using PowerSharp.Formats.Ppt.Text;

namespace PowerSharp.Formats.Ppt.Slides;

/// <summary>Reads the handout master (T22.05.03, FR-PPT-073).</summary>
internal static class HandoutReader
{
    /// <summary>Reads the handout master.</summary>
    /// <param name="context">The load, in which the main masters are known.</param>
    /// <param name="reader">The reader of the container.</param>
    /// <param name="container">The <c>HandoutContainer</c>.</param>
    /// <param name="master">The handout master, which has no content yet.</param>
    internal static void Read(PptLoadContext context, RecordReader reader, in RecordEntry container, HandoutMaster master)
    {
        master.Name = PageRecords.ReadName(reader, container);
        MainMasterReader.ApplyTheme(
            context, RoundTripRecordSet.Read(reader, container), master, PageRecords.ReadScheme(reader, container) ?? context.FirstMaster?.Scheme, context.FirstMaster?.Master, null);
        var sink = new PageShapeSink(
            context,
            PageKind.HandoutMaster,
            context.FirstMaster?.Styles ?? context.Defaults.Styles,
            new TextPageContext(context.NotesHeadersFooters, TextPageContext.AnyNumber, context.Now))
        { Master = context.FirstMaster?.Master };
        DrawingResult drawing = context.Drawings.Read(reader, container, master, sink);
        PageRecords.SetBackground(master, drawing);
        PageRecords.PreserveUnknown(context, reader, container, master);
    }
}
