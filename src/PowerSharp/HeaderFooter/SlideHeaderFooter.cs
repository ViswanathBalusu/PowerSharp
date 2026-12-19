// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp;

/// <summary>
/// The date, footer, slide-number and header items of a slide or a notes slide, as PowerPoint's Header and Footer dialog shows them (spec 07 sections 4.7 and 6.2,
/// FR-DOM-121, FR-DOM-122, FR-DOM-126), reached through <see cref="Slide.HeaderFooter"/> and <see cref="NotesSlide.HeaderFooter"/>. The object is a view of the page and holds no
/// state of its own: it reads and edits the page's shape tree.
/// </summary>
/// <remarks>
/// <para>
/// <b>Visibility is presence.</b> An item is visible when the page's shape tree holds a placeholder of its type (<see cref="PlaceholderType.DateTime"/>,
/// <see cref="PlaceholderType.Footer"/>, <see cref="PlaceholderType.SlideNumber"/> or <see cref="PlaceholderType.Header"/>) at any depth (FR-DOM-121); there is no flag
/// to keep in step with it. Reading the visibility records nothing.
/// </para>
/// <para>
/// <b>Showing an item.</b> <c>SetXxxVisible(true)</c> on a page that does not show the item copies the placeholder of that type from the layout of a slide, or from its master
/// when the layout has none; a notes slide copies it from the notes master (spec 07 section 6.2 step 3). The copy has the same <c>p:ph</c> (type, index, orientation and size;
/// <see cref="Placeholder.HasCustomPrompt"/> is not carried, because a slide's placeholder holds content rather than a prompt) and no declared transform, so it inherits its frame
/// (FR-DOM-122); the lock flags and the text of the source come with it: runs, line breaks and fields such as <c>slidenum</c> and <c>datetime</c>, each field with a new GUID of the
/// presentation's deterministic generator, without the source's paragraph formatting, body properties or list style, which a placeholder on a slide inherits. The shape gets an ID
/// of the page's shape tree and, as PowerPoint names the shapes it adds, the source's name with its trailing number replaced by the new ID less one (<c>Footer Placeholder 4</c> on a
/// layout becomes <c>Footer Placeholder 5</c> as the shape with ID 6); a name without a trailing number is kept. Showing an item the page already shows changes nothing. It throws
/// <see cref="InvalidOperationException"/> when no page offers the item, before anything is changed.
/// </para>
/// <para>
/// <b>Hiding an item</b> deletes every placeholder of its type from the page (FR-DOM-122); hiding an item the page does not show changes nothing. Showing and hiding are each one
/// change of the presentation, and so one undo step.
/// </para>
/// <para>
/// <b>Header items</b> exist on notes slides only (FR-DOM-126). <see cref="IsHeaderVisible"/> and <see cref="SetHeaderVisible"/> throw <see cref="InvalidOperationException"/> on a
/// slide.
/// </para>
/// <para>
/// <b>Limits of the current model.</b> A slide has no link to its layout yet (T07.09.01), so <c>SetXxxVisible(true)</c> on a slide throws until it has one, and the slide's
/// visibility and hiding work. The shape types that carry a text body (<c>TextBody</c> of a text shape, chapter 11) are not yet on <see cref="AutoShape"/>, so a copy of an
/// <see cref="AutoShape"/> placeholder takes no text with it; both limits end with those tasks without a change to this type.
/// </para>
/// </remarks>
public sealed class SlideHeaderFooter
{
    private readonly SlideBase _page;
    private readonly HeaderFooterSeams _seams;

    /// <summary>Initializes the view of a page.</summary>
    /// <param name="page">A slide or a notes slide.</param>
    /// <param name="seams">What the view needs that the model does not provide yet, or <see langword="null"/> for <see cref="HeaderFooterSeams.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="page"/> is not a slide or a notes slide.</exception>
    internal SlideHeaderFooter(SlideBase page, HeaderFooterSeams? seams = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (page is not (Slide or NotesSlide))
        {
            throw new ArgumentException(
                "Header and footer items are viewed on a slide or a notes slide; " + page.DiagnosticName + " holds its flags in HeaderFooter.", nameof(page));
        }

        _page = page;
        _seams = seams ?? HeaderFooterSeams.Default;
    }

    /// <summary>Gets a value indicating whether the page has a footer placeholder (FR-DOM-121).</summary>
    public bool IsFooterVisible => Find(PlaceholderType.Footer).Count > 0;

    /// <summary>Gets a value indicating whether the page has a slide-number placeholder (FR-DOM-121).</summary>
    public bool IsSlideNumberVisible => Find(PlaceholderType.SlideNumber).Count > 0;

    /// <summary>Gets a value indicating whether the page has a date-and-time placeholder (FR-DOM-121).</summary>
    public bool IsDateTimeVisible => Find(PlaceholderType.DateTime).Count > 0;

    /// <summary>Gets a value indicating whether the notes slide has a header placeholder (FR-DOM-121, FR-DOM-126).</summary>
    /// <exception cref="InvalidOperationException">The page is a slide, which has no header item.</exception>
    public bool IsHeaderVisible
    {
        get
        {
            RequireHeaderSupport();
            return Find(PlaceholderType.Header).Count > 0;
        }
    }

    /// <summary>Shows or hides the footer: copies the footer placeholder from the layout or the master, or deletes it (spec 07 section 6.2 step 3, FR-DOM-122).</summary>
    /// <param name="visible"><see langword="true"/> to show the item, <see langword="false"/> to hide it.</param>
    /// <exception cref="InvalidOperationException">The item is to be shown and neither the layout nor the master of the page has one, or it is a slide without a layout.</exception>
    public void SetFooterVisible(bool visible)
    {
        SetVisible(PlaceholderType.Footer, visible);
    }

    /// <summary>Shows or hides the slide number: copies the slide-number placeholder from the layout or the master, or deletes it (FR-DOM-122).</summary>
    /// <param name="visible"><see langword="true"/> to show the item, <see langword="false"/> to hide it.</param>
    /// <exception cref="InvalidOperationException">The item is to be shown and neither the layout nor the master of the page has one, or it is a slide without a layout.</exception>
    public void SetSlideNumberVisible(bool visible)
    {
        SetVisible(PlaceholderType.SlideNumber, visible);
    }

    /// <summary>Shows or hides the date and time: copies the date placeholder from the layout or the master, or deletes it (FR-DOM-122).</summary>
    /// <param name="visible"><see langword="true"/> to show the item, <see langword="false"/> to hide it.</param>
    /// <exception cref="InvalidOperationException">The item is to be shown and neither the layout nor the master of the page has one, or it is a slide without a layout.</exception>
    public void SetDateTimeVisible(bool visible)
    {
        SetVisible(PlaceholderType.DateTime, visible);
    }

    /// <summary>Shows or hides the header of a notes slide: copies the header placeholder from the notes master, or deletes it (FR-DOM-122, FR-DOM-126).</summary>
    /// <param name="visible"><see langword="true"/> to show the item, <see langword="false"/> to hide it.</param>
    /// <exception cref="InvalidOperationException">The page is a slide, which has no header item; or the item is to be shown and the notes master has none.</exception>
    public void SetHeaderVisible(bool visible)
    {
        RequireHeaderSupport();
        SetVisible(PlaceholderType.Header, visible);
    }

    private void RequireHeaderSupport()
    {
        if (_page is not NotesSlide)
        {
            throw new InvalidOperationException(
                "Header items are supported on notes slides only; " + _page.DiagnosticName + " is a slide. Use Notes.HeaderFooter of the slide.");
        }
    }

    // The placeholders of a type on the page, at any depth, in paint order.
    private List<Shape> Find(PlaceholderType type)
    {
        return HeaderFooterItems.Find(_page, type);
    }

    private void SetVisible(PlaceholderType type, bool visible)
    {
        List<Shape> present = Find(type);
        if (visible)
        {
            if (present.Count == 0)
            {
                Show(type);
            }

            return;
        }

        if (present.Count > 0)
        {
            Hide(present);
        }
    }

    // Copies the item from its source onto the page as one change. Everything that can fail is checked before the first mutation.
    private void Show(PlaceholderType type)
    {
        Shape source = HeaderFooterItems.FindSource(_page, type, _seams)
            ?? throw new InvalidOperationException(HeaderFooterItems.DescribeMissingSource(_page, type, _seams));
        Shape copy = _seams.CreateCopy(source)
            ?? throw new InvalidOperationException(
                "The " + HeaderFooterItems.DisplayName(type) + " placeholder of " + source.FindAncestor<SlideBase>()?.DiagnosticName
                + " is a " + source.Kind.ToString() + ", which cannot be copied onto a page.");
        using var batch = ChangeBatch.Begin(_page);
        copy.Placeholder = (source.Placeholder ?? new Placeholder(type)) with { HasCustomPrompt = false };
        copy.Locks = source.Locks & copy.SupportedLocks;
        _page.Shapes.Shapes.Add(copy);
        copy.Name = HeaderFooterItems.NameOfCopy(source.Name, type, copy.Id);
        HeaderFooterItems.CopyText(source, copy);
    }

    private void Hide(List<Shape> present)
    {
        using var batch = ChangeBatch.Begin(_page);
        foreach (Shape shape in present)
        {
            _ = shape.ParentCollection?.Remove(shape);
        }
    }
}

/// <summary>
/// What <see cref="SlideHeaderFooter"/> needs that the model does not provide yet, as one place to change when it does: the layout of a slide (T07.09.01) and the creation of a
/// shape like another one (the clone of chapter 09). Tests supply their own.
/// </summary>
internal sealed class HeaderFooterSeams
{
    /// <summary>Initializes the seams.</summary>
    /// <param name="layoutOf">Gives the layout that a slide is bound to, or <see langword="null"/> when it has none.</param>
    /// <param name="createCopy">Creates a detached shape of the kind of its argument, or <see langword="null"/> for a kind that cannot be copied.</param>
    internal HeaderFooterSeams(Func<Slide, SlideLayout?> layoutOf, Func<Shape, Shape?> createCopy)
    {
        ArgumentNullException.ThrowIfNull(layoutOf);
        ArgumentNullException.ThrowIfNull(createCopy);
        LayoutOf = layoutOf;
        CreateCopy = createCopy;
    }

    /// <summary>
    /// Gets the seams of the model. A slide has no layout in the model yet: when T07.09.01 gives <see cref="Slide"/> its layout, return it from <see cref="LayoutOf"/> here, and
    /// <c>PlaceholderMatcher.FindCounterpart</c> and <c>PageThemeOverride.FindInherited</c>, which wait for the same link, can be changed with it.
    /// </summary>
    internal static HeaderFooterSeams Default { get; } = new(static _ => null, static source => source is AutoShape ? new AutoShape() : null);

    /// <summary>Gets the function that gives the layout of a slide.</summary>
    internal Func<Slide, SlideLayout?> LayoutOf { get; }

    /// <summary>Gets the function that creates an empty shape of the kind of its argument.</summary>
    internal Func<Shape, Shape?> CreateCopy { get; }
}

/// <summary>The lookups and the copy behind <see cref="SlideHeaderFooter"/> (spec 07 section 6.2).</summary>
internal static class HeaderFooterItems
{
    /// <summary>Returns the placeholders of a type on a page, at any depth, in paint order.</summary>
    /// <param name="page">The page.</param>
    /// <param name="type">The placeholder type of the item.</param>
    /// <returns>The shapes; empty when there are none.</returns>
    internal static List<Shape> Find(SlideBase page, PlaceholderType type)
    {
        var found = new List<Shape>();
        foreach (Shape shape in page.Shapes.Descendants())
        {
            if (shape.Placeholder is { } marker && marker.Type == type)
            {
                found.Add(shape);
            }
        }

        return found;
    }

    /// <summary>
    /// Finds the placeholder to copy when an item is shown (spec 07 section 6.2 step 3): on the layout of a slide, otherwise on its master; on the notes master for a notes slide.
    /// </summary>
    /// <param name="page">The slide or notes slide.</param>
    /// <param name="type">The placeholder type of the item.</param>
    /// <param name="seams">The seams of the model.</param>
    /// <returns>The first such placeholder in paint order, or <see langword="null"/> when no page offers one.</returns>
    internal static Shape? FindSource(SlideBase page, PlaceholderType type, HeaderFooterSeams seams)
    {
        foreach (SlideBase candidate in Sources(page, seams))
        {
            List<Shape> found = Find(candidate, type);
            if (found.Count > 0)
            {
                return found[0];
            }
        }

        return null;
    }

    /// <summary>Describes why <see cref="FindSource"/> found nothing, for the exception.</summary>
    /// <param name="page">The slide or notes slide.</param>
    /// <param name="type">The placeholder type of the item.</param>
    /// <param name="seams">The seams of the model.</param>
    /// <returns>The message.</returns>
    internal static string DescribeMissingSource(SlideBase page, PlaceholderType type, HeaderFooterSeams seams)
    {
        string item = DisplayName(type);
        if (page is Slide slide)
        {
            return seams.LayoutOf(slide) is null
                ? page.DiagnosticName + " has no layout, so there is no " + item + " placeholder to copy onto it."
                : "Neither the layout nor the master of " + page.DiagnosticName + " has a " + item + " placeholder to copy onto it.";
        }

        return page.HomePresentation.NotesMaster is null
            ? "The presentation has no notes master, so there is no " + item + " placeholder to copy onto " + page.DiagnosticName + "."
            : "The notes master has no " + item + " placeholder to copy onto " + page.DiagnosticName + ".";
    }

    /// <summary>Returns the name that PowerPoint shows for an item: <c>Footer Placeholder</c> and so on.</summary>
    /// <param name="type">The placeholder type of the item.</param>
    /// <returns>The name, without a number.</returns>
    internal static string DisplayName(PlaceholderType type)
    {
        return type switch
        {
            PlaceholderType.DateTime => "Date Placeholder",
            PlaceholderType.Footer => "Footer Placeholder",
            PlaceholderType.SlideNumber => "Slide Number Placeholder",
            PlaceholderType.Header => "Header Placeholder",
            _ => "Placeholder",
        };
    }

    /// <summary>
    /// Gives the name of the copy of an item: the name of the source with its trailing number replaced by the ID of the copy less one, which is how PowerPoint numbers the shapes it
    /// names; a source name without a trailing number is kept, and an empty one is replaced by the display name of the item with a number.
    /// </summary>
    /// <param name="sourceName">The name of the source placeholder.</param>
    /// <param name="type">The placeholder type of the item.</param>
    /// <param name="id">The ID that the copy got in its tree.</param>
    /// <returns>The name.</returns>
    internal static string NameOfCopy(string sourceName, PlaceholderType type, uint id)
    {
        string number = (id > 0 ? id - 1 : 0).ToString(CultureInfo.InvariantCulture);
        if (sourceName.Length == 0)
        {
            return DisplayName(type) + " " + number;
        }

        int space = sourceName.LastIndexOf(' ');
        if (space > 0 && space < sourceName.Length - 1 && IsDigits(sourceName, space + 1))
        {
            return sourceName[..space] + " " + number;
        }

        return sourceName;
    }

    /// <summary>
    /// Copies the text of a source placeholder into a copy that has none: the runs, line breaks and fields of each paragraph, with copies of their run properties. A field gets a new
    /// GUID. Paragraph properties, body properties and the list style stay with the source. Nothing is copied when either shape has no text body to hold or give it.
    /// </summary>
    /// <param name="source">The source placeholder.</param>
    /// <param name="copy">The copy, attached to its page.</param>
    internal static void CopyText(Shape source, Shape copy)
    {
        if (source is not ITextBodyOwner { TextBody: { } from } || copy is not ITextBodyOwner owner)
        {
            return;
        }

        TextBody to = TextBodyOwner.Ensure(owner);
        for (int i = 0; i < from.Paragraphs.Count; i++)
        {
            Paragraph destination = i == 0 ? to.Paragraphs[0] : to.AddParagraph();
            foreach (InlineItem item in from.Paragraphs[i].Items)
            {
                switch (item)
                {
                    case Run run:
                        _ = destination.AppendRun(run.Text, run.Properties);
                        break;
                    case LineBreak lineBreak:
                        _ = destination.AppendLineBreak(lineBreak.Properties);
                        break;
                    case TextField field:
                        TextField copied = destination.AppendField(field.Type, field.Properties);
                        copied.CachedText = field.CachedText;
                        break;
                    default:
                        break;
                }
            }
        }
    }

    // The pages that can offer an item, strongest first.
    private static IEnumerable<SlideBase> Sources(SlideBase page, HeaderFooterSeams seams)
    {
        if (page is Slide slide)
        {
            if (seams.LayoutOf(slide) is { } layout)
            {
                yield return layout;
                if (layout.Master is { } master)
                {
                    yield return master;
                }
            }
        }
        else if (page.HomePresentation.NotesMaster is { } notesMaster)
        {
            yield return notesMaster;
        }
    }

    private static bool IsDigits(string text, int start)
    {
        for (int i = start; i < text.Length; i++)
        {
            if (text[i] is < '0' or > '9')
            {
                return false;
            }
        }

        return true;
    }
}
