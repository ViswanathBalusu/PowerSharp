// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Tables;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// Writes slide masters and layouts (FR-PPT-316, FR-PPT-403).
/// </summary>
/// <remarks>
/// <para>
/// A slide master is a <c>MainMasterContainer</c>. With round-trip records each layout is one too: it repeats the text styles, the title and the body of its master, and its
/// <c>RoundTripContentMasterInfo12Atom</c> has the layout. PowerPoint 97-2003 shows it as one more master.
/// </para>
/// <para>
/// Without round-trip records a title layout is a title master, a <c>SlideContainer</c> in the master list, and the other layouts are not in the file: the slides say with
/// <c>geom</c> what they were.
/// </para>
/// </remarks>
internal static class MasterWriter
{
    private const ushort ListSchemeInstance = 6;
    private const ushort TemplateNameInstance = 2;
    private const ushort FollowsScheme = 2;
    private const string DefaultName = "Default Design";

    // Title, body, date, footer and number, in the order that PowerPoint lists them.
    private static ReadOnlySpan<byte> MasterPlaceholders => [0x01, 0x02, 0x07, 0x09, 0x08];

    private static ReadOnlySpan<byte> TitlePlaceholders => [0x03, 0x04, 0x07, 0x09, 0x08];

    /// <summary>Writes a master, a layout or a title master.</summary>
    /// <param name="writer">The writer, at the start of the persist object.</param>
    /// <param name="page">The page.</param>
    /// <param name="context">The save.</param>
    internal static void Write(RecordWriter writer, PptPageEntry page, PptWriteContext context)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(context);
        if (page.Role == PptPageRole.TitleMaster)
        {
            WriteTitleMaster(writer, page, context);
            return;
        }

        var master = (SlideMaster)page.Styles.Page;
        TextStyleLevels styles = context.GetStyles(page);
        writer.BeginContainer((ushort)RecordType.MainMaster);
        SlideWriter.WriteSlideAtom(writer, PptSlideGeometry.TitleBody, MasterPlaceholders, 0, 0, FollowsScheme);
        PptColorScheme.Create(master.GetEffectiveTheme()).Write(writer, ListSchemeInstance);
        TextMasterStyleWriter.WriteStyles(writer, styles);
        if (context.Plan.WritesRoundTripRecords)
        {
            RoundTripWriter.WriteTextStyles(writer, RecordType.RoundTripOArtTextStyles12Atom, master.TextStyles, page.Page, context);
        }

        SlideWriter.WriteShowInfo(writer, page, context);
        SlideWriter.WriteContent(writer, page, context);
        if (context.Plan.WritesRoundTripRecords)
        {
            // As in the files of PowerPoint, a content master has the theme of its master too; the record has only room for one of the theme and the override.
            if (page.Page is SlideLayout { ThemeOverride: not null } layout)
            {
                RoundTripWriter.WriteOverrides(writer, layout, context);
            }
            else
            {
                RoundTripWriter.WriteTheme(writer, master.ThemeForReading, page.Page, context);
            }

            RoundTripWriter.WriteColorMap(writer, master.ColorMapOrNull ?? new Themes.ColorMap(), page.Page, context);
            if (page.Role == PptPageRole.ContentMaster)
            {
                RoundTripWriter.WriteLayout(writer, page, context);
                SlideWriter.WriteNumber(writer, RecordType.RoundTripCompositeMasterId12Atom, (uint)page.MasterNumber);
            }
            else
            {
                RoundTripWriter.WriteHeaderFooterDefaults(writer, master.HeaderFooter);
                SlideWriter.WriteNumber(writer, RecordType.RoundTripOriginalMainMasterId12Atom, (uint)page.MasterNumber);
            }
        }

        context.Stage.WritePageRecords(writer, page);
        string name = GetName(master);
        ProgTagWriter.WriteString(writer, TemplateNameInstance, page.LayoutNumber == 0 ? name : page.LayoutNumber.ToString(CultureInfo.InvariantCulture) + "_" + name);
        writer.EndContainer();
    }

    private static void WriteTitleMaster(RecordWriter writer, PptPageEntry page, PptWriteContext context)
    {
        var layout = (SlideLayout)page.Page;
        writer.BeginContainer((ushort)RecordType.Slide);
        ushort flags = (ushort)((layout.ShowMasterShapes ? 1 : 0) | FollowsScheme | (layout.BackgroundOrNull is null ? 4 : 0));
        SlideWriter.WriteSlideAtom(writer, PptSlideGeometry.MasterTitle, TitlePlaceholders, page.Master!.RecordId, 0, flags);
        SlideWriter.WriteShowInfo(writer, page, context);
        SlideWriter.WriteContent(writer, page, context);
        context.Stage.WritePageRecords(writer, page);
        writer.EndContainer();
    }

    private static string GetName(SlideMaster master)
    {
        return master.ThemeForReading.Name is { Length: > 0 } theme ? theme : master.Name is { Length: > 0 } name ? name : DefaultName;
    }
}
