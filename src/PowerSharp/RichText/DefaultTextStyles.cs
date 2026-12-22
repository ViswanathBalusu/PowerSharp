// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.RichText;

/// <summary>
/// The text styles of new presentations (spec 11 section 6.1.8, SR-TXT-144): the default text style and the title, body and other styles of the built-in master. The values are written by the
/// PowerSharp team in <c>Resources/Defaults/TextStyles.xml</c>, which is embedded and read with the mappers of files.
/// </summary>
/// <remarks>The class is safe to use from several threads: the styles held here are never edited or given out, only copied.</remarks>
internal static class DefaultTextStyles
{
    /// <summary>The first-line indent of a bulleted paragraph: a hanging indent of a quarter of an inch (FR-TXT-071).</summary>
    internal static readonly Length HangingIndent = new(-228_600);

    private const string ResourceName = "PowerSharp.Defaults.TextStyles.xml";

    private static readonly Lazy<(ListStyle Default, MasterTextStyles Master, ListStyle Notes)> s_styles = new(Read, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Gets the left margin of a bulleted paragraph on a level: a quarter of an inch and half an inch more for each level (FR-TXT-071).</summary>
    /// <param name="level">The level, from 0 to 8.</param>
    /// <returns>The margin.</returns>
    internal static Length GetMarginLeft(int level)
    {
        return new Length(228_600 + (457_200L * level));
    }

    /// <summary>Creates a copy of the default text style of a new presentation.</summary>
    /// <returns>The style, which has no owner.</returns>
    internal static ListStyle CreateDefaultTextStyle()
    {
        return s_styles.Value.Default.Clone(null);
    }

    /// <summary>
    /// Gives a new slide master, whose text styles declare nothing yet, the built-in title, body and other styles. Call it before the master is added to its presentation, so that nothing
    /// is recorded.
    /// </summary>
    /// <param name="master">The master.</param>
    /// <exception cref="ArgumentNullException"><paramref name="master"/> is <see langword="null"/>.</exception>
    internal static void ApplyTo(SlideMaster master)
    {
        ArgumentNullException.ThrowIfNull(master);
        MasterTextStyles styles = s_styles.Value.Master;
        master.TitleStyle.CopyFrom(styles.Title, null);
        master.BodyStyle.CopyFrom(styles.Body, null);
        master.OtherStyle.CopyFrom(styles.Other, null);
    }

    /// <summary>Gives a new notes master the built-in notes style. Call it before the master is added to its presentation.</summary>
    /// <param name="master">The notes master.</param>
    /// <exception cref="ArgumentNullException"><paramref name="master"/> is <see langword="null"/>.</exception>
    internal static void ApplyTo(NotesMaster master)
    {
        ArgumentNullException.ThrowIfNull(master);
        master.NotesStyle.CopyFrom(s_styles.Value.Notes, null);
    }

    private static (ListStyle Default, MasterTextStyles Master, ListStyle Notes) Read()
    {
        using Stream stream = typeof(DefaultTextStyles).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("The embedded resource " + ResourceName + " is missing.");
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(stream, ResourceName);
        var style = new ListStyle();
        var master = new MasterTextStyles();
        var notes = new ListStyle();
        var recorder = new PreservedXmlRecorder(reader, style, scope);
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            switch (reader.LocalName)
            {
                case PptxNames.DefaultTextStyle:
                    ListStyleMapper.Read(context, reader, style, recorder);
                    break;
                case PptxNames.TxStyles:
                    MasterTextStylesMapper.Read(context, reader, master, recorder);
                    break;
                case PptxNames.NotesStyle:
                    ListStyleMapper.Read(context, reader, notes, recorder);
                    break;
                default:
                    break;
            }
        }

        recorder.Complete();
        return (style, master, notes);
    }
}
