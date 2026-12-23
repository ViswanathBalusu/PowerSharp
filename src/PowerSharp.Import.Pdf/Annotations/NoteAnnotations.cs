// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Conversion;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Import.Pdf.Annotations;

/// <summary>A note on a page.</summary>
/// <param name="Author">The author; empty when the file names none.</param>
/// <param name="Text">The text.</param>
/// <param name="Modified">When it was changed last, or <see langword="null"/>.</param>
/// <param name="Position">Its corner at the top left in page space, or <see langword="null"/>.</param>
/// <param name="Replies">The replies in the order of the page; those to replies are among them, as comments have one level.</param>
internal sealed record PdfNote(string Author, string Text, DateTimeOffset? Modified, PdfRectangle? Position, IReadOnlyList<PdfNote> Replies);

/// <summary>Reads text annotations, the sticky notes, and makes comments of them (ISO 32000-2 section 12.5.6.4, spec 31 FR-IMP-265, T31.22.02).</summary>
internal static class NoteAnnotations
{
    private const int HiddenFlag = 1 << 1;
    private const int NoViewFlag = 1 << 5;
    private const string Unknown = "Unknown";

    /// <summary>Reads the notes of a page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="store">The store of the document.</param>
    /// <returns>The notes that are no replies, in the order of the page.</returns>
    public static IReadOnlyList<PdfNote> Read(PdfPage page, PdfObjectStore store)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(store);
        if (store.Resolve(page.Dictionary.Get("Annots"u8)) is not PdfArray list)
        {
            return [];
        }

        List<(PdfReference? Reference, PdfDictionary Dictionary)> notes = [];
        Dictionary<PdfReference, PdfDictionary> known = [];
        for (int i = 0; i < list.Count; i++)
        {
            store.Guard.Tick();
            if (store.Resolve(list[i]) is not PdfDictionary annotation || store.Resolve(annotation.Get("Subtype"u8)).AsName()?.Equals("Text"u8) != true
                || (list[i] is PdfReference reference && !known.TryAdd(reference, annotation)))
            {
                continue;
            }

            // Reviews are stored as replies that say "Accepted"; they are no comments.
            if (store.Resolve(annotation.Get("StateModel"u8)).IsNull && store.Resolve(annotation.Get("State"u8)).IsNull)
            {
                notes.Add((list[i]?.AsReference(), annotation));
            }
        }

        Dictionary<PdfReference, PdfReference> roots = [];
        Dictionary<PdfReference, List<PdfNote>> replies = [];
        List<(PdfDictionary Dictionary, List<PdfNote> Replies)> threads = [];
        List<(PdfReference Root, PdfDictionary Dictionary)> answers = [];
        foreach ((PdfReference? reference, PdfDictionary dictionary) in notes)
        {
            PdfReference? root = reference is null ? FindParent(dictionary) is { } parent ? FindRoot(parent) : null : FindRoot(reference);
            if (root is null || root.Equals(reference))
            {
                List<PdfNote> own = [];
                threads.Add((dictionary, own));
                if (reference is not null)
                {
                    replies.Add(reference, own);
                }
            }
            else
            {
                answers.Add((root, dictionary));
            }
        }

        foreach ((PdfReference root, PdfDictionary dictionary) in answers)
        {
            // Viewers hide the replies themselves and show them with the note.
            if (Create(dictionary, []) is { Text.Length: > 0 } reply && replies.TryGetValue(root, out List<PdfNote>? thread))
            {
                thread.Add(reply);
            }
        }

        return [.. threads.Where(thread => !IsHidden(thread.Dictionary)).Select(thread => Create(thread.Dictionary, thread.Replies))
            .Where(static note => note.Text.Length != 0 || note.Replies.Count != 0)];

        PdfNote Create(PdfDictionary dictionary, List<PdfNote> thread)
        {
            return new PdfNote(
                Text(dictionary.Get("T"u8)),
                Text(dictionary.Get("Contents"u8)),
                store.Resolve(dictionary.Get("M"u8)).AsString() is { } date ? PdfDate.Parse(date, store.Guard.Aggregator)?.Value : null,
                PdfRectangle.Read(dictionary.Get("Rect"u8), store.Resolve),
                thread);
        }

        bool IsHidden(PdfDictionary dictionary)
        {
            return ((store.Resolve(dictionary.Get("F"u8)).AsInteger() ?? 0) & (HiddenFlag | NoViewFlag)) != 0;
        }

        string Text(PdfObject? value)
        {
            string? text = store.Resolve(value).AsString() is { } found ? PdfTextString.Decode(found, store.Guard.Aggregator).Text : null;
            return PdfImportRun.Clean(text?.ReplaceLineEndings("\n"))?.Trim() ?? string.Empty;
        }

        // A note with /RT /Group belongs to a group of annotations and is no reply.
        PdfReference? FindParent(PdfDictionary dictionary)
        {
            return store.Resolve(dictionary.Get("RT"u8)).AsName()?.Equals("Group"u8) != true && dictionary.Get("IRT"u8)?.AsReference() is { } parent && known.ContainsKey(parent) ? parent : null;
        }

        // Every note is walked over once: what the chain leads to is known afterwards.
        PdfReference FindRoot(PdfReference start)
        {
            List<PdfReference> chain = [];
            HashSet<PdfReference> visited = [];
            PdfReference current = start;
            PdfReference? result;
            while (!roots.TryGetValue(current, out result))
            {
                store.Guard.Tick();
                if (!visited.Add(current))
                {
                    store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
                    result = current;
                    break;
                }

                chain.Add(current);
                if (FindParent(known[current]) is not { } parent)
                {
                    result = current;
                    break;
                }

                current = parent;
            }

            chain.ForEach(note => roots[note] = result);
            return result;
        }
    }

    /// <summary>Adds comments to a slide.</summary>
    /// <param name="target">The presentation.</param>
    /// <param name="slide">The slide.</param>
    /// <param name="notes">The notes.</param>
    /// <param name="toSlide">The matrix from the page to the slide in points.</param>
    public static void Add(Presentation target, Slide slide, IReadOnlyList<PdfNote> notes, PdfMatrix toSlide)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(slide);
        ArgumentNullException.ThrowIfNull(notes);
        foreach (PdfNote note in notes)
        {
            Point2D? position = null;
            if (note.Position is { } rectangle)
            {
                PdfRectangle box = toSlide.TransformBounds(rectangle);
                position = new Point2D(PageToSlideTransform.ToEmu(box.X0), PageToSlideTransform.ToEmu(box.Y0));
            }

            Comment comment = slide.Comments.Add(FindAuthor(note.Author), note.Text, new CommentOptions { Storage = CommentStorage.Modern, Created = note.Modified, Position = position });
            foreach (PdfNote reply in note.Replies)
            {
                _ = comment.AddReply(FindAuthor(reply.Author), reply.Text, reply.Modified);
            }
        }

        CommentAuthor FindAuthor(string name)
        {
            name = name.Length == 0 ? Unknown : name;
            string initials = string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(3).Select(static word => word.EnumerateRunes().First().ToString()));
            return target.CommentAuthors.FindByName(name) ?? target.CommentAuthors.Add(name, initials.ToUpperInvariant());
        }
    }
}
