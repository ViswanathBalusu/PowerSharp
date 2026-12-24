// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Conversion;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt.Writer.Losses;

/// <summary>
/// One font that the presentation embeds in its OOXML form, as far as the structural loss rules need to know it (FR-PPT-367).
/// </summary>
/// <param name="Family">The font family name.</param>
/// <param name="EmbeddingAllowed">Whether the embedding permissions of the font allow it to be embedded again.</param>
internal sealed record PptEmbeddedFontFact(string Family, bool EmbeddingAllowed);

/// <summary>
/// What <see cref="StructureLossRules"/> reads from the presentation about the structures that the model of this build does not hold yet:
/// sections, embedded fonts and the theme. The rules ask this source and not the model, so that they are complete today and need no change
/// when the document model of chapters 07, 08 and 12 gains those members: the source then reads them.
/// </summary>
internal interface IPptStructureSource
{
    /// <summary>Returns the number of sections of the presentation (spec 07 section 3.4).</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The number of sections; 0 when it has none.</returns>
    int GetSectionCount(Presentation presentation);

    /// <summary>Returns the fonts that the presentation embeds.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The embedded fonts; empty when it embeds none.</returns>
    IReadOnlyList<PptEmbeddedFontFact> GetEmbeddedFonts(Presentation presentation);

    /// <summary>
    /// Returns whether any theme of the presentation holds more than the eight scheme colors and the two fonts that the binary color and font
    /// records carry (the format scheme, extra colors, font scripts, theme overrides).
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns><see langword="true"/> when a theme holds such features.</returns>
    bool HasThemeFeaturesBeyondSchemeColorsAndFonts(Presentation presentation);
}

/// <summary>
/// The structure source of the model. It does not look for theme features yet, so the rules report none.
/// </summary>
internal sealed class PptModelStructureSource : IPptStructureSource
{
    private static readonly PptEmbeddedFontFact[] s_noFonts = [];

    /// <summary>Gets the one instance.</summary>
    internal static PptModelStructureSource Instance { get; } = new();

    private readonly LayoutServices _services;

    /// <summary>Initializes a source.</summary>
    /// <param name="services">The services of the save, on which it depends whether a font can be written; <see langword="null"/> for none.</param>
    internal PptModelStructureSource(LayoutServices? services = null)
    {
        _services = services ?? LayoutServices.None;
    }

    /// <inheritdoc/>
    public int GetSectionCount(Presentation presentation)
    {
        return 0;
    }

    /// <inheritdoc/>
    public IReadOnlyList<PptEmbeddedFontFact> GetEmbeddedFonts(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        IReadOnlyList<EmbeddedFont> fonts = presentation.FontsForReading.EmbeddedFonts;
        if (fonts.Count == 0)
        {
            return s_noFonts;
        }

        var facts = new PptEmbeddedFontFact[fonts.Count];
        for (int i = 0; i < facts.Length; i++)
        {
            facts[i] = new PptEmbeddedFontFact(fonts[i].Typeface, PptFontEmbedding.Convert(presentation, fonts[i], _services) is not null);
        }

        return facts;
    }

    /// <inheritdoc/>
    public bool HasThemeFeaturesBeyondSchemeColorsAndFonts(Presentation presentation)
    {
        return false;
    }
}

/// <summary>
/// The structural loss rules of the conversion to PPT (spec 22 section 4.16, FR-PPT-363, FR-PPT-364, FR-PPT-365, FR-PPT-367, FR-PPT-368,
/// FR-PPT-369): sections, threaded comments, custom XML parts, embedded fonts, placeholder types, hyperlink options and the theme features that
/// only the round-trip records carry.
/// </summary>
/// <remarks>
/// <para>
/// The rules read the model and the options and never change them. Deck-level losses (sections, custom XML, embedded fonts, the theme) are
/// planned when the element is the <see cref="Presentation"/>, comments when it is a <see cref="Slide"/>, and placeholder types and hyperlink
/// options when it is a <see cref="Shape"/> (a shape's own text included, never the shapes below a group), so that each value is counted once and
/// the first target of a loss is the first element in the order of the walk.
/// </para>
/// <para>The losses, with their feature keys:</para>
/// <list type="table">
/// <listheader><term>Code and feature</term><description>What it plans</description></listheader>
/// <item><term>PS2254 <c>section</c></term><description>Sections are dropped: no structure of [MS-PPT] holds them.</description></item>
/// <item><term>PS2253 <c>comment.threaded</c></term><description>Modern comments with replies are written as legacy comments with the replies appended as quoted text.</description></item>
/// <item><term>PS2253 <c>comment.modernProperties</c></term><description>The status, anchor and task fields of modern comments have no legacy equivalent and are dropped.</description></item>
/// <item><term>PS2259 <c>customXml</c></term><description>Custom XML parts are dropped: the structure of <c>MsoDataStore</c> is not confirmed, so the writer only preserves what it loaded (FR-PPT-006, open question 4).</description></item>
/// <item><term>PS2258 <c>font.embedded</c></term><description>Embedded fonts are dropped unless <see cref="PptSaveOptions.EmbedFonts"/> is set and the permissions of the font allow embedding.</description></item>
/// <item><term>PS2256 <c>placeholder.type</c>, <c>placeholder.orientation</c></term><description>A placeholder type outside <c>ST_PlaceholderType</c> is written as a content placeholder; a vertical placeholder other than title, body or content is written horizontal.</description></item>
/// <item><term>PS2257 <c>hyperlink.targetFrame</c>, <c>hyperlink.history</c>, <c>hyperlink.colorSource</c></term><description>Hyperlink options that <c>InteractiveInfoAtom</c> and <c>ExHyperlinkContainer</c> cannot hold are dropped (FR-PPT-191, FR-PPT-195).</description></item>
/// <item><term>PS2264 <c>theme.roundTrip</c></term><description>With <see cref="PptSaveOptions.WriteRoundTripRecords"/> off, theme features beyond the scheme colors and fonts are reduced; information level, reported once.</description></item>
/// </list>
/// </remarks>
internal sealed class StructureLossRules : IPptLossRule
{
    private readonly IPptStructureSource _source;

    /// <summary>Initializes the rules for the model as it is.</summary>
    internal StructureLossRules()
        : this(PptModelStructureSource.Instance)
    {
    }

    /// <summary>Initializes the rules with a source of the structures that the model does not hold yet.</summary>
    /// <param name="source">The source.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    internal StructureLossRules(IPptStructureSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        _source = source;
    }

    /// <inheritdoc/>
    public void Plan(object element, PptLossRecorder recorder)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(recorder);
        switch (element)
        {
            case Presentation presentation:
                PlanSections(presentation, recorder);
                PlanCustomXml(presentation, recorder);
                PlanEmbeddedFonts(presentation, recorder);
                PlanRoundTripTheme(presentation, recorder);
                break;
            case Slide slide:
                PlanComments(slide, recorder);
                break;
            case Shape shape:
                PlanPlaceholder(shape, recorder);
                PlanHyperlinks(shape, recorder);
                break;
            default:
                break;
        }
    }

    // FR-PPT-363: the latest [MS-PPT] revision has no structure for sections (the record table of this build has none), so they are dropped.
    private void PlanSections(Presentation presentation, PptLossRecorder recorder)
    {
        int sections = _source.GetSectionCount(presentation);
        if (sections > 0)
        {
            recorder.Report("PS2254", ConversionLossKind.Dropped, LossSeverity.Major, "section", "omitted", sections);
        }
    }

    // FR-PPT-365: custom XML parts are written where FR-PPT-006 allows. It allows nothing yet: the MsoDataStore structure is unconfirmed
    // (open question 4, proposed default: preserve only), and preserved storages are not model parts.
    private static void PlanCustomXml(Presentation presentation, PptLossRecorder recorder)
    {
        int parts = presentation.CustomXmlParts.Count;
        if (parts > 0)
        {
            recorder.Report("PS2259", ConversionLossKind.Dropped, LossSeverity.DataLoss, "customXml", "omitted", parts);
        }
    }

    // FR-PPT-367: a font is embedded again only when EmbedFonts is set and its permissions allow it.
    private void PlanEmbeddedFonts(Presentation presentation, PptLossRecorder recorder)
    {
        bool embed = recorder.Options.EmbedFonts;
        int dropped = 0;
        foreach (PptEmbeddedFontFact font in _source.GetEmbeddedFonts(presentation))
        {
            if (!embed || !font.EmbeddingAllowed)
            {
                dropped++;
            }
        }

        if (dropped > 0)
        {
            recorder.Report("PS2258", ConversionLossKind.Dropped, LossSeverity.Minor, "font.embedded", "omitted", dropped);
        }
    }

    // FR-PPT-369: without the round-trip records only the scheme colors and the two fonts of the theme survive.
    private void PlanRoundTripTheme(Presentation presentation, PptLossRecorder recorder)
    {
        if (!recorder.Options.WriteRoundTripRecords && _source.HasThemeFeaturesBeyondSchemeColorsAndFonts(presentation))
        {
            recorder.Report(
                "PS2264",
                ConversionLossKind.Approximated,
                LossSeverity.Info,
                "theme.roundTrip",
                "reduced to the scheme colors and fonts");
        }
    }

    // FR-PPT-364: a modern comment becomes a legacy comment. Its replies are appended to it as quoted text, in order, and what only a modern
    // comment has (status, anchor to a shape or a text range, task fields, title) has no legacy field.
    private static void PlanComments(Slide slide, PptLossRecorder recorder)
    {
        SlideCommentCollection? comments = slide.CommentsOrNull;
        if (comments is null)
        {
            return;
        }

        int threads = 0;
        int withModernProperties = 0;
        foreach (Comment comment in comments)
        {
            if (comment.Storage != CommentStorage.Modern)
            {
                continue;
            }

            if (comment.Replies.Count > 0)
            {
                threads++;
            }

            if (HasModernProperties(comment))
            {
                withModernProperties++;
            }
        }

        if (threads > 0)
        {
            recorder.Report("PS2253", ConversionLossKind.Flattened, LossSeverity.Major, "comment.threaded", "replies appended as quoted text", threads);
        }

        if (withModernProperties > 0)
        {
            recorder.Report("PS2253", ConversionLossKind.Dropped, LossSeverity.Minor, "comment.modernProperties", "omitted", withModernProperties);
        }
    }

    private static bool HasModernProperties(Comment comment)
    {
        if (comment.Anchor is not SlideAnchor
            || comment.StartDate is not null
            || comment.DueDate is not null
            || comment.AssignedTo is not null
            || comment.Complete is not null
            || comment.Title is not null
            || (comment.Status is { } status && status != CommentStatus.Active))
        {
            return true;
        }

        foreach (Comment reply in comment.Replies)
        {
            if (reply.Status is { } replyStatus && replyStatus != CommentStatus.Active)
            {
                return true;
            }
        }

        return false;
    }

    // FR-PPT-368, placeholder types: every type of ST_PlaceholderType has a PlaceholderAtom placement (spec 22 section 5.2.4); a type outside the
    // schema does not and is written as a content placeholder, and only titles, bodies and content have a vertical placement.
    private static void PlanPlaceholder(Shape shape, PptLossRecorder recorder)
    {
        if (shape.Placeholder is not { } placeholder)
        {
            return;
        }

        if (placeholder.Type == PlaceholderType.Unknown)
        {
            recorder.Report("PS2256", ConversionLossKind.Approximated, LossSeverity.Minor, "placeholder.type", "written as a content placeholder");
        }
        else if (placeholder.Orientation == PlaceholderOrientation.Vertical
            && placeholder.Type is not (PlaceholderType.Title or PlaceholderType.Body or PlaceholderType.Object))
        {
            recorder.Report("PS2256", ConversionLossKind.Approximated, LossSeverity.Minor, "placeholder.orientation", "written as a horizontal placeholder");
        }
    }

    // FR-PPT-368, hyperlink options: the tooltip, the sound, end-sounds, highlight click and the custom-show return have a binary field
    // (FR-PPT-191, FR-PPT-195); the target frame, the history flag and the color source of the text do not.
    private static void PlanHyperlinks(Shape shape, PptLossRecorder recorder)
    {
        int frames = 0;
        int histories = 0;
        int colors = 0;
        foreach (HyperlinkUse use in HyperlinkQuery.OfShape(shape, null))
        {
            Hyperlink link = use.Value;
            if (link.ActionType == HyperlinkActionType.NoAction)
            {
                continue;
            }

            if (!string.IsNullOrEmpty(link.TargetFrame))
            {
                frames++;
            }

            if (!link.History)
            {
                histories++;
            }

            if (link.ColorSource != HyperlinkColorSource.Theme)
            {
                colors++;
            }
        }

        ReportHyperlinkOption(recorder, "hyperlink.targetFrame", frames);
        ReportHyperlinkOption(recorder, "hyperlink.history", histories);
        ReportHyperlinkOption(recorder, "hyperlink.colorSource", colors);
    }

    private static void ReportHyperlinkOption(PptLossRecorder recorder, string feature, int count)
    {
        if (count > 0)
        {
            recorder.Report("PS2257", ConversionLossKind.Dropped, LossSeverity.Minor, feature, "omitted", count);
        }
    }
}
