// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.Export.Pdf.Writer;

namespace PowerSharp.Export.Pdf.Navigation;

/// <summary>One item of the outline.</summary>
/// <param name="Title">The title.</param>
/// <param name="Page">The zero-based index of the page it opens.</param>
/// <param name="Children">The items under it.</param>
internal sealed record OutlineItem(string Title, int Page, IReadOnlyList<OutlineItem> Children);

/// <summary>The document outline (spec 27 FR-PDF-250 to FR-PDF-253): the slides, under their sections when the options ask for it.</summary>
internal static class OutlineBuilder
{
    /// <summary>The most characters of a title.</summary>
    public const int MaxTitleLength = 255;

    /// <summary>Gets the items of the exported slides.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="slides">The zero-based indices of the exported slides, in the order of the file.</param>
    /// <param name="destinations">The pages that show the slides.</param>
    /// <param name="mode">What the outline lists.</param>
    /// <param name="fallbackTitle">The title of a slide without one, formatted with its number.</param>
    /// <returns>The top-level items.</returns>
    public static IReadOnlyList<OutlineItem> Build(
        Presentation presentation, IReadOnlyList<int> slides, DestinationResolver destinations, PdfOutlineMode mode, string fallbackTitle)
    {
        if (mode == PdfOutlineMode.None)
        {
            return [];
        }

        var items = new List<(Slide Slide, OutlineItem Item)>();
        var seen = new HashSet<int>();
        foreach (int index in slides)
        {
            if (seen.Add(index) && destinations.TryGetPage(index, out int page))
            {
                Slide slide = presentation.Slides[index];
                items.Add((slide, new OutlineItem(Title(slide.GetTitle(), slide.Number, fallbackTitle), page, [])));
            }
        }

        if (mode != PdfOutlineMode.SectionsAndSlides || presentation.Sections.Count == 0)
        {
            return [.. items.Select(static entry => entry.Item)];
        }

        var outline = new List<OutlineItem>();
        var placed = new HashSet<Slide>();
        foreach (Section section in presentation.Sections)
        {
            var members = new HashSet<Slide>(section.Slides);
            OutlineItem[] children = [.. items.Where(entry => members.Contains(entry.Slide) && placed.Add(entry.Slide)).Select(static entry => entry.Item)];
            if (children.Length > 0)
            {
                outline.Add(new OutlineItem(Clean(section.Name), children[0].Page, children));
            }
        }

        // A damaged file can have slides outside every section; they stay reachable.
        outline.AddRange(items.Where(entry => !placed.Contains(entry.Slide)).Select(static entry => entry.Item));
        return outline;
    }

    /// <summary>Gets the title of the item of a slide.</summary>
    /// <param name="title">The title text of the slide, or <see langword="null"/>.</param>
    /// <param name="number">The number of the slide.</param>
    /// <param name="fallbackTitle">The format of the title of a slide without one.</param>
    /// <returns>The title.</returns>
    public static string Title(string? title, int number, string fallbackTitle)
    {
        string text = Clean(title ?? "");
        if (text.Length > 0)
        {
            return text;
        }

        try
        {
            return Clean(string.Format(CultureInfo.InvariantCulture, fallbackTitle, number));
        }
        catch (FormatException)
        {
            // The text of the option is not a format of one number; it is the title then.
            return Clean(fallbackTitle);
        }
    }

    /// <summary>Writes the outline dictionary and its items.</summary>
    /// <param name="objects">The object layer.</param>
    /// <param name="items">The top-level items; at least one.</param>
    /// <param name="pageObject">Gets the object number of a page.</param>
    /// <param name="open">Whether the items with children are open.</param>
    /// <returns>The object number of the outline dictionary.</returns>
    public static int Write(PdfObjectWriter objects, IReadOnlyList<OutlineItem> items, Func<int, int> pageObject, bool open)
    {
        int root = objects.AllocateObjectNumber();
        int[] numbers = Allocate(objects, items);
        WriteItems(objects, items, numbers, root, pageObject, open);
        PdfValueWriter values = objects.BeginObject(root);
        values.BeginDictionary();
        values.WriteName("Type"u8);
        values.WriteName("Outlines"u8);
        values.WriteName("First"u8);
        values.WriteReference(numbers[0]);
        values.WriteName("Last"u8);
        values.WriteReference(numbers[^1]);
        values.WriteName("Count"u8);
        values.WriteInteger(items.Count + (open ? items.Sum(static item => item.Children.Count) : 0));
        values.EndDictionary();
        objects.EndObject();
        return root;
    }

    private static int[] Allocate(PdfObjectWriter objects, IReadOnlyList<OutlineItem> items)
    {
        int[] numbers = new int[items.Count];
        for (int i = 0; i < numbers.Length; i++)
        {
            numbers[i] = objects.AllocateObjectNumber();
        }

        return numbers;
    }

    private static void WriteItems(PdfObjectWriter objects, IReadOnlyList<OutlineItem> items, int[] numbers, int parent, Func<int, int> pageObject, bool open)
    {
        for (int i = 0; i < items.Count; i++)
        {
            OutlineItem item = items[i];
            int[] children = Allocate(objects, item.Children);
            if (children.Length > 0)
            {
                WriteItems(objects, item.Children, children, numbers[i], pageObject, open);
            }

            PdfValueWriter values = objects.BeginObject(numbers[i]);
            values.BeginDictionary();
            values.WriteName("Title"u8);
            values.WriteTextString(item.Title);
            values.WriteName("Parent"u8);
            values.WriteReference(parent);
            if (i > 0)
            {
                values.WriteName("Prev"u8);
                values.WriteReference(numbers[i - 1]);
            }

            if (i < items.Count - 1)
            {
                values.WriteName("Next"u8);
                values.WriteReference(numbers[i + 1]);
            }

            if (children.Length > 0)
            {
                values.WriteName("First"u8);
                values.WriteReference(children[0]);
                values.WriteName("Last"u8);
                values.WriteReference(children[^1]);
                values.WriteName("Count"u8);
                values.WriteInteger(open ? children.Length : -children.Length);
            }

            values.WriteName("Dest"u8);
            DestinationResolver.WriteFit(values, pageObject(item.Page));
            values.EndDictionary();
            objects.EndObject();
        }
    }

    // Line breaks, soft breaks and tabs become one space; then the length limit, without splitting a surrogate pair.
    private static string Clean(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (char character in text)
        {
            bool isBreak = character is '\r' or '\n' or '\t' or '\v' or '\f' or '\u0085' or '\u2028' or '\u2029';
            if (!isBreak)
            {
                result.Append(character);
            }
            else if (result.Length > 0 && result[^1] != ' ')
            {
                result.Append(' ');
            }
        }

        string title = result.ToString().Trim();
        if (title.Length > MaxTitleLength)
        {
            title = title[..(char.IsHighSurrogate(title[MaxTitleLength - 1]) ? MaxTitleLength - 1 : MaxTitleLength)].TrimEnd();
        }

        return title;
    }
}
