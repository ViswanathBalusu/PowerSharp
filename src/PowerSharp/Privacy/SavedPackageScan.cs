// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Privacy;

/// <summary>Searches every part of a written package, the packages inside it too, for what the detectors find, and lists what they cannot read.</summary>
/// <remarks>It knows nothing of the model, so that a place that the walk over the model does not know is named and not forgotten.</remarks>
internal static class SavedPackageScan
{
    private const int MaxDepth = 4;

    /// <summary>Searches a package.</summary>
    /// <param name="package">The package.</param>
    /// <param name="scanner">The detectors.</param>
    /// <param name="report">Receives the places.</param>
    /// <param name="reportsMatches">Whether matches are reported; without it only what cannot be read is.</param>
    /// <param name="cancellationToken">Cancels the search.</param>
    public static void Search(byte[] package, PiiScanner scanner, ReportBuilder report, bool reportsMatches, CancellationToken cancellationToken)
    {
        Search(package, null, 0, scanner, report, reportsMatches, cancellationToken);
    }

    private static void Search(byte[] package, string? outer, int depth, PiiScanner scanner, ReportBuilder report, bool reportsMatches, CancellationToken cancellationToken)
    {
        try
        {
            using OperationScope scope = NestedPackage.CreateScope(cancellationToken);
            using var zip = ZipPackageReader.Open(new MemoryStream(package, writable: false), scope);
            foreach (ZipPackageEntry entry in zip.Entries)
            {
                if (!entry.IsFolder)
                {
                    SearchEntry(NestedPackage.ReadAll(zip, entry), entry.Name, outer, depth, scanner, report, reportsMatches, cancellationToken);
                }
            }

            scope.Complete();
        }
        catch (Exception exception) when (exception is PowerSharpException or IOException or InvalidDataException)
        {
            report.AddUncovered(new UncoveredPlace(depth == 0 ? PiiPlace.PackagePart : PiiPlace.EmbeddedObject, depth == 0 ? PiiNotCoveredReason.NotVerified : PiiNotCoveredReason.NotExamined, null, outer), 1);
        }
    }

    private static void SearchEntry(
        byte[] content, string name, string? outer, int depth, PiiScanner scanner, ReportBuilder report, bool reportsMatches, CancellationToken cancellationToken)
    {
        int inName = scanner.Scan(name).Count;
        string? shown = inName > 0 ? outer : outer is null ? "/" + name : outer + "!/" + name;
        if (inName > 0 && reportsMatches)
        {
            report.AddUncovered(new UncoveredPlace(PiiPlace.PackagePart, PiiNotCoveredReason.StillInSavedFile, null, shown), inName);
        }

        if (PackageContent.IsMarkup(name))
        {
            if (!MarkupBytes.TryRead(content, out string text, out Encoding _) || MarkupText.Read(text, hasLinks: PackageContent.IsRelationships(name)) is not { IsComplete: true } markup)
            {
                report.AddUncovered(new UncoveredPlace(PiiPlace.PackagePart, PiiNotCoveredReason.NotExamined, null, shown), 1);
                return;
            }

            if (name.Contains("/ink/", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".inkml", StringComparison.OrdinalIgnoreCase))
            {
                report.AddUncovered(new UncoveredPlace(PiiPlace.Ink, PiiNotCoveredReason.NotExamined, null, shown), 1);
            }

            int count = reportsMatches ? markup.Segments.Sum(segment => scanner.Scan(segment.Text).Count) : 0;
            if (count > 0)
            {
                report.AddUncovered(new UncoveredPlace(PiiPlace.PackagePart, PiiNotCoveredReason.StillInSavedFile, null, shown), count);
            }
        }
        else if (NestedPackage.IsPackage(content))
        {
            if (depth >= MaxDepth)
            {
                report.AddUncovered(new UncoveredPlace(PiiPlace.EmbeddedObject, PiiNotCoveredReason.NotExamined, null, shown), 1);
                return;
            }

            Search(content, shown, depth + 1, scanner, report, reportsMatches, cancellationToken);
        }
        else if (name.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase) && content.Length > 0)
        {
            // An operation log. That of an embedded presentation stays, and nobody can say whose names it has.
            int count = reportsMatches ? Encoding.UTF8.GetString(content).Split('\n').SelectMany(JsonTexts.Read).Sum(text => scanner.Scan(text).Count) : 0;
            if (count > 0)
            {
                report.AddUncovered(new UncoveredPlace(PiiPlace.OperationLog, PiiNotCoveredReason.StillInSavedFile, null, shown), count);
            }

            if (depth > 0)
            {
                report.AddUncovered(new UncoveredPlace(PiiPlace.OperationLog, PiiNotCoveredReason.NotExamined, null, shown), 1);
            }
        }
        else if (content.Length > 0)
        {
            report.AddUncovered(new UncoveredPlace(PackageContent.Classify(name), PiiNotCoveredReason.NotExamined, null, shown), 1);
        }
    }
}
