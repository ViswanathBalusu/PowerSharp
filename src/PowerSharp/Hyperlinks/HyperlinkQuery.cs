// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp;

/// <summary>
/// The hyperlinks that a page or a presentation uses, as <see cref="HyperlinkUse"/> values (spec 07 sections 3.4 and 4.12,
/// FR-DOM-224). <see cref="SlideBase.Hyperlinks"/> covers one page, <see cref="Presentation.Hyperlinks"/> every page.
/// </summary>
/// <remarks>
/// <para>
/// A use is a link that a shape holds as its click or hover action, or that a text run, text field, line break or end-of-paragraph
/// property set holds as its click or hover hyperlink; a slot without a link is not a use. The order is deterministic: the
/// shapes of a page in paint order (a group before its children), and for each shape its click action, its hover action and then
/// the items of its text in document order, each with its click and hover link. A presentation lists its slides in show order,
/// then each slide master followed by its layouts, then the notes master and the handout master. Notes slides are listed with
/// the slides they belong to once the presentation links them (T07.10.02).
/// </para>
/// <para>
/// The query is a live view: it reads the model each time it is enumerated and holds no copy. Changing the shape collections
/// or text while enumerating throws <see cref="InvalidOperationException"/>; changing a link does not. <see cref="RemoveAll"/>
/// and the reset of a link whose target is deleted (<c>PS0703</c>, FR-DOM-225) are the supported ways to change links in bulk.
/// </para>
/// </remarks>
public sealed class HyperlinkQuery : IEnumerable<HyperlinkUse>
{
    // The key of what PageMemo keeps for ReadPages.
    private static readonly object s_usesOfPage = new();

    private readonly SlideBase? _page;
    private readonly Presentation? _presentation;

    /// <summary>Initializes the query over one page.</summary>
    /// <param name="page">The page.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    internal HyperlinkQuery(SlideBase page)
    {
        ArgumentNullException.ThrowIfNull(page);
        _page = page;
    }

    /// <summary>Initializes the query over every page of a presentation.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    internal HyperlinkQuery(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        _presentation = presentation;
    }

    /// <summary>Returns an enumerator over every use of this query, in the order the remarks of the type describe.</summary>
    /// <returns>The enumerator; enumeration is lazy.</returns>
    public IEnumerator<HyperlinkUse> GetEnumerator()
    {
        return Enumerate(null).GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    /// <summary>Returns the uses held for one trigger, in the order of the enumeration.</summary>
    /// <param name="trigger">The trigger to keep.</param>
    /// <returns>The uses; enumeration is lazy.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="trigger"/> is not a member of <see cref="HyperlinkTrigger"/>.</exception>
    public IEnumerable<HyperlinkUse> Find(HyperlinkTrigger trigger)
    {
        ModelProperty.ThrowIfUndefined(trigger, nameof(trigger));
        return Enumerate(trigger);
    }

    /// <summary>
    /// Clears the hyperlinks of the query: every slot that holds a link, including <see cref="Hyperlink.None"/>, becomes
    /// <see langword="null"/>, so that the object has no action for that trigger (FR-DOM-224). Each cleared slot is one change of
    /// its node.
    /// </summary>
    /// <param name="trigger">
    /// The trigger to clear, or <see langword="null"/> to clear click and hover links alike.
    /// </param>
    /// <returns>The number of links that were cleared; 0 when there was none.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="trigger"/> is not <see langword="null"/> and not a member of <see cref="HyperlinkTrigger"/>.</exception>
    public int RemoveAll(HyperlinkTrigger? trigger = null)
    {
        if (trigger is { } given)
        {
            ModelProperty.ThrowIfUndefined(given, nameof(trigger));
        }

        var uses = new List<HyperlinkUse>(Enumerate(trigger));
        foreach (HyperlinkUse use in uses)
        {
            SetSlot(use.Container, use.Trigger, null);
        }

        return uses.Count;
    }

    /// <summary>Returns the uses of every page of <paramref name="presentation"/>, in the order of <see cref="Presentation.Hyperlinks"/>.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="trigger">The trigger to keep, or <see langword="null"/> for both.</param>
    /// <returns>The uses; enumeration is lazy.</returns>
    internal static IEnumerable<HyperlinkUse> OfPresentation(Presentation presentation, HyperlinkTrigger? trigger)
    {
        foreach (SlideBase page in PagesOf(presentation))
        {
            foreach (HyperlinkUse use in OfPage(page, trigger))
            {
                yield return use;
            }
        }
    }

    /// <summary>
    /// Returns what <see cref="OfPresentation"/> returns, for a caller that changes nothing meanwhile: pages that did not change since the last call are not read
    /// again.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The uses; enumeration is lazy.</returns>
    internal static IEnumerable<HyperlinkUse> ReadPresentation(Presentation presentation)
    {
        return ReadPages(presentation, PagesOf(presentation));
    }

    /// <summary>Returns the uses of pages like <see cref="ReadPresentation"/>.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="pages">Pages of the presentation.</param>
    /// <returns>The uses; enumeration is lazy.</returns>
    internal static IEnumerable<HyperlinkUse> ReadPages(Presentation presentation, IEnumerable<SlideBase> pages)
    {
        var memo = PageMemo.For(presentation);
        foreach (SlideBase page in pages)
        {
            foreach (HyperlinkUse use in memo.Get(page, s_usesOfPage, static page => (HyperlinkUse[])[.. OfPage(page, null)]))
            {
                yield return use;
            }
        }
    }

    private static IEnumerable<SlideBase> PagesOf(Presentation presentation)
    {
        foreach (Slide slide in presentation.Slides)
        {
            yield return slide;
        }

        foreach (SlideMaster master in presentation.Masters)
        {
            yield return master;
            foreach (SlideLayout layout in master.Layouts)
            {
                yield return layout;
            }
        }

        if (presentation.NotesMaster is { } notesMaster)
        {
            yield return notesMaster;
        }

        if (presentation.HandoutMaster is { } handoutMaster)
        {
            yield return handoutMaster;
        }
    }

    /// <summary>Returns the uses of the shapes of <paramref name="page"/> and their text.</summary>
    /// <param name="page">The page.</param>
    /// <param name="trigger">The trigger to keep, or <see langword="null"/> for both.</param>
    /// <returns>The uses; enumeration is lazy.</returns>
    internal static IEnumerable<HyperlinkUse> OfPage(SlideBase page, HyperlinkTrigger? trigger)
    {
        foreach (Shape shape in page.Shapes.Descendants())
        {
            foreach (HyperlinkUse use in OfShape(shape, trigger))
            {
                yield return use;
            }
        }
    }

    /// <summary>Returns the uses of <paramref name="root"/>, of the shapes below it when it is a group, and of the text of all of them.</summary>
    /// <param name="root">The shape.</param>
    /// <param name="trigger">The trigger to keep, or <see langword="null"/> for both.</param>
    /// <returns>The uses; enumeration is lazy.</returns>
    internal static IEnumerable<HyperlinkUse> OfSubtree(Shape root, HyperlinkTrigger? trigger)
    {
        // Pre-order and without recursion, so that the nesting depth of groups does not touch the call stack.
        var pending = new Stack<ModelCollection<Shape>.Enumerator>();
        foreach (HyperlinkUse use in OfShape(root, trigger))
        {
            yield return use;
        }

        if (root is GroupShape rootGroup)
        {
            pending.Push(rootGroup.Shapes.GetEnumerator());
        }

        while (pending.Count > 0)
        {
            ModelCollection<Shape>.Enumerator enumerator = pending.Pop();
            if (!enumerator.MoveNext())
            {
                continue;
            }

            Shape shape = enumerator.Current;
            pending.Push(enumerator);
            foreach (HyperlinkUse use in OfShape(shape, trigger))
            {
                yield return use;
            }

            if (shape is GroupShape group)
            {
                pending.Push(group.Shapes.GetEnumerator());
            }
        }
    }

    /// <summary>Returns the uses of one shape, without the shapes below it: its click and hover action, then those of its text.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="trigger">The trigger to keep, or <see langword="null"/> for both.</param>
    /// <returns>The uses; enumeration is lazy.</returns>
    internal static IEnumerable<HyperlinkUse> OfShape(Shape shape, HyperlinkTrigger? trigger)
    {
        if (Wants(trigger, HyperlinkTrigger.Click) && shape.ClickAction is { } click)
        {
            yield return new HyperlinkUse(shape, HyperlinkTrigger.Click, click);
        }

        if (Wants(trigger, HyperlinkTrigger.Hover) && shape.HoverAction is { } hover)
        {
            yield return new HyperlinkUse(shape, HyperlinkTrigger.Hover, hover);
        }

        if (shape is ITextBodyOwner { TextBody: { } body })
        {
            foreach (HyperlinkUse use in OfTextBody(body, trigger))
            {
                yield return use;
            }
        }

        // The text of a table is in its cells, the continuation cells of merged areas included: their links are links of the model (FR-DOM-225).
        if (shape is Table table)
        {
            foreach (TableCell cell in TableText.CellsWithText(table, includeContinuations: true))
            {
                foreach (HyperlinkUse use in OfTextBody(cell.TextBody!, trigger))
                {
                    yield return use;
                }
            }
        }
    }

    /// <summary>
    /// Returns the uses of the text of <paramref name="body"/>: for each paragraph the click and hover link of each run, text field
    /// and line break in document order, then those of its end-of-paragraph properties. Equations and preserved items hold none.
    /// </summary>
    /// <param name="body">The text body.</param>
    /// <param name="trigger">The trigger to keep, or <see langword="null"/> for both.</param>
    /// <returns>The uses; enumeration is lazy.</returns>
    internal static IEnumerable<HyperlinkUse> OfTextBody(TextBody body, HyperlinkTrigger? trigger)
    {
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            foreach (InlineItem item in paragraph.Items)
            {
                RunProperties? properties = GetProperties(item);
                if (properties is null || !HasLink(properties))
                {
                    continue;
                }

                foreach (HyperlinkUse use in OfProperties(item, properties, trigger))
                {
                    yield return use;
                }
            }

            if (HasLink(paragraph.EndProperties))
            {
                foreach (HyperlinkUse use in OfProperties(paragraph, paragraph.EndProperties, trigger))
                {
                    yield return use;
                }
            }
        }
    }

    /// <summary>
    /// Stores <paramref name="value"/> in the slot of <paramref name="container"/> for <paramref name="trigger"/>, as one change of
    /// the node that owns the slot, and nothing when the slot already holds an equal value.
    /// </summary>
    /// <param name="container">A shape, run, text field, line break or paragraph.</param>
    /// <param name="trigger">The slot to set.</param>
    /// <param name="value">The link, or <see langword="null"/> to clear the slot.</param>
    /// <exception cref="ArgumentException"><paramref name="container"/> is not a node that holds hyperlinks.</exception>
    internal static void SetSlot(ModelNode container, HyperlinkTrigger trigger, Hyperlink? value)
    {
        switch (container)
        {
            case Shape shape:
                if (trigger == HyperlinkTrigger.Click)
                {
                    shape.ClickAction = value;
                }
                else
                {
                    shape.HoverAction = value;
                }

                break;
            case Run run:
                SetProperties(run.Properties, trigger, value);
                break;
            case TextField field:
                SetProperties(field.Properties, trigger, value);
                break;
            case LineBreak lineBreak:
                SetProperties(lineBreak.Properties, trigger, value);
                break;
            case Paragraph paragraph:
                SetProperties(paragraph.EndProperties, trigger, value);
                break;
            default:
                throw new ArgumentException(container.DiagnosticName + " holds no hyperlinks.", nameof(container));
        }
    }

    /// <summary>Formats the canonical element reference of a node that holds hyperlinks (spec 38 section 4.1), or <see langword="null"/> when it has no address.</summary>
    /// <param name="container">A shape, run, text field, line break or paragraph.</param>
    /// <returns>The reference, for example <c>slide:257/shape:4/text/para:1/run:2</c>.</returns>
    internal static string? FormatRef(ModelNode container)
    {
        ArgumentNullException.ThrowIfNull(container);
        switch (container)
        {
            case Shape shape:
                return FormatShape(shape);
            case Paragraph paragraph:
                return FormatParagraph(paragraph);
            case InlineItem item when item.Paragraph is { } owner:
                return FormatItem(owner, item);
            default:
                return null;
        }
    }

    private static string? FormatItem(Paragraph owner, InlineItem item)
    {
        string? paragraphRef = FormatParagraph(owner);
        int index = IndexOf(owner.Items, item);
        return paragraphRef is null || index < 0 ? null : paragraphRef + "/run:" + index.ToString(CultureInfo.InvariantCulture);
    }

    private static string? FormatShape(Shape shape)
    {
        if (shape.Tree?.Parent is not SlideBase page || FormatScope(page) is not { } scope || !shape.HasId)
        {
            return null;
        }

        return scope + "/shape:" + shape.Id.ToString(CultureInfo.InvariantCulture);
    }

    private static string? FormatParagraph(Paragraph paragraph)
    {
        if (paragraph.Body is not { } body || FormatTextOwner(body.Owner) is not { } ownerRef)
        {
            return null;
        }

        int index = IndexOf(body.Paragraphs, paragraph);
        return index < 0 ? null : ownerRef + "/text/para:" + index.ToString(CultureInfo.InvariantCulture);
    }

    // The ref of the shape or table cell that holds a text body; a continuation cell of a merged area has none (spec 13 section 12.2).
    private static string? FormatTextOwner(ModelNode? owner)
    {
        switch (owner)
        {
            case Shape shape:
                return FormatShape(shape);
            case TableCell { Parent.Parent: Table table } cell when ReferenceEquals(cell.MergeOrigin, cell):
                return FormatShape(table) is { } tableRef
                    ? tableRef + "/cell:r" + cell.RowIndex.ToString(CultureInfo.InvariantCulture) + "c" + cell.ColumnIndex.ToString(CultureInfo.InvariantCulture)
                    : null;
            default:
                return null;
        }
    }

    // The scope step of a page. A notes slide is addressed by the ID of the slide it belongs to, which the model does not hold yet.
    private static string? FormatScope(SlideBase page)
    {
        return page switch
        {
            Slide { Id: not 0 } slide => "slide:" + slide.Id.ToString(CultureInfo.InvariantCulture),
            SlideLayout { Id: not 0 } layout => "layout:" + layout.Id.ToString(CultureInfo.InvariantCulture),
            SlideMaster { Id: not 0 } master => "master:" + master.Id.ToString(CultureInfo.InvariantCulture),
            NotesMaster => "notesMaster",
            HandoutMaster => "handoutMaster",
            _ => null,
        };
    }

    private static int IndexOf<T>(IReadOnlyList<T> list, T item)
        where T : class
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (ReferenceEquals(list[i], item))
            {
                return i;
            }
        }

        return -1;
    }

    private static bool Wants(HyperlinkTrigger? filter, HyperlinkTrigger trigger)
    {
        return filter is null || filter == trigger;
    }

    // Asked before OfProperties, whose enumerator is worth allocating only for the few runs with a link: every shape with text passes here when it is inserted.
    // Whether OfTextBody finds anything, without enumerators.
    internal static bool HasLink(TextBody body)
    {
        IReadOnlyList<Paragraph> paragraphs = body.Paragraphs;
        for (int i = 0; i < paragraphs.Count; i++)
        {
            Paragraph paragraph = paragraphs[i];
            for (int j = 0; j < paragraph.Items.Count; j++)
            {
                RunProperties? properties = GetProperties(paragraph.Items[j]);
                if (properties is not null && HasLink(properties))
                {
                    return true;
                }
            }

            if (HasLink(paragraph.EndProperties))
            {
                return true;
            }
        }

        return false;
    }

    private static RunProperties? GetProperties(InlineItem item)
    {
        return item switch
        {
            Run run => run.Properties,
            TextField field => field.Properties,
            LineBreak lineBreak => lineBreak.Properties,
            _ => null,
        };
    }

    private static bool HasLink(RunProperties properties)
    {
        return properties.ClickHyperlink is not null || properties.HoverHyperlink is not null;
    }

    private static IEnumerable<HyperlinkUse> OfProperties(ModelNode container, RunProperties properties, HyperlinkTrigger? trigger)
    {
        if (Wants(trigger, HyperlinkTrigger.Click) && properties.ClickHyperlink is { } click)
        {
            yield return new HyperlinkUse(container, HyperlinkTrigger.Click, click);
        }

        if (Wants(trigger, HyperlinkTrigger.Hover) && properties.HoverHyperlink is { } hover)
        {
            yield return new HyperlinkUse(container, HyperlinkTrigger.Hover, hover);
        }
    }

    private static void SetProperties(RunProperties properties, HyperlinkTrigger trigger, Hyperlink? value)
    {
        if (trigger == HyperlinkTrigger.Click)
        {
            properties.ClickHyperlink = value;
        }
        else
        {
            properties.HoverHyperlink = value;
        }
    }

    private IEnumerable<HyperlinkUse> Enumerate(HyperlinkTrigger? trigger)
    {
        return _page is not null ? OfPage(_page, trigger) : OfPresentation(_presentation!, trigger);
    }
}
