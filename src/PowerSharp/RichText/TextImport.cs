// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Pictures;

namespace PowerSharp.RichText;

/// <summary>
/// What text takes along when it comes to another slide or presentation (spec 11 FR-TXT-195, spec 01 section 6.1). A link is a value
/// without a relationship ID, so the save of the target part creates its relationship there; only a jump to a slide or custom show names
/// a node, which has to be one of the destination (FR-DOM-225). Text and shape import use this class for their links.
/// </summary>
internal static class TextImport
{
    /// <summary>Gets the translation of link targets into a presentation, as <c>Shape.CopyHyperlinksFrom</c> and <see cref="TextCloneMap"/> take it.</summary>
    /// <param name="destination">The presentation the copy goes to.</param>
    /// <param name="counterparts">Gives the slide or custom show of the destination that stands for one of the source, or <see langword="null"/>; without it there are none.</param>
    /// <returns>A map that keeps the nodes of the destination, and gives <see langword="null"/>, which makes the link do nothing, for a node without counterpart.</returns>
    internal static Func<ModelNode, ModelNode?> MapTargets(Presentation destination, Func<ModelNode, ModelNode?>? counterparts = null)
    {
        ArgumentNullException.ThrowIfNull(destination);
        return node => ReferenceEquals(node.Presentation, destination) ? node : counterparts?.Invoke(node);
    }

    /// <summary>Creates the map for <see cref="TextBody.Clone(TextCloneMap?)"/> and <see cref="Paragraph.Clone(TextCloneMap?)"/> of text that goes to <paramref name="destination"/>.</summary>
    /// <param name="destination">The presentation the copy goes to.</param>
    /// <param name="counterparts">See <see cref="MapTargets"/>.</param>
    /// <param name="relationshipId">The translation of the relationship IDs of preserved payloads, or <see langword="null"/>.</param>
    /// <param name="image">The translation of picture bullet images, or <see langword="null"/>.</param>
    /// <returns>The map.</returns>
    internal static TextCloneMap CreateMap(
        Presentation destination,
        Func<ModelNode, ModelNode?>? counterparts = null,
        Func<string, string?>? relationshipId = null,
        Func<ImageReference, ImageReference?>? image = null)
    {
        return new TextCloneMap(relationshipId, MapTargets(destination, counterparts), image);
    }

    /// <summary>
    /// Makes the links of a detached paragraph that is about to come into a presentation valid there: a jump to a slide or custom show of
    /// another presentation does nothing, with PS0703. Text of a body that is in no presentation keeps its links.
    /// </summary>
    /// <param name="paragraph">A detached paragraph.</param>
    /// <param name="destination">The presentation, or <see langword="null"/>.</param>
    internal static void Adopt(Paragraph paragraph, Presentation? destination)
    {
        if (destination is null)
        {
            return;
        }

        foreach (InlineItem item in paragraph.Items)
        {
            Adopt(item, destination);
        }

        Adopt(paragraph.EndProperties, destination);
    }

    /// <summary>Does what <see cref="Adopt(Paragraph, Presentation?)"/> does for a whole body that is about to get an owner, with its list style.</summary>
    /// <param name="body">A detached body, or <see langword="null"/>.</param>
    /// <param name="destination">The presentation of the owner, or <see langword="null"/>.</param>
    internal static void Adopt(TextBody? body, Presentation? destination)
    {
        if (body is null || destination is null || body.Parent is not null)
        {
            return;
        }

        foreach (Paragraph paragraph in body.Paragraphs)
        {
            Adopt(paragraph, destination);
        }

        Adopt(body.ListStyle.DefaultLevel, destination);
        for (int level = 0; level < ListStyle.LevelCount; level++)
        {
            Adopt(body.ListStyle.GetLevel(level), destination);
        }
    }

    /// <summary>Does what <see cref="Adopt(Paragraph, Presentation?)"/> does for one detached item.</summary>
    /// <param name="item">A detached item, or one of a detached paragraph.</param>
    /// <param name="destination">The presentation, or <see langword="null"/>.</param>
    internal static void Adopt(InlineItem item, Presentation? destination)
    {
        if (destination is not null && RunSplitter.PropertiesOf(item) is { } properties)
        {
            Adopt(properties, destination);
        }
    }

    /// <summary>Makes the detached copy of a paragraph that a paste into <paramref name="destination"/> inserts (FR-TXT-247).</summary>
    /// <param name="source">The paragraph.</param>
    /// <param name="destination">The body the copy goes to.</param>
    /// <param name="mode">The formatting the copy takes.</param>
    /// <returns>The copy.</returns>
    internal static Paragraph Paste(Paragraph source, TextBody destination, PasteMode mode)
    {
        Presentation? home = source.Presentation;
        Presentation? target = destination.Presentation;
        SlideBase? sourcePage = PageOf(source);
        SlideBase? targetPage = PageOf(destination);
        Func<ImageReference, ImageReference?>? image = home is null || target is null || ReferenceEquals(home, target)
            ? null
            : Importer(new ImageImporter(home, target));
        Paragraph copy = source.Clone(target is null ? null : CreateMap(target, image: image));
        if (!ReferenceEquals(sourcePage, targetPage))
        {
            DropRelationships(copy);
        }

        if (mode == PasteMode.KeepSourceFormatting)
        {
            TextMaterializer.Materialize(source, copy, new TextMove(sourcePage?.GetEffectiveTheme(), targetPage?.GetEffectiveTheme(), image));
        }

        return copy;
    }

    internal static Func<ImageReference, ImageReference?> Importer(ImageImporter importer)
    {
        return reference => importer.Map(reference);
    }

    /// <summary>Gives a paragraph the declared paragraph values of another one and its end-of-paragraph run properties.</summary>
    /// <param name="source">The paragraph whose mark is pasted.</param>
    /// <param name="target">The paragraph that takes it.</param>
    internal static void CopyParagraph(Paragraph source, Paragraph target)
    {
        TextRange.CopyParagraphFormat(source.Properties, target.Properties, null);
        TextRange.CopyRunFormat(source.EndProperties, target.EndProperties, samePart: true);
    }

    internal static SlideBase? PageOf(ModelNode node)
    {
        for (ModelNode? current = node; current is not null; current = current.Parent)
        {
            if (current is SlideBase page)
            {
                return page;
            }
        }

        return null;
    }

    // A relationship ID means nothing in another part, so what names one does not come along.
    private static void DropRelationships(Paragraph paragraph)
    {
        Drop(paragraph);
        Drop(paragraph.Properties);
        Drop(paragraph.EndProperties);
        foreach (InlineItem item in paragraph.Items)
        {
            Drop(item);
            if (RunSplitter.PropertiesOf(item) is { } properties)
            {
                Drop(properties);
            }
        }

        static void Drop(ModelNode node)
        {
            if (node.PreservedOrNull is not { } preserved)
            {
                return;
            }

            for (int i = preserved.Count - 1; i >= 0; i--)
            {
                if (preserved[i].RelationshipReferences.Count > 0)
                {
                    preserved.RemoveAt(i);
                }
            }
        }
    }

    private static void Adopt(ParagraphProperties? level, Presentation destination)
    {
        if (level?.DefaultRunPropertiesOrNull is { } properties)
        {
            Adopt(properties, destination);
        }
    }

    private static void Adopt(RunProperties properties, Presentation destination)
    {
        properties.ClickHyperlink = Import(properties.ClickHyperlink, destination);
        properties.HoverHyperlink = Import(properties.HoverHyperlink, destination);
    }

    private static Hyperlink? Import(Hyperlink? link, Presentation destination)
    {
        // A slide that is in no presentation yet, as while a file is read, is not foreign.
        ModelNode? target = (ModelNode?)link?.TargetSlide ?? link?.CustomShowTarget;
        if (target?.Presentation is not { } home || ReferenceEquals(home, destination))
        {
            return link;
        }

        destination.EditDiagnostics?.Report(DiagnosticDescriptors.HyperlinkTargetRemoved);
        return HyperlinkRetargeting.Retarget(link, static _ => null);
    }
}

/// <content>Pasting paragraphs into a body (spec 11 FR-TXT-247).</content>
public sealed partial class TextBody
{
    /// <summary>
    /// Inserts copies of paragraphs, of this or another body, slide or presentation, in front of the paragraph at <paramref name="index"/> (FR-TXT-247).
    /// With <see cref="PasteMode.KeepSourceFormatting"/> the copies declare the effective values of their sources, with scheme colors resolved when the
    /// theme may differ; with <see cref="PasteMode.UseDestinationStyles"/> they declare what the sources declare. Links that jump to a slide of
    /// another presentation do nothing, and content that names a relationship of another part (a picture fill) is dropped. The call is one change.
    /// </summary>
    /// <param name="index">The position, from 0 to the number of paragraphs.</param>
    /// <param name="source">The paragraphs to copy.</param>
    /// <param name="mode">The formatting the copies take.</param>
    /// <returns>The copies.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or one of its paragraphs is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> or <paramref name="mode"/> is out of range.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The result exceeds a limit of spec 11 section 8.2; PS1111 is reported and nothing changes.</exception>
    public IReadOnlyList<Paragraph> PasteParagraphs(int index, IEnumerable<Paragraph> source, PasteMode mode)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, Paragraphs.Count);
        ArgumentNullException.ThrowIfNull(source);
        ModelProperty.ThrowIfUndefined(mode, nameof(mode));
        var copies = new List<Paragraph>();
        foreach (Paragraph paragraph in source)
        {
            ArgumentNullException.ThrowIfNull(paragraph, nameof(source));
            copies.Add(TextImport.Paste(paragraph, this, mode));
        }

        TextEditing.RequireRoom(this, [.. copies.Select(static copy => AgentText.GetText(copy))], 0, 0);
        using var batch = ChangeBatch.Begin(this);
        AttachRange(index, copies);
        return copies;
    }
}

/// <content>Pasting into a range.</content>
public readonly partial struct TextRange
{
    /// <summary>
    /// Replaces this range by the content of <paramref name="source"/> (FR-TXT-247), formatted as <see cref="TextBody.PasteParagraphs"/> describes.
    /// Pasting text of one paragraph inserts its items. Text of several paragraphs splits the paragraph here: the first part joins the text in front and
    /// the last one the text behind, which keeps its paragraph properties; the paragraph in front takes those of the first source paragraph when the
    /// range starts at its start. No runs are merged. The call is one change.
    /// </summary>
    /// <param name="source">The range to copy; it may be in the same body.</param>
    /// <param name="mode">The formatting the copy takes.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a member of <see cref="PasteMode"/>.</exception>
    /// <exception cref="InvalidOperationException">A body changed after its range was made, or a range is the default value.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The result exceeds a limit of spec 11 section 8.2; PS1111 is reported and nothing changes.</exception>
    public void Paste(TextRange source, PasteMode mode)
    {
        ModelProperty.ThrowIfUndefined(mode, nameof(mode));
        TextBody from = source.Current();
        TextBody body = Current();

        // The copies are complete before the first change, so that the source may overlap this range.
        (int first, int low) = Locate(from, source.Start);
        (int last, int high) = Locate(from, source.End);
        var parts = new Paragraph[last - first + 1];
        for (int i = 0; i < parts.Length; i++)
        {
            Paragraph original = from.Paragraphs[first + i];
            Paragraph part = TextImport.Paste(original, body, mode);
            int length = AgentText.GetLength(part);
            if (i == parts.Length - 1 && high < length)
            {
                TextEditing.RemoveSpan(part, high, length, toEnd: true);
            }

            if (i == 0 && low > 0)
            {
                TextEditing.RemoveSpan(part, 0, low);
            }

            parts[i] = part;
        }

        string[] texts = [.. parts.Select(static part => AgentText.GetText(part))];
        TextEditing.RequireRoom(body, texts, 0, Length);
        (int index, int offset) = Locate(body, Start);
        TextLimits.RequireItemRoom(body.Paragraphs[index], parts[0].Items.Count + 1);

        using var batch = ChangeBatch.Begin(body);
        if (Length > 0)
        {
            Delete();
            (index, offset) = Locate(body, Start);
        }

        var state = TextEditReadState.Of(body);
        Paragraph paragraph = body.Paragraphs[index];
        ItemPlace place = RunSplitter.FindStart(paragraph, offset);
        int at = place.Index;
        if (place.Inside > 0)
        {
            _ = paragraph.SplitRun(at, place.Inside, state);
            at++;
        }

        if (parts.Length == 1)
        {
            paragraph.AttachRange(at, Take(parts[0]));
            return;
        }

        Paragraph tail = paragraph.SplitBefore(body, at, state);
        if (offset == 0)
        {
            TextImport.CopyParagraph(parts[0], paragraph);
        }

        paragraph.AttachRange(at, Take(parts[0]));
        tail.AttachRange(0, Take(parts[^1]));
        if (parts.Length > 2)
        {
            body.AttachRange(body.IndexOf(tail), parts[1..^1]);
        }
    }

    private static List<InlineItem> Take(Paragraph part)
    {
        var items = new List<InlineItem>(part.Items);
        part.DetachRange(0, items.Count);
        return items;
    }
}
