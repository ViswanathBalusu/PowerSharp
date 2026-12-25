// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Slides;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.Formats.Ppt.Timing;

namespace PowerSharp.Formats.Ppt.Masters;

/// <summary>Reads a title master as the title layout of its master (T22.04.02, FR-PPT-066).</summary>
internal static class TitleMasterReader
{
    private const string DefaultName = "Title Slide";

    /// <summary>Reads a title master.</summary>
    /// <param name="context">The load, in which the main masters are known.</param>
    /// <param name="reader">The reader of the container.</param>
    /// <param name="container">The <c>SlideContainer</c>.</param>
    /// <returns>What slides that refer to the title master follow.</returns>
    /// <remarks>A second title master of a master becomes a layout too, but new title slides use the first one.</remarks>
    internal static PptMasterTarget Read(PptLoadContext context, RecordReader reader, in RecordEntry container)
    {
        var atom = SlideAtom.Read(reader, container);
        PptMasterTarget target = context.ResolveMaster(atom.MasterIdRef, container.Offset);
        SlideMaster master = target.Owner.Master;
        var layout = new SlideLayout(context.Presentation)
        {
            LayoutType = SlideLayoutType.Title,
            Name = PageRecords.ReadName(reader, container) ?? DefaultName,
            ShowMasterShapes = atom.FollowsMasterObjects,
        };
        _ = context.Presentation.PageIds.AssignNewId(layout);
        context.Layouts.Attach(master, layout);
        _ = context.Layouts.RegisterTitleLayout(master, layout);

        var sink = new PageShapeSink(
            context, PageKind.Layout, target.Owner.Styles, new TextPageContext(context.SlideHeadersFooters, TextPageContext.AnyNumber, context.Now))
        { Master = master };
        DrawingResult drawing = context.Drawings.Read(reader, container, layout, sink);
        if (!atom.FollowsMasterBackground)
        {
            PageRecords.SetBackground(layout, drawing);
        }

        sink.DropInheritedFrames();
        _ = TransitionReader.Read(reader, container, layout, context.Sounds, context.Reporter);
        TimingSourceSelector.Apply(context, reader, container, layout, drawing.Shapes, sink.Animated);
        PageRecords.PreserveUnknown(context, reader, container, layout);
        return new PptMasterTarget(target.Owner, layout, atom.FollowsMasterScheme ? target.Scheme : PageRecords.ReadScheme(reader, container) ?? target.Scheme);
    }
}
