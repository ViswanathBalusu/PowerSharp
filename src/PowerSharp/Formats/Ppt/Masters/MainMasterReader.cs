// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.RoundTrip;
using PowerSharp.Formats.Ppt.Slides;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.Formats.Ppt.Timing;
using PowerSharp.RichText;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Ppt.Masters;

/// <summary>
/// Reads a <c>MainMasterContainer</c> (T22.04.01, FR-PPT-064, FR-PPT-065): the text styles, the theme made from the color scheme and the typefaces of the
/// first title and body level, the background and the shapes.
/// </summary>
internal static class MainMasterReader
{
    private const ushort TemplateNameInstance = 2;

    /// <summary>Reads a master.</summary>
    /// <param name="context">The load.</param>
    /// <param name="reader">The reader of the container.</param>
    /// <param name="container">The container.</param>
    /// <param name="master">The master, which has no content yet.</param>
    /// <returns>The master with its styles and scheme.</returns>
    internal static PptMaster Read(PptLoadContext context, RecordReader reader, in RecordEntry container, SlideMaster master)
    {
        MasterTextStyleSet styles = ReadStyles(context, reader, container);
        master.Name = PageRecords.ReadName(reader, container);
        string? template = PageRecords.ReadName(reader, container, TemplateNameInstance);
        styles.Apply(PptTextType.Title, master.TextStyles.Title, context.Text, context.Defaults.Pictures);
        styles.Apply(PptTextType.Body, master.TextStyles.Body, context.Text, context.Defaults.Pictures);
        styles.Apply(PptTextType.Other, master.TextStyles.Other, context.Text, context.Defaults.Pictures);
        styles.CompleteTable(context.Text);
        if (context.NotesStyles is null && styles.Has(PptTextType.Notes))
        {
            context.NotesStyles = styles;
        }

        var result = new PptMaster(master, styles) { Scheme = PageRecords.ReadScheme(reader, container) };
        var records = RoundTripRecordSet.Read(reader, container);
        if (context.RoundTrip is { } payloads)
        {
            _ = RoundTripStylesReader.ReadTextStyles(payloads, records, master.TextStyles);
            master.HeaderFooter = RoundTripStylesReader.ReadHeaderFooterDefaults(reader, records) ?? master.HeaderFooter;
        }

        if (!ApplyTheme(context, records, master, result.Scheme, master, master.Name ?? template))
        {
            master.Name ??= template;
        }

        if (result.Scheme is { } scheme)
        {
            context.DerivedMasters.Register(master, scheme);
        }

        var sink = new PageShapeSink(
            context, PageKind.Master, styles, new TextPageContext(context.SlideHeadersFooters, TextPageContext.AnyNumber, context.Now))
        { Master = master };
        DrawingResult drawing = context.Drawings.Read(reader, container, master, sink);
        PageRecords.SetBackground(master, drawing);
        result.TransitionAtom = TransitionReader.Read(reader, container, master, context.Sounds, context.Reporter);
        TimingSourceSelector.Apply(context, reader, container, master, drawing.Shapes, sink.Animated);
        PageRecords.PreserveUnknown(context, reader, container, master);
        return result;
    }

    /// <summary>Makes the theme of a master from its scheme and the typefaces of the slide master's styles.</summary>
    /// <param name="context">The load.</param>
    /// <param name="theme">The theme.</param>
    /// <param name="scheme">The scheme, or <see langword="null"/> to keep the default colors.</param>
    /// <param name="fonts">The slide master whose styles give the typefaces, or <see langword="null"/>.</param>
    /// <param name="name">The name, or <see langword="null"/>.</param>
    internal static void ApplyTheme(PptLoadContext context, Theme theme, PptColorScheme? scheme, SlideMaster? fonts, string? name)
    {
        string? major = FindTypeface(fonts?.TextStyles.Title);
        string? minor = FindTypeface(fonts?.TextStyles.Body);
        if (scheme is not null)
        {
            ThemeSynthesis.Apply(theme, scheme, name, major, minor);
        }

        DocumentReports.Report(context.Reporter, DiagnosticDescriptors.LayoutThemeOrDerivedMasterSynthesized, 0, "theme");
    }

    /// <summary>Gives a master its theme and color map: those that PowerPoint keeps in the file, or else a theme from the color scheme.</summary>
    /// <param name="context">The load.</param>
    /// <param name="records">The round-trip records of the master.</param>
    /// <param name="master">The slide master, notes master or handout master.</param>
    /// <param name="scheme">The color scheme, or <see langword="null"/>.</param>
    /// <param name="fonts">The master whose styles have the fonts, or <see langword="null"/>.</param>
    /// <param name="name">The name of the theme, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the file keeps the theme. The template name is the one of that theme then, and says nothing about the master.</returns>
    internal static bool ApplyTheme(PptLoadContext context, RoundTripRecordSet records, SlideBase master, PptColorScheme? scheme, SlideMaster? fonts, string? name)
    {
        if (context.RoundTrip is { } payloads && RoundTripThemeReader.ReadTheme(payloads, records, master))
        {
            if (RoundTripThemeReader.ReadColorMap(payloads, records) is { } map)
            {
                switch (master)
                {
                    case SlideMaster slides:
                        slides.ColorMap = map;
                        break;
                    case NotesMaster notes:
                        notes.ColorMap = map;
                        break;
                    case HandoutMaster handout:
                        handout.ColorMap = map;
                        break;
                    default:
                        break;
                }
            }

            return true;
        }

        Theme theme = master switch
        {
            SlideMaster slides => slides.Theme,
            NotesMaster notes => notes.Theme,
            _ => ((HandoutMaster)master).Theme,
        };
        ApplyTheme(context, theme, scheme, fonts, name);
        return false;
    }

    private static string? FindTypeface(ListStyle? style)
    {
        return style?.GetLevel(0)?.DefaultRunProperties.Latin?.Typeface;
    }

    /// <summary>Reads the text styles of a master.</summary>
    /// <param name="context">The load.</param>
    /// <param name="reader">The reader of the container.</param>
    /// <param name="container">The container.</param>
    /// <returns>The styles.</returns>
    internal static MasterTextStyleSet ReadStyles(PptLoadContext context, RecordReader reader, in RecordEntry container)
    {
        var styles = new MasterTextStyleSet(new TextStyleTable(context.Defaults.Styles.Table));
        foreach (RecordEntry child in reader.Children(container))
        {
            if (child.Header.Type == (ushort)RecordType.TextMasterStyleAtom)
            {
                styles.Add(reader, child);
            }
            else if (child.Header.Type == (ushort)RecordType.ProgTags)
            {
                styles.AddTags(reader, child);
            }
        }

        styles.Inherit(context.Defaults.Styles);
        return styles;
    }
}
