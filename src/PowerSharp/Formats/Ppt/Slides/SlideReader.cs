// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Globalization;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Masters;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.RoundTrip;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.Formats.Ppt.Timing;

namespace PowerSharp.Formats.Ppt.Slides;

/// <summary>Reads a <c>SlideContainer</c> (T22.05.01, FR-PPT-060 to FR-PPT-063, FR-PPT-075).</summary>
internal static class SlideReader
{
    private const int ShowInfoLength = 12;
    private const uint HiddenFlag = 1u << 18;

    /// <summary>Reads a slide.</summary>
    /// <param name="context">The load, in which the masters are known.</param>
    /// <param name="reader">The reader of the container.</param>
    /// <param name="container">The container.</param>
    /// <param name="entry">The entry of the slide list.</param>
    /// <param name="slide">The slide, which is in the presentation and has no content yet.</param>
    internal static void Read(PptLoadContext context, RecordReader reader, in RecordEntry container, SlideListEntry entry, Slide slide)
    {
        var atom = SlideAtom.Read(reader, container);
        PptMasterTarget target = context.ResolveMaster(atom.MasterIdRef, container.Offset);
        var records = RoundTripRecordSet.Read(reader, container);
        if (context.RoundTrip is { } payloads)
        {
            if (records.ReadContentMasterId() is { } named && context.FindRoundTripLayout(named.MasterId, named.Instance) is { } own)
            {
                target = target with { TitleLayout = own };
            }

            slide.ThemeOverride = RoundTripThemeReader.ReadOverride(payloads, records, context.Presentation);
            slide.ColorMapOverride = RoundTripThemeReader.ReadColorMapOverride(payloads, records);
        }

        slide.Layout = SelectLayout(context, reader, container, atom, target, slide);
        slide.ShowMasterShapes = atom.FollowsMasterObjects;
        slide.Name = PageRecords.ReadName(reader, container);

        // The flags of a SlideShowSlideInfoAtom are at offset 10; the third one hides the slide.
        slide.Hidden = DocumentReports.TryFindAtom(
            reader, container, (ushort)RecordType.SlideShowSlideInfoAtom, ShowInfoLength, out _, out ReadOnlySequence<byte> show)
            && (DocumentReports.ReadUInt32(show, 8) & HiddenFlag) != 0;

        HeadersFooters settings = HeadersFooters.Find(reader, container, 0) ?? context.SlideHeadersFooters;
        var page = new TextPageContext(settings, slide.Number.ToString(CultureInfo.InvariantCulture), context.Now);
        var sink = new PageShapeSink(context, PageKind.Slide, target.Owner.Styles, page) { Slide = entry, Master = target.Owner.Master, SlideLayout = slide.Layout };
        DrawingResult drawing = context.Drawings.Read(reader, container, slide, sink);
        if (!atom.FollowsMasterBackground)
        {
            PageRecords.SetBackground(slide, drawing);
        }

        sink.DropInheritedFrames();
        if (!(context.OmitOnTitleSlides && slide.Layout.LayoutType == SlideLayoutType.Title))
        {
            HeadersFootersMapper.Apply(settings, slide.HeaderFooter, slide);
        }

        // The private copy of what the binary format cannot hold counts before the records, which have less of the same.
        var original = DowngradedOoxmlTagReader.Open(context, reader, container);
        original?.RestoreShapes(slide);
        if (original?.RestoreSlide(slide) != true)
        {
            context.Comments.Read(reader, container, slide);
            _ = TransitionReader.Read(reader, container, slide, context.Sounds, context.Reporter);
            TimingSourceSelector.Apply(
                context, reader, container, slide, original is null ? drawing.Shapes : original.Follow(drawing.Shapes), original?.Follow(sink.Animated) ?? sink.Animated);
        }

        PageRecords.PreserveUnknown(context, reader, container, slide);
    }

    private static SlideLayout SelectLayout(PptLoadContext context, RecordReader reader, in RecordEntry container, SlideAtom atom, in PptMasterTarget target, Slide slide)
    {
        SlideMaster master = target.Owner.Master;
        PptColorScheme? scheme = atom.FollowsMasterScheme ? target.Scheme : PageRecords.ReadScheme(reader, container) ?? target.Scheme;
        if (target.TitleLayout is { } layout && context.IsRoundTripLayout(layout))
        {
            // The layout stays the one of its master, so the colors that an older program gave the slide are an override of the theme.
            if (scheme is not null && !scheme.Equals(target.Scheme) && slide.ThemeOverride is null && slide.ColorMapOverride is null)
            {
                slide.ThemeOverride = Masters.ThemeSynthesis.CreateOverride(master, scheme);
            }

            return layout;
        }

        bool derived = scheme is not null && !scheme.Equals(target.Owner.Scheme);
        if (derived)
        {
            master = context.DerivedMasters.GetOrCreate(master, scheme!);
        }

        return target.TitleLayout is { } title
            ? derived ? context.Layouts.GetTitleLayout(master) ?? title : title
            : context.Layouts.GetOrCreate(master, atom.Geometry, atom.PlaceholderTypes);
    }
}
