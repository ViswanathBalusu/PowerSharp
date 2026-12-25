// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Equations;

namespace PowerSharp.RichText;

/// <summary>Cloning a paragraph (spec 11 section 3.3 and section 6.6, FR-TXT-010).</summary>
public sealed partial class Paragraph
{
    /// <summary>
    /// Creates a detached deep copy of the paragraph: its paragraph properties and end-of-paragraph run properties, every inline
    /// item (runs, line breaks, fields, math and preserved items, each with its run properties) and all preserved content, with
    /// their anchors (FR-TXT-010). The copy has no owner and shares no node with this paragraph, so editing one never changes the
    /// other; give it to <see cref="TextBody.AddParagraph(Paragraph)"/> or <see cref="TextBody.InsertParagraph(int, Paragraph)"/>.
    /// </summary>
    /// <returns>The copy.</returns>
    /// <remarks>
    /// <para>
    /// A field of the copy has a new identity (FR-TXT-011): it does not take the GUID of the field it copies, and gets the next GUID of
    /// the deterministic generator of the presentation it belongs to when it comes into one, like a field created with
    /// <see cref="AppendField(FieldType, RunProperties?)"/>. A detached copy reports <see cref="Guid.Empty"/> until then.
    /// </para>
    /// <para>
    /// The copy is right for a paragraph that stays in the presentation of its source: a hyperlink that jumps to a slide or custom show
    /// keeps that target, and preserved payloads are copied unchanged. Copying text into another presentation is done by the cloners of
    /// shapes and slides, which translate both.
    /// </para>
    /// </remarks>
    public Paragraph Clone()
    {
        return Clone(null);
    }

    /// <summary>
    /// Creates the copy that <see cref="Clone()"/> describes for a paragraph that goes to another part or presentation, translating what
    /// <paramref name="map"/> names (T01.05.02).
    /// </summary>
    /// <param name="map">The translation, or <see langword="null"/> to copy as it is.</param>
    /// <returns>The detached copy.</returns>
    internal Paragraph Clone(TextCloneMap? map)
    {
        var copy = new Paragraph();
        CopyFormatting(this, copy, map);
        foreach (InlineItem item in _items)
        {
            // The copy is detached and within the limits of its source, so the items go in without the checks and records of Attach.
            copy._items.AttachLast(CloneItem(item, map));
        }

        // The payloads come after the items, because adding an item shifts the anchors of the payloads that are already there.
        TextCloning.CopyPreserved(this, copy, map);
        return copy;
    }

    /// <summary>Appends copies of the items of another paragraph of the same presentation.</summary>
    internal void AppendCopiesOf(Paragraph source)
    {
        foreach (InlineItem item in source._items)
        {
            Attach(_items.Count, CloneItem(item, null));
        }
    }

    // The five kinds of the closed hierarchy. A run, a break and a field copy their run properties through their constructor; the map
    // then translates the copy in place.
    internal static InlineItem CloneItem(InlineItem item, TextCloneMap? map)
    {
        InlineItem copy;
        switch (item)
        {
            case Run run:
                var copiedRun = new Run(run.Text, run.Properties);
                TranslateProperties(copiedRun.Properties, map);
                copy = copiedRun;
                break;
            case LineBreak lineBreak:
                var copiedBreak = new LineBreak(lineBreak.Properties);
                TranslateProperties(copiedBreak.Properties, map);
                copy = copiedBreak;
                break;
            case TextField field:
                copy = CloneField(field, map);
                break;
            case MathItem math:
                copy = CloneMath(math, map);
                break;
            case PreservedInline preserved:
                copy = new PreservedInline(TextCloning.Remap(preserved.Payload, map));
                break;
            default:
                throw new InvalidOperationException("The inline item kind " + item.GetType().Name + " has no clone. Add it to Paragraph.CloneItem.");
        }

        TextCloning.CopyPreserved(item, copy, map);
        return copy;
    }

    private static void TranslateProperties(RunProperties properties, TextCloneMap? map)
    {
        if (map is not null)
        {
            properties.ApplyMap(map);
        }
    }

    // The copy has no GUID: it gets the next one of the presentation it comes to (TextField.EnsureId).
    private static TextField CloneField(TextField field, TextCloneMap? map)
    {
        var copy = new TextField(field.Type, field.Properties);
        if (field.CachedText.Length > 0)
        {
            copy.CachedText = field.CachedText;
        }

        TranslateProperties(copy.Properties, map);
        if (field.ParagraphProperties is { } paragraphProperties)
        {
            copy.SetParagraphProperties(TextCloning.CloneParagraphProperties(paragraphProperties, map));
        }

        return copy;
    }

    // The a14:m element as read stays with the item, because the writer re-emits it while the content is unchanged (MathItem.SetContent
    // drops it); the content is a deep copy.
    private static MathItem CloneMath(MathItem math, TextCloneMap? map)
    {
        MathContent content = math.Content.Clone();
        return math.Xml is { } xml
            ? new MathItem(TextCloning.Remap(xml, map), content)
            : MathItem.FromContent(content);
    }
}
