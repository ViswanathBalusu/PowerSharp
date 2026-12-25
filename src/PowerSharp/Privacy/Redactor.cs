// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Privacy.Detectors;
using PowerSharp.RichText;
using PowerSharp.Sanitization;
using PowerSharp.SmartArt;

namespace PowerSharp.Privacy;

/// <summary>
/// Finds personal data in a presentation and masks it (FR-ENH-083, FR-ENH-084): in the text of slides, layouts, masters and notes, in tables, comments and their authors, charts with their caches and workbooks, SmartArt, alternative texts, names, links, tags, document
/// properties, custom XML, embedded packages and the content that is kept for the round trip.
/// </summary>
/// <remarks>
/// <para>The mask takes the place of the characters of a match inside each run, so the formatting stays. Cached copies follow: the drawing of a changed SmartArt diagram is made anew or removed, and the thumbnail is removed when anything was masked.</para>
/// <para>What the redaction cannot reach is in <see cref="PiiReport.NotCovered"/>. Reports, exceptions and diagnostics of these methods never hold what was found (FR-ENH-901). The detectors look for patterns: names and postal addresses of people are no pattern.</para>
/// <para>
/// The operation log (<see cref="Presentation.OperationLog"/>) holds old texts and the names of the actors, which no detector knows. A redaction therefore removes it as a whole, the entries in memory and the
/// part of the package, also when nothing else has to be masked (<see cref="PiiReport.HasOperationLog"/>); the recording goes on with the next batch.
/// </para>
/// <para>A redaction is one change of the presentation: an open transaction can take it back, and it takes itself back when it fails or is cancelled. An undo history that an application keeps still holds the old texts in memory; it is not saved.</para>
/// </remarks>
public static class Redactor
{
    /// <summary>Searches a presentation and changes nothing: the dry run of <see cref="Redact"/>.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">What to look for, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Cancels the search.</param>
    /// <returns>What was found, and what could not be searched.</returns>
    /// <exception cref="ArgumentException">The options are invalid.</exception>
    public static PiiReport Find(Presentation presentation, RedactionOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        RedactionOptions settings = Check(options);
        return new Run(presentation, settings, cancellationToken).Find();
    }

    /// <summary>
    /// Searches the texts of the model like <see cref="Find"/> and changes nothing in it: a lint rule runs after every edit, a dry run included. What was found on a
    /// page is remembered beside the presentation until the page changes.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="cancellationToken">Cancels the search.</param>
    /// <returns>What was found. The pictures, media, fonts and macros, which nobody examined, are not listed.</returns>
    internal static PiiReport FindInModel(Presentation presentation, CancellationToken cancellationToken)
    {
        return new Run(presentation, new RedactionOptions { VerifySavedFile = false }, cancellationToken, withAssets: false).Find();
    }

    /// <summary>Masks what <see cref="Find"/> finds.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">What to look for and what to write in its place, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Cancels the redaction; the presentation then stays as it was.</param>
    /// <returns>What was masked, and what is not covered.</returns>
    /// <exception cref="ArgumentException">The options are invalid.</exception>
    public static PiiReport Redact(Presentation presentation, RedactionOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        RedactionOptions settings = Check(options);
        return new Run(presentation, settings, cancellationToken).Redact();
    }

    /// <summary>Searches like <see cref="Find"/> after <see cref="IPiiDetector.PrepareAsync"/> of each detector of <see cref="RedactionOptions.Detectors"/> saw the texts.</summary>
    /// <param name="presentation">The presentation. It must not change meanwhile.</param>
    /// <param name="options">What to look for, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Cancels the search.</param>
    /// <returns>What was found, and what could not be searched.</returns>
    /// <exception cref="ArgumentException">The options are invalid.</exception>
    public static async Task<PiiReport> FindAsync(Presentation presentation, RedactionOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        var run = new Run(presentation, Check(options), cancellationToken);
        await run.PrepareAsync().ConfigureAwait(false);
        return run.Find();
    }

    /// <summary>Masks like <see cref="Redact"/> after <see cref="IPiiDetector.PrepareAsync"/> of each detector of <see cref="RedactionOptions.Detectors"/> saw the texts.</summary>
    /// <param name="presentation">The presentation. It must not change meanwhile.</param>
    /// <param name="options">What to look for and what to write in its place, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Cancels the redaction; the presentation then stays as it was.</param>
    /// <returns>What was masked, and what is not covered.</returns>
    /// <exception cref="ArgumentException">The options are invalid.</exception>
    public static async Task<PiiReport> RedactAsync(Presentation presentation, RedactionOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        var run = new Run(presentation, Check(options), cancellationToken);
        await run.PrepareAsync().ConfigureAwait(false);
        return run.Redact();
    }

    private static RedactionOptions Check(RedactionOptions? options)
    {
        options ??= new RedactionOptions();
        options.Validate();
        return options;
    }

    // What the search of one page found, for as long as the page stays as it is.
    private sealed record PageFindings((TextSource Source, IReadOnlyList<PiiMatch> Matches)[] Found, UncoveredPlace[] Uncovered, string[] Addresses);

    private sealed class Run
    {
        // The key of what PageMemo keeps for FindByPage.
        private static readonly object s_findings = new();

        private readonly Presentation _presentation;
        private readonly RedactionOptions _options;
        private readonly bool _withAssets;
        private readonly CancellationToken _cancellation;
        private readonly PiiScanner _scanner;
        private TextSourceEnumerator? _content;

        public Run(Presentation presentation, RedactionOptions options, CancellationToken cancellationToken, bool withAssets = true)
        {
            _presentation = presentation;
            _options = options;
            _withAssets = withAssets;
            _cancellation = cancellationToken;
            _scanner = new PiiScanner(options, cancellationToken);
        }

        private TextSourceEnumerator Content => _content ??= TextSourceEnumerator.Read(_presentation, _options.SmartArtLayout, _cancellation, _withAssets);

        public async Task PrepareAsync()
        {
            if (_options.Detectors.Count == 0)
            {
                return;
            }

            string[] texts = [.. Content.Sources.Select(static source => source.Text).Concat(LogTexts().Select(static text => text.Text)).Where(static text => !string.IsNullOrWhiteSpace(text)).Distinct(StringComparer.Ordinal)];
            foreach (IPiiDetector detector in _options.Detectors)
            {
                await detector.PrepareAsync(texts, _cancellation).ConfigureAwait(false);
            }
        }

        public PiiReport Find()
        {
            var report = new ReportBuilder(keepsText: true);
            foreach ((TextSource source, IReadOnlyList<PiiMatch> matches) in _withAssets ? Scan(Content) : FindByPage())
            {
                report.Add(source, matches);
                if (matches.Count > 0 && source.Blocked is { } reason)
                {
                    report.AddUncovered(new UncoveredPlace(source.Place, reason, source.Ref, source.PartName), matches.Count);
                }
            }

            AddLog(report);
            bool isVerified = SearchSaved(report, wasRedacted: false);
            return report.Create(isRedacted: false, isVerified, _withAssets && _presentation.HasOperationLog);
        }

        private IEnumerable<(TextSource Source, IReadOnlyList<PiiMatch> Matches)> Scan(TextSourceEnumerator content)
        {
            return content.Sources.Select(source => (source, _scanner.Scan(source.Text)));
        }

        // For the rule that runs after every edit: pages that did not change since the last run are not searched again.
        private List<(TextSource Source, IReadOnlyList<PiiMatch> Matches)> FindByPage()
        {
            var memo = PageMemo.For(_presentation);
            PageFindings[] pages = [.. ImageUsageTracker.EnumeratePages(_presentation).Select(page => memo.Get(page, s_findings, FindInPage))];
            _content = TextSourceEnumerator.ReadWithoutPages(
                _presentation, pages.SelectMany(static page => page.Uncovered), pages.SelectMany(static page => page.Addresses), _cancellation);
            return [.. pages.SelectMany(static page => page.Found), .. Scan(_content)];
        }

        private PageFindings FindInPage(SlideBase page)
        {
            var content = TextSourceEnumerator.ReadPage(_presentation, page, _cancellation);
            return new PageFindings([.. Scan(content).Where(static item => item.Matches.Count > 0)], [.. content.Uncovered], [.. content.Addresses]);
        }

        // A rule that runs after every edit does not read the log each time; the inspector names the log.
        private IEnumerable<(string Text, string? PartName)> LogTexts()
        {
            return _withAssets ? EmbeddedOperationLogPart.ReadTexts(_presentation) : [];
        }

        private void AddLog(ReportBuilder report)
        {
            foreach ((string text, string? partName) in LogTexts())
            {
                report.Add(new ObjectTextSource(PiiPlace.OperationLog, null, partName, text, []), _scanner.Scan(text));
            }
        }

        public PiiReport Redact()
        {
            var report = new ReportBuilder(keepsText: false);
            List<(TextSource Source, IReadOnlyList<PiiMatch> Matches)> found = Search();
            bool hasLog = _presentation.HasOperationLog;
            bool isMasked = found.Exists(static item => item.Source.Blocked is null);
            if (!isMasked && !hasLog)
            {
                _ = TakeWritable(found, report);
                return report.Create(isRedacted: true, SearchSaved(report, wasRedacted: true), hasLog);
            }

            AddLog(report);
            using var transaction = ImportTransaction.Begin(_presentation);
            _presentation.RemoveOperationLog();
            HashSet<ChartFrame> renamed = RedactCharts(found, report);
            if (renamed.Count > 0)
            {
                // The workbooks have other bytes now.
                _content = null;
                found = Search();
            }

            found = TakeWritable(found, report);
            if (found.Count > 0)
            {
                Apply(found, report, renamed);
            }

            if (isMasked)
            {
                _presentation.RemovePreservedParts(Content.Thumbnails);
            }

            bool isVerified = SearchSaved(report, wasRedacted: true);
            transaction.Commit();
            return report.Create(isRedacted: true, isVerified, hasLog);
        }

        private List<(TextSource Source, IReadOnlyList<PiiMatch> Matches)> Search()
        {
            return [.. Content.Sources.Select(source => (source, _scanner.Scan(source.Text))).Where(static item => item.Item2.Count > 0)];
        }

        // Reports what cannot hold a mask and gives the rest.
        private static List<(TextSource Source, IReadOnlyList<PiiMatch> Matches)> TakeWritable(List<(TextSource Source, IReadOnlyList<PiiMatch> Matches)> found, ReportBuilder report)
        {
            foreach ((TextSource source, IReadOnlyList<PiiMatch> matches) in found)
            {
                if (source.Blocked is { } reason)
                {
                    report.AddUncovered(new UncoveredPlace(source.Place, reason, source.Ref, source.PartName), matches.Count);
                }
            }

            return found.FindAll(static item => item.Source.Blocked is null);
        }

        // Masks the names in the workbooks and drops the fallback pictures. What was found in a chart with such a name is reported here, because the walk finds less in it afterwards.
        private HashSet<ChartFrame> RedactCharts(List<(TextSource Source, IReadOnlyList<PiiMatch> Matches)> found, ReportBuilder report)
        {
            var mask = new MaskWriter(_options.Mask);
            var renamed = new HashSet<ChartFrame>(ReferenceEqualityComparer.Instance);
            foreach (IGrouping<ChartFrame?, (TextSource Source, IReadOnlyList<PiiMatch> Matches)> chart in found.Where(static item => item.Source is { Chart: not null, Blocked: null }).GroupBy(static item => item.Source.Chart))
            {
                _cancellation.ThrowIfCancellationRequested();
                ChartFrame frame = chart.Key!;
                if (chart.Any(static item => item.Source.Place is PiiPlace.ChartText or PiiPlace.ChartData))
                {
                    ChartRedactor.DropFallbackPicture(frame);
                }

                if (chart.Any(static item => item.Source.Place == PiiPlace.ChartWorkbook) && ChartRedactor.RedactNames(frame.Chart, _scanner, mask))
                {
                    _ = renamed.Add(frame);
                    foreach ((TextSource source, IReadOnlyList<PiiMatch> matches) in chart)
                    {
                        report.Add(source, matches);
                    }
                }
            }

            return renamed;
        }

        private void Apply(List<(TextSource Source, IReadOnlyList<PiiMatch> Matches)> found, ReportBuilder report, HashSet<ChartFrame> reported)
        {
            var mask = new MaskWriter(_options.Mask);
            var units = new HashSet<RedactionUnit>(ReferenceEqualityComparer.Instance);
            var ordered = new List<(RedactionUnit Unit, TextSource Source)>();
            foreach ((TextSource source, IReadOnlyList<PiiMatch> matches) in found)
            {
                _cancellation.ThrowIfCancellationRequested();
                if (source.Apply(PiiScanner.Union(matches), mask))
                {
                    if (source.Chart is null || !reported.Contains(source.Chart))
                    {
                        report.Add(source, matches);
                    }
                }
                else
                {
                    report.AddUncovered(new UncoveredPlace(source.Place, PiiNotCoveredReason.NotWritable, source.Ref, source.PartName), matches.Count);
                }

                if (OutermostOf(source.Unit) is { } unit && units.Add(unit))
                {
                    unit.IsChanged = true;
                    ordered.Add((unit, source));
                }
            }

            foreach ((RedactionUnit unit, TextSource source) in ordered)
            {
                _cancellation.ThrowIfCancellationRequested();
                if (!unit.Commit())
                {
                    report.AddUncovered(new UncoveredPlace(source.Place, PiiNotCoveredReason.NotWritable, source.Ref, source.PartName), 1);
                }
            }
        }

        // The packages around a changed text are all written again, from the inside out.
        private static RedactionUnit? OutermostOf(RedactionUnit? unit)
        {
            NestedPackage? package = unit is INestedUnit nested ? nested.Package : unit as NestedPackage;
            if (package is null)
            {
                return unit;
            }

            package.IsChanged = true;
            while (package.Parent is { } parent)
            {
                package = parent;
                package.IsChanged = true;
            }

            return package;
        }

        private bool SearchSaved(ReportBuilder report, bool wasRedacted)
        {
            if (!_options.VerifySavedFile)
            {
                AddUnverified(report);
                return false;
            }

            using var saved = new MemoryStream();
            try
            {
                var options = new SaveOptions
                {
                    Pptx = new PptxSaveOptions { SmartArtDrawing = SmartArtSavePolicy.KeepStale },
                };

                // Without encryption, or the search would look at the container and find nothing.
                PptxPresentationSaver.SaveCopy(_presentation, saved, options, _cancellation, DocumentFormat.Pptx);
            }
            catch (Exception exception) when (exception is PowerSharpException or IOException or InvalidOperationException or NotSupportedException or ArgumentException && exception is not ObjectDisposedException)
            {
                // The message can quote the presentation, so only the fact is told.
                AddUnverified(report);
                return false;
            }

            SavedPackageScan.Search(saved.ToArray(), _scanner, report, wasRedacted, _cancellation);

            // The search of the file lists the parts that cannot be read; what a PPTX file does not take over is known from the model only.
            report.AddRange(Content.Uncovered.Where(static place => place.Place == PiiPlace.PreservedContent));
            return true;
        }

        private void AddUnverified(ReportBuilder report)
        {
            report.AddUncovered(new UncoveredPlace(PiiPlace.PackagePart, PiiNotCoveredReason.NotVerified, null, null), 1);
            report.AddRange(Content.Uncovered);
        }
    }
}

/// <summary>Runs the detectors over a text and settles what overlaps.</summary>
internal sealed class PiiScanner
{
    private readonly List<IPiiDetector> _detectors = [];
    private readonly CancellationToken _cancellation;

    public PiiScanner(RedactionOptions options, CancellationToken cancellationToken)
    {
        _cancellation = cancellationToken;
        foreach (PiiKind kind in options.Kinds.Distinct().Order())
        {
            _detectors.Add(kind switch
            {
                PiiKind.EmailAddress => new EmailDetector(),
                PiiKind.PhoneNumber => new PhoneDetector(options.PhoneRegions),
                PiiKind.PaymentCardNumber => new PaymentCardDetector(),
                PiiKind.Iban => new IbanDetector(),
                _ => new IpAddressDetector(),
            });
        }

        if (options.Patterns.Count > 0)
        {
            _detectors.Add(new CustomPatternDetector(options.Patterns));
        }

        _detectors.AddRange(options.Detectors);
    }

    /// <summary>Finds the matches of a text by their start. A match inside another one is left out, so that the digits of an IBAN are not also a card number.</summary>
    public IReadOnlyList<PiiMatch> Scan(string text)
    {
        _cancellation.ThrowIfCancellationRequested();
        if (text.Length == 0)
        {
            return [];
        }

        List<(PiiMatch Match, int Order)>? all = null;
        for (int i = 0; i < _detectors.Count; i++)
        {
            foreach (PiiMatch match in _detectors[i].Detect(text, _cancellation))
            {
                if (match.Length <= 0 || match.Start < 0 || match.Start > text.Length - match.Length)
                {
                    throw new InvalidOperationException("A detector returned a range outside the text.");
                }

                (all ??= []).Add((PiiCategories.IsValidName(match.Category) ? match : match with { Category = PiiCategories.Other }, i));
            }
        }

        if (all is null)
        {
            return [];
        }

        all.Sort(static (left, right) =>
        {
            int result = left.Match.Start.CompareTo(right.Match.Start);
            result = result != 0 ? result : right.Match.Length.CompareTo(left.Match.Length);
            return result != 0 ? result : left.Order.CompareTo(right.Order);
        });
        var kept = new List<PiiMatch>(all.Count);
        int end = 0;
        foreach ((PiiMatch match, _) in all)
        {
            if (match.Start + match.Length > end)
            {
                kept.Add(match);
                end = match.Start + match.Length;
            }
        }

        return kept;
    }

    /// <summary>Joins matches that overlap.</summary>
    public static List<(int Start, int End)> Union(IReadOnlyList<PiiMatch> matches)
    {
        var ranges = new List<(int Start, int End)>(matches.Count);
        foreach (PiiMatch match in matches)
        {
            int end = match.Start + match.Length;
            if (ranges.Count > 0 && match.Start < ranges[^1].End)
            {
                ranges[^1] = (ranges[^1].Start, Math.Max(ranges[^1].End, end));
            }
            else
            {
                ranges.Add((match.Start, end));
            }
        }

        return ranges;
    }
}

/// <summary>Collects a report.</summary>
internal sealed class ReportBuilder(bool keepsText)
{
    private readonly SortedDictionary<(string Category, PiiPlace Place), Found> _found = new(Comparer<(string Category, PiiPlace Place)>.Create(static (left, right) =>
    {
        int result = string.CompareOrdinal(left.Category, right.Category);
        return result != 0 ? result : left.Place.CompareTo(right.Place);
    }));

    private readonly SortedDictionary<(PiiPlace Place, PiiNotCoveredReason Reason), Found> _uncovered = [];

    public void Add(TextSource source, IReadOnlyList<PiiMatch> matches)
    {
        foreach (PiiMatch match in matches)
        {
            if (!_found.TryGetValue((match.Category, source.Place), out Found? found))
            {
                _found.Add((match.Category, source.Place), found = new Found());
            }

            found.Count++;
            found.Add(source.Ref, source.PartName);
            if (keepsText)
            {
                found.Texts.Add(source.Text.Substring(match.Start, match.Length));
            }
        }
    }

    public void AddUncovered(UncoveredPlace place, int count)
    {
        if (!_uncovered.TryGetValue((place.Place, place.Reason), out Found? found))
        {
            _uncovered.Add((place.Place, place.Reason), found = new Found());
        }

        found.Count += count;
        found.Add(place.Ref, place.PartName);
    }

    public void AddRange(IEnumerable<UncoveredPlace> places)
    {
        foreach (UncoveredPlace place in places)
        {
            AddUncovered(place, 1);
        }
    }

    public PiiReport Create(bool isRedacted, bool isVerified, bool hasOperationLog)
    {
        return new PiiReport(
            Array.AsReadOnly<PiiFindingSummary>([.. _found.Select(static entry => new PiiFindingSummary(entry.Key.Category, entry.Key.Place, entry.Value.Count, entry.Value.Refs, entry.Value.Parts, [.. entry.Value.Texts]))]),
            Array.AsReadOnly<PiiNotCovered>([.. _uncovered.Select(static entry => new PiiNotCovered(entry.Key.Place, entry.Key.Reason, entry.Value.Count, entry.Value.Refs, entry.Value.Parts))]),
            isRedacted,
            isVerified,
            hasOperationLog);
    }

    private sealed class Found
    {
        public int Count { get; set; }

        public HashSet<ElementRef> Refs { get; } = [];

        public HashSet<string> Parts { get; } = new(StringComparer.Ordinal);

        public List<string> Texts { get; } = [];

        public void Add(ElementRef? reference, string? partName)
        {
            if (reference is not null)
            {
                Refs.Add(reference);
            }

            if (partName is not null)
            {
                Parts.Add(partName);
            }
        }
    }
}
