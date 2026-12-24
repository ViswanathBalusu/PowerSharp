// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Localization;

/// <summary>
/// Applies the targets of an XLIFF document to the deck it was exported from (spec 40 FR-ENH-141): matches the units by ID against a fresh
/// segmentation, lets <see cref="XliffUnitMerger"/> turn each target into new runs, and reports what it does not apply.
/// </summary>
/// <remarks>
/// <para>
/// <b>Order of work.</b> The document is read and every unit is planned before the first change, so a document that fails as a whole leaves
/// the deck untouched. The planned changes are then made in one <see cref="ImportTransaction"/>: they are one change set, they can be undone
/// as one, and an exception rolls them back.
/// </para>
/// <para>
/// <b>Granularity.</b> The document does not say whether it has one unit per paragraph or per shape; the IDs do. The granularity under which
/// more of the units match the deck is used for the whole document, per paragraph when both match equally.
/// </para>
/// <para>
/// <b>Units that the document does not have.</b> Every paragraph of the slides without a unit is reported. The notes, comments and
/// alternative texts are optional groups of the export, so one of them is reported only when the document has another unit of that kind.
/// </para>
/// </remarks>
internal static class XliffImporter
{
    /// <summary>Imports an XLIFF document under the limits and diagnostics of the options.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="xliff">The document. It is read from its current position and is not closed.</param>
    /// <param name="options">The options.</param>
    /// <returns>What was applied and what was not.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="xliff"/> cannot be read.</exception>
    internal static XliffImportResult Import(Presentation presentation, Stream xliff, XliffImportOptions options)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(xliff);
        ArgumentNullException.ThrowIfNull(options);
        if (!xliff.CanRead)
        {
            throw new ArgumentException("The stream cannot be read.", nameof(xliff));
        }

        using var scope = new OperationScope(options.ResourceLimits, options.Diagnostics.CreateReporter());
        return scope.Run(running => Import(presentation, xliff, options, running));
    }

    /// <summary>Imports an XLIFF document inside an operation that the caller runs.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="xliff">The document.</param>
    /// <param name="options">The options; their resource limits and diagnostics are not read, those of <paramref name="scope"/> count.</param>
    /// <param name="scope">The operation.</param>
    /// <param name="notesOf">Returns the notes page of a slide, as for <see cref="XliffSegmenter.Segment"/>, or <see langword="null"/>.</param>
    /// <returns>What was applied and what was not.</returns>
    /// <exception cref="CorruptDocumentException">The document is malformed, or has targets without a valid <c>trgLang</c> (PSA4008).</exception>
    /// <exception cref="ResourceLimitExceededException">A limit was exceeded (PS0511); the deck is unchanged.</exception>
    internal static XliffImportResult Import(
        Presentation presentation,
        Stream xliff,
        XliffImportOptions options,
        OperationScope scope,
        Func<Slide, NotesSlide?>? notesOf = null)
    {
        return Plan(presentation, xliff, options, scope, notesOf).Apply(options.SetRtlDirection);
    }

    /// <summary>Reads a document and plans its changes without making any, so that a caller can check a document or say what will change.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="xliff">The document.</param>
    /// <param name="options">The options; their resource limits and diagnostics are not read, those of <paramref name="scope"/> count.</param>
    /// <param name="scope">The operation.</param>
    /// <param name="notesOf">Returns the notes page of a slide, as for <see cref="XliffSegmenter.Segment"/>, or <see langword="null"/>.</param>
    /// <returns>The changes and what is not applied.</returns>
    /// <exception cref="CorruptDocumentException">The document is malformed, or has targets without a valid <c>trgLang</c> (PSA4008).</exception>
    /// <exception cref="ResourceLimitExceededException">A limit was exceeded (PS0511).</exception>
    internal static XliffImportPlan Plan(
        Presentation presentation,
        Stream xliff,
        XliffImportOptions options,
        OperationScope scope,
        Func<Slide, NotesSlide?>? notesOf = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(xliff);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        ObjectDisposedException.ThrowIf(presentation.IsDisposed, presentation);
        XliffDocument document = XliffReader.Read(xliff, XliffLimits.From(options.Limits), scope);
        RequireTargetLanguage(document, scope.Diagnostics);

        var exportOptions = new XliffOptions { Limits = options.Limits };
        Dictionary<string, XliffUnit> deck = SegmentAsDocument(presentation, document, exportOptions, notesOf);
        var edits = new List<XliffPlannedEdit>();
        var issues = new List<XliffImportIssue>();
        int unchanged = PlanUnits(document, deck, exportOptions, scope, edits, issues);
        AddUnitsNotInDocument(document, deck, issues);
        return new XliffImportPlan(presentation, document.TargetLanguage, document.Units.Count, unchanged, edits, [.. issues]);
    }

    // XLIFF 2.1 requires trgLang when the document has a target. Without it the new runs would keep the language of the old text.
    private static void RequireTargetLanguage(XliffDocument document, DiagnosticsReporter diagnostics)
    {
        if (document.TargetLanguage is { } language)
        {
            if (!LanguageTag.IsWellFormed(language))
            {
                XliffReader.Throw(diagnostics, "The target language " + MessageText.Sanitize(language) + " (trgLang) is not a well-formed BCP 47 tag.", null, null);
            }

            return;
        }

        foreach (XliffReadUnit unit in document.Units)
        {
            foreach (XliffReadSegment segment in unit.Segments)
            {
                if (segment.Target is not null)
                {
                    XliffReader.Throw(diagnostics, "The document has targets but declares no target language (trgLang).", null, null);
                }
            }
        }
    }

    // The units of the deck by ID, under the granularity that the IDs of the document have.
    private static Dictionary<string, XliffUnit> SegmentAsDocument(
        Presentation presentation,
        XliffDocument document,
        XliffOptions options,
        Func<Slide, NotesSlide?>? notesOf)
    {
        Dictionary<string, XliffUnit> paragraphs = ById(XliffSegmenter.Segment(presentation, options, notesOf));
        int matches = CountMatches(document, paragraphs);
        if (matches == document.Units.Count)
        {
            return paragraphs;
        }

        Dictionary<string, XliffUnit> shapes = ById(XliffSegmenter.Segment(presentation, options with { Granularity = XliffGranularity.Shape }, notesOf));
        return CountMatches(document, shapes) > matches ? shapes : paragraphs;
    }

    // Nothing is ever removed from the dictionary, so enumerating it gives the units in deck order.
    private static Dictionary<string, XliffUnit> ById(XliffSegmentation segmentation)
    {
        var units = new Dictionary<string, XliffUnit>(segmentation.UnitCount, StringComparer.Ordinal);
        foreach (XliffUnit unit in segmentation.EnumerateUnits())
        {
            _ = units.TryAdd(unit.Id, unit);
        }

        return units;
    }

    private static int CountMatches(XliffDocument document, Dictionary<string, XliffUnit> deck)
    {
        int count = 0;
        foreach (XliffReadUnit unit in document.Units)
        {
            if (deck.ContainsKey(unit.Id))
            {
                count++;
            }
        }

        return count;
    }

    // Plans every unit of the document; returns the number of units that ask for no change.
    private static int PlanUnits(
        XliffDocument document,
        Dictionary<string, XliffUnit> deck,
        XliffOptions options,
        OperationScope scope,
        List<XliffPlannedEdit> edits,
        List<XliffImportIssue> issues)
    {
        HashSet<string> repeated = RepeatedIds(document);
        CancellationCheckpoint checkpoint = scope.CreateCheckpoint(64);
        int unchanged = 0;
        foreach (XliffReadUnit read in document.Units)
        {
            checkpoint.Tick();
            if (!deck.TryGetValue(read.Id, out XliffUnit? unit))
            {
                issues.Add(new XliffImportIssue(XliffImportIssueKind.UnitNotInDeck, read.Id, null, "Unit " + MessageText.Sanitize(read.Id) + " is not in the deck."));
                continue;
            }

            XliffMerge merge = repeated.Contains(read.Id)
                ? XliffMerge.Problem(XliffImportIssueKind.DuplicateUnit, "its ID occurs in more than one file of the document")
                : XliffUnitMerger.Merge(unit, InlineCodeMapper.Map(unit, options), read, document.TargetLanguage);
            if (merge.Edit is { } edit)
            {
                edits.Add(new XliffPlannedEdit(edit, unit.Node));
            }
            else if (merge.Reason is { } reason)
            {
                issues.Add(new XliffImportIssue(merge.Kind, read.Id, unit.Node, "Unit " + read.Id + " was not applied: " + reason + "."));
            }
            else
            {
                unchanged++;
            }
        }

        return unchanged;
    }

    // Unit IDs are unique in a file (the reader checks it), not in a document with several files.
    private static HashSet<string> RepeatedIds(XliffDocument document)
    {
        var repeated = new HashSet<string>(StringComparer.Ordinal);
        if (document.Files.Count > 1)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (XliffReadUnit unit in document.Units)
            {
                if (!seen.Add(unit.Id))
                {
                    _ = repeated.Add(unit.Id);
                }
            }
        }

        return repeated;
    }

    private static void AddUnitsNotInDocument(XliffDocument document, Dictionary<string, XliffUnit> deck, List<XliffImportIssue> issues)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var kinds = new HashSet<XliffUnitKind> { XliffUnitKind.ShapeText, XliffUnitKind.TableCellText };
        foreach (XliffReadUnit read in document.Units)
        {
            _ = ids.Add(read.Id);
            if (deck.TryGetValue(read.Id, out XliffUnit? unit))
            {
                _ = kinds.Add(OptionalKindOf(unit.Kind));
            }
        }

        foreach (XliffUnit unit in deck.Values)
        {
            if (!ids.Contains(unit.Id) && kinds.Contains(OptionalKindOf(unit.Kind)))
            {
                issues.Add(new XliffImportIssue(XliffImportIssueKind.UnitNotInDocument, unit.Id, unit.Node, "Unit " + unit.Id + " of the deck is not in the document."));
            }
        }
    }

    // The alternative texts and their titles are one group of the export.
    private static XliffUnitKind OptionalKindOf(XliffUnitKind kind)
    {
        return kind == XliffUnitKind.AltTextTitle ? XliffUnitKind.AltText : kind;
    }
}

/// <summary>A planned change and the shape or comment that owns the text.</summary>
/// <param name="Edit">The change.</param>
/// <param name="Node">The owner.</param>
internal readonly record struct XliffPlannedEdit(XliffEdit Edit, ModelNode? Node);

/// <summary>The changes that a document asks for, in document order, and the units that are not applied. It is valid until the deck changes.</summary>
internal sealed class XliffImportPlan(
    Presentation presentation,
    string? targetLanguage,
    int unitCount,
    int unchangedUnitCount,
    IReadOnlyList<XliffPlannedEdit> edits,
    XliffImportIssue[] issues)
{
    /// <summary>Gets the changes.</summary>
    internal IReadOnlyList<XliffPlannedEdit> Edits => edits;

    /// <summary>Makes the changes as one change set.</summary>
    /// <param name="setRtlDirection">Whether a target language that is written from right to left sets the direction of the paragraphs.</param>
    /// <returns>What was applied and what was not.</returns>
    internal XliffImportResult Apply(bool setRtlDirection)
    {
        if (edits.Count > 0)
        {
            string language = targetLanguage!;
            bool rightToLeft = setRtlDirection && RightToLeftLanguages.Contains(language);
            ImportTransaction.Run(presentation, _ =>
            {
                foreach (XliffPlannedEdit planned in edits)
                {
                    planned.Edit.Apply(language, rightToLeft);
                }
            });
        }

        return new XliffImportResult(targetLanguage, unitCount, edits.Count, unchangedUnitCount, issues);
    }
}
