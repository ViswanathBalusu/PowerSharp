// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Inspection.Detectors;

namespace PowerSharp.Inspection;

/// <summary>Finds what a deck carries besides its visible content, before it is shared (spec 40 FR-ENH-080).</summary>
public static class DocumentInspector
{
    /// <summary>
    /// Inspects a deck for comments, notes, hidden and covered content, personal properties, embedded files, external links, macros and the other categories of
    /// <see cref="InspectionCategory"/>.
    /// </summary>
    /// <param name="presentation">The deck, which is not changed.</param>
    /// <param name="options">What to inspect, or <see langword="null"/> for <see cref="InspectionOptions.Default"/>.</param>
    /// <returns>
    /// The findings, sorted by category and then by ref. They hold counts, sizes, refs and part names, never the text or the values that were found.
    /// </returns>
    /// <remarks>
    /// <para>
    /// The report describes the deck as it is now, with all edits. Only unused media and the parts and sizes of unused masters and layouts come from the directory of
    /// the file that the deck was loaded from: a media part that nothing refers to is in the file, and a save leaves it out.
    /// </para>
    /// <para>
    /// No media, font or embedded file is read. <see cref="InspectionReport.InspectedCategories"/> lists what was inspected.
    /// <see cref="InspectionCategory.AiContentWithoutDisclosure"/> goes by the records that <see cref="PowerSharp.Disclosure.AiContentMarking"/> writes: content of a model that nobody
    /// recorded cannot be told from other content.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The options are not valid.</exception>
    public static InspectionReport Inspect(this Presentation presentation, InspectionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        options ??= InspectionOptions.Default;
        options.Validate();

        PptxSourcePackage? source = presentation.SourcePackage;
        PartLocator? locate = source is null
            ? null
            : page => source.Pages.TryGetValue(page, out SourcePage? read) ? new PartLocation(read.Part.Name.Value, read.Part.Part.Length) : null;
        var findings = new List<InspectionFinding>();
        findings.AddRange(ContentDetectors.Detect(presentation, options));
        findings.AddRange(GeometryDetectors.Detect(presentation, options));
        findings.AddRange(MetadataDetectors.Detect(presentation, options));
        findings.AddRange(PackageDetectors.Detect(presentation, options));
        findings.AddRange(AiContentDetector.Detect(presentation, options));
        findings.AddRange(UnusedPartsDetector.Detect(presentation, options, null, locate, source?.Package));
        return new InspectionReport(options.Categories, findings);
    }
}
