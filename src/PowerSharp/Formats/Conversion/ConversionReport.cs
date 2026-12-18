// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Conversion;

/// <summary>
/// The structured report of a lossy conversion (spec 22 section 3.3, IR-PPT-002, FR-PPT-350): which values the target format could not hold
/// exactly, aggregated per code and feature. The PPT and the ODP readers and writers share it.
/// </summary>
/// <remarks>
/// <para>
/// The report is immutable. The constructor copies the losses and aggregates them: losses with the same <see cref="ConversionLoss.Code"/> and
/// <see cref="ConversionLoss.Feature"/> become one entry whose <see cref="ConversionLoss.Occurrences"/> is the sum (saturating at
/// <see cref="int.MaxValue"/>), whose <see cref="ConversionLoss.Target"/> is the first target that was given, whose kind and action are those of
/// the first loss, and whose severity is the highest of them. The entries are in ordinal order of code, then feature, so that the same losses always
/// give the same report and the same JSON whatever order the conversion found them in.
/// </para>
/// <para>
/// Spec 22 uses the report for both directions: a load report names the source format and <see cref="DocumentFormat.Unknown"/> as the target (the
/// in-memory model has no document format), a save report names the target format. <see cref="ToJson"/> and <see cref="FromJson"/> use the
/// source-generated JSON contract of the library.
/// </para>
/// </remarks>
public sealed class ConversionReport
{
    private readonly ReadOnlyCollection<ConversionLoss> _losses;

    /// <summary>Initializes a report.</summary>
    /// <param name="sourceFormat">The format that the document came from; <see cref="DocumentFormat.Unknown"/> when it was built in memory.</param>
    /// <param name="targetFormat">The format that the document is converted to; <see cref="DocumentFormat.Unknown"/> for the in-memory model.</param>
    /// <param name="losses">The losses; the list is copied and aggregated as described in the remarks of the type. An empty list is an empty report.</param>
    /// <exception cref="ArgumentNullException"><paramref name="losses"/> is <see langword="null"/> or has a <see langword="null"/> element.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A format is not a member of <see cref="DocumentFormat"/>.</exception>
    public ConversionReport(DocumentFormat sourceFormat, DocumentFormat targetFormat, IReadOnlyList<ConversionLoss> losses)
    {
        ArgumentNullException.ThrowIfNull(losses);
        if (!Enum.IsDefined(sourceFormat))
        {
            throw new ArgumentOutOfRangeException(nameof(sourceFormat), sourceFormat, "The source format is not a defined value.");
        }

        if (!Enum.IsDefined(targetFormat))
        {
            throw new ArgumentOutOfRangeException(nameof(targetFormat), targetFormat, "The target format is not a defined value.");
        }

        SourceFormat = sourceFormat;
        TargetFormat = targetFormat;
        _losses = Aggregate(losses);
    }

    /// <summary>Gets the format that the document came from.</summary>
    public DocumentFormat SourceFormat { get; }

    /// <summary>Gets the format that the document is converted to.</summary>
    public DocumentFormat TargetFormat { get; }

    /// <summary>Gets the losses, one per code and feature, in ordinal order of code and then feature.</summary>
    public IReadOnlyList<ConversionLoss> Losses => _losses;

    /// <summary>Counts the losses of a kind.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>
    /// The sum of <see cref="ConversionLoss.Occurrences"/> over the losses of the kind, so that it counts affected elements and not distinct
    /// features; <see cref="int.MaxValue"/> when the sum would be larger.
    /// </returns>
    public int Count(ConversionLossKind kind)
    {
        long total = 0;
        foreach (ConversionLoss loss in _losses)
        {
            if (loss.Kind == kind)
            {
                total += loss.Occurrences;
            }
        }

        return (int)Math.Min(total, int.MaxValue);
    }

    /// <summary>
    /// Writes the report as JSON with the source-generated contract: camelCase keys in the order <c>sourceFormat</c>, <c>targetFormat</c>,
    /// <c>losses</c>; each loss has <c>code</c>, <c>kind</c>, <c>severity</c>, <c>feature</c>, <c>target</c> (the canonical element ref, or
    /// <c>null</c>), <c>occurrences</c> and <c>action</c>. The text has no insignificant white space and is the same for equal reports.
    /// </summary>
    /// <returns>The JSON text.</returns>
    public string ToJson()
    {
        return JsonSerializer.Serialize(this, ConversionReportJsonContext.Default.ConversionReport);
    }

    /// <summary>Reads a report that <see cref="ToJson"/> wrote.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The report.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is <see langword="null"/>.</exception>
    /// <exception cref="JsonException">The text is not a report: invalid JSON, a missing key, an unknown token, or a value that is not valid for its member.</exception>
    public static ConversionReport FromJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            return JsonSerializer.Deserialize(json, ConversionReportJsonContext.Default.ConversionReport)
                ?? throw new JsonException("The JSON text is null, not a conversion report.");
        }
        catch (ArgumentException ex)
        {
            // A value that a constructor rejects, such as an empty feature or an occurrence count below one.
            throw new JsonException("The JSON text is not a valid conversion report: " + ex.Message, ex);
        }
    }

    /// <summary>
    /// Reports each loss to the diagnostics reporter once, as a diagnostic of its code (spec 22 FR-PPT-350). Repeats of a (code, feature) pair
    /// are suppressed through the de-duplication key of the pair, also across reports that share the reporter, and the diagnostic carries the
    /// number of occurrences and the first target.
    /// </summary>
    /// <remarks>
    /// The severity and category are those of the registry entry of the code, and the message is its template with the arguments
    /// <c>feature</c>, <c>kind</c> and <c>action</c>. A code that the registry does not list is reported as a warning (an info when the loss
    /// severity is <see cref="LossSeverity.Info"/>) with the message <c>feature: action</c>, so that a loss is never silent.
    /// </remarks>
    /// <param name="reporter">The reporter; <see langword="null"/> reports nothing.</param>
    internal void ReportDiagnostics(DiagnosticsReporter? reporter)
    {
        if (reporter is null)
        {
            return;
        }

        foreach (ConversionLoss loss in _losses)
        {
            var code = DiagnosticCode.Parse(loss.Code, CultureInfo.InvariantCulture);
            DiagnosticSeverity severity;
            DiagnosticCategory category;
            CompositeFormatTemplate? template = null;
            if (CodeCatalog.TryGet(code, out CodeInfo? info) && info.Severity is { } registered && info.Category is { } registeredCategory)
            {
                severity = registered;
                category = registeredCategory;
                template = CompositeFormatTemplate.TryParse(info.MessageTemplate, out CompositeFormatTemplate? parsed) ? parsed : null;
            }
            else
            {
                severity = loss.Severity == LossSeverity.Info ? DiagnosticSeverity.Info : DiagnosticSeverity.Warning;
                category = loss.Severity >= LossSeverity.Major ? DiagnosticCategory.DataLoss : DiagnosticCategory.MinorFormattingLoss;
            }

            if (!reporter.IsEnabled(code, severity))
            {
                continue;
            }

            ImmutableArray<KeyValuePair<string, string>> arguments =
            [
                new("feature", MessageText.Sanitize(loss.Feature)),
                new("kind", KindToken(loss.Kind)),
                new("action", MessageText.Sanitize(loss.Action)),
            ];
            string message = template is null
                ? MessageText.Sanitize(loss.Feature) + ": " + MessageText.Sanitize(loss.Action)
                : template.Format(arguments);
            reporter.Report(
                new Diagnostic
                {
                    Code = code,
                    Severity = severity,
                    Category = category,
                    Message = message,
                    Arguments = arguments,
                    ElementRef = loss.Target?.ToString(),
                    Occurrences = loss.Occurrences,
                },
                "conversionLoss:" + loss.Code + ":" + loss.Feature);
        }
    }

    private static string KindToken(ConversionLossKind kind)
    {
        return kind switch
        {
            ConversionLossKind.Dropped => "dropped",
            ConversionLossKind.Approximated => "approximated",
            ConversionLossKind.Flattened => "flattened",
            ConversionLossKind.Rasterized => "rasterized",
            ConversionLossKind.Linked => "linked",
            _ => "clamped",
        };
    }

    private static ReadOnlyCollection<ConversionLoss> Aggregate(IReadOnlyList<ConversionLoss> losses)
    {
        var merged = new Dictionary<(string Code, string Feature), ConversionLoss>();
        for (int i = 0; i < losses.Count; i++)
        {
            ConversionLoss loss = losses[i] ?? throw new ArgumentNullException(nameof(losses), "The list has a null element.");
            (string, string) key = (loss.Code, loss.Feature);
            if (!merged.TryGetValue(key, out ConversionLoss? first))
            {
                merged.Add(key, loss);
                continue;
            }

            long occurrences = (long)first.Occurrences + loss.Occurrences;
            merged[key] = first with
            {
                Severity = loss.Severity > first.Severity ? loss.Severity : first.Severity,
                Target = first.Target ?? loss.Target,
                Occurrences = (int)Math.Min(occurrences, int.MaxValue),
            };
        }

        var sorted = new ConversionLoss[merged.Count];
        merged.Values.CopyTo(sorted, 0);
        Array.Sort(sorted, CompareLosses);
        return Array.AsReadOnly(sorted);
    }

    private static int CompareLosses(ConversionLoss left, ConversionLoss right)
    {
        int byCode = string.CompareOrdinal(left.Code, right.Code);
        return byCode != 0 ? byCode : string.CompareOrdinal(left.Feature, right.Feature);
    }
}

/// <summary>
/// Receives the <see cref="ConversionReport"/> of a save (spec 22 section 3.3, FR-PPT-350): set it as <c>PptSaveOptions.ReportCollector</c> and
/// read <see cref="Report"/> after the save, or after a failed save that planned its losses.
/// </summary>
/// <remarks>
/// A collector holds the report of the latest operation that used it. Reading and delivering are safe from any thread; the collector does not
/// order concurrent saves, so give each save its own collector.
/// </remarks>
public sealed class ConversionReportCollector
{
    private ConversionReport? _report;

    /// <summary>Gets the report that the latest operation delivered, or <see langword="null"/> while none has.</summary>
    public ConversionReport? Report => Volatile.Read(ref _report);

    /// <summary>Stores the report of an operation, replacing an earlier one.</summary>
    /// <param name="report">The report.</param>
    internal void Deliver(ConversionReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        Volatile.Write(ref _report, report);
    }
}

/// <summary>
/// Collects the losses that a conversion plan finds and builds the <see cref="ConversionReport"/> from them. The planners and writers of the PPT
/// and ODP formats use it; the report does the aggregation.
/// </summary>
/// <remarks>The type is not thread-safe: one plan is built by one thread.</remarks>
internal sealed class ConversionReportBuilder
{
    private readonly List<ConversionLoss> _losses = [];

    /// <summary>Gets the number of losses added so far, before aggregation.</summary>
    public int Count => _losses.Count;

    /// <summary>Adds a loss.</summary>
    /// <param name="loss">The loss.</param>
    public void Add(ConversionLoss loss)
    {
        ArgumentNullException.ThrowIfNull(loss);
        _losses.Add(loss);
    }

    /// <summary>Adds a loss from its members.</summary>
    /// <param name="code">The diagnostic code, for example <c>PS2241</c>.</param>
    /// <param name="kind">How the value was changed.</param>
    /// <param name="severity">How much the change matters.</param>
    /// <param name="feature">The stable feature key.</param>
    /// <param name="target">The affected element, or <see langword="null"/>.</param>
    /// <param name="action">What was written instead.</param>
    /// <param name="occurrences">How many elements the call stands for.</param>
    public void Add(
        string code,
        ConversionLossKind kind,
        LossSeverity severity,
        string feature,
        ElementRef? target,
        string action,
        int occurrences = 1)
    {
        _losses.Add(new ConversionLoss(code, kind, severity, feature, target, occurrences, action));
    }

    /// <summary>Builds the report of the losses added so far.</summary>
    /// <param name="sourceFormat">The format that the document came from.</param>
    /// <param name="targetFormat">The format that the document is converted to.</param>
    /// <returns>The aggregated report; the builder can go on adding losses.</returns>
    public ConversionReport Build(DocumentFormat sourceFormat, DocumentFormat targetFormat)
    {
        return new ConversionReport(sourceFormat, targetFormat, _losses);
    }
}
