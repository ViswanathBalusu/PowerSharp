// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf.Crypto;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Vba;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>A document that is ready to be written, with everything that it loses (spec 23 section 8, FR-ODP-400).</summary>
/// <param name="Document">The parts and files, or <see langword="null"/> when the loaded file is written again.</param>
/// <param name="Unchanged">The loaded file, when it is written again byte for byte (<see cref="SignaturePolicy"/>), or <see langword="null"/>.</param>
/// <param name="Report">What is lost.</param>
/// <param name="Failure">The first loss that ends the save, or <see langword="null"/>.</param>
internal sealed record OdfConversionPlan(OdfDocumentComposer? Document, IBlobSource? Unchanged, ConversionReport Report, ConversionLoss? Failure)
{
    /// <summary>Gets the losses of the report before they are merged, one for each element.</summary>
    public IReadOnlyList<ConversionLoss> ElementLosses { get; init; } = [];

    /// <summary>Writes the document.</summary>
    /// <param name="output">The stream.</param>
    /// <param name="encryptor">Encrypts the entries, or <see langword="null"/> for a plain document.</param>
    public void Write(Stream output, OdfEntryEncryptor? encryptor)
    {
        if (Unchanged is null)
        {
            Document!.Write(output, encryptor);
            return;
        }

        using Stream file = Unchanged.OpenRead();
        file.CopyTo(output);
    }
}

/// <summary>Plans the save of a presentation as an OpenDocument presentation (T23.18.01, FR-ODP-400).</summary>
/// <remarks>
/// The plan is not an estimate: the parts are made in memory by the same writers that a save uses, and each writer says what it cannot write. So the report of
/// a preview is the report of the save, and nothing is lost that no rule thought of.
/// </remarks>
internal static class OdfConversionPlanner
{
    /// <summary>Plans a save.</summary>
    /// <param name="presentation">The presentation; it is not changed.</param>
    /// <param name="options">The options, validated; <paramref name="format"/> decides on <see cref="OdpSaveOptions.Flat"/> and <see cref="OdpSaveOptions.Template"/>.</param>
    /// <param name="format">The format.</param>
    /// <param name="scope">The operation.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="ArgumentException">The format is not an OpenDocument presentation format, or a slide is not of the presentation.</exception>
    public static OdfConversionPlan Plan(Presentation presentation, SaveOptions options, DocumentFormat format, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        if (format is not (DocumentFormat.Odp or DocumentFormat.Otp or DocumentFormat.Fodp))
        {
            throw new ArgumentException(FormattableString.Invariant($"The format {format} is not an OpenDocument presentation format; the formats are Odp, Otp and Fodp."), nameof(format));
        }

        OdpSaveOptions effective = options.Odp with { Flat = format == DocumentFormat.Fodp, Template = format == DocumentFormat.Otp };
        effective.Validate();
        var losses = OdfSaveLosses.CreateCollector(scope);
        if (SignaturePolicy.FindUnchangedFile(presentation, options, format) is { } unchanged)
        {
            return new OdfConversionPlan(null, unchanged, losses.Build(format, OdfTargetProfile.From(effective)), null);
        }

        var document = OdfDocumentComposer.Compose(presentation, options, effective, Select(presentation, options.Slides), losses, scope);
        document.Rehearse();
        ConversionReport report = losses.Build(presentation.SourceFormat ?? DocumentFormat.Unknown, document.Profile);
        ConversionLoss? failure = null;
        if (effective.LossPolicy == ConversionLossPolicy.Fail)
        {
            foreach (ConversionLoss loss in report.Losses)
            {
                if (loss.Severity > LossSeverity.Info)
                {
                    failure = loss;
                    break;
                }
            }
        }

        return new OdfConversionPlan(document, null, report, failure) { ElementLosses = losses.List(document.Profile) };
    }

    /// <summary>Plans a save, delivers the report and ends the save when the policy asks for that, before a byte is written.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options.</param>
    /// <param name="format">The format.</param>
    /// <param name="scope">The operation, whose diagnostics receive the losses.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="FeatureNotSupportedException">
    /// The policy is <see cref="ConversionLossPolicy.Fail"/> and something would be lost, or the presentation has a VBA project that the options do not let a save drop (FR-VBA-100).
    /// </exception>
    /// <exception cref="InvalidOperationException">The caller wants no signature to be left out, and one would be.</exception>
    public static OdfConversionPlan PlanForSave(Presentation presentation, SaveOptions options, DocumentFormat format, OperationScope scope)
    {
        _ = MacroFreeSavePolicy.Decide(format, presentation.VbaProject, MacroFreeSavePolicy.Resolve(options, format), scope);
        OdfConversionPlan plan = Plan(presentation, options, format, scope);
        options.Odp.ReportCollector?.Deliver(plan.Report);
        if (plan.Failure is { } failure)
        {
            Fail(failure, format, scope.Diagnostics);
        }

        SignaturePolicy.RequireKept(plan.Report, options, format);
        plan.Report.ReportDiagnostics(scope.Diagnostics);
        return plan;
    }

    /// <summary>Gives the losses of a save without writing anything (IR-ODP-003).</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options.</param>
    /// <param name="format">The format.</param>
    /// <param name="cancellationToken">A token that cancels the plan.</param>
    /// <returns>The report.</returns>
    public static ConversionReport Preview(Presentation presentation, SaveOptions options, DocumentFormat format, CancellationToken cancellationToken)
    {
        return PlanOnly(presentation, options, format, cancellationToken).Report;
    }

    /// <summary>Gives the losses of a save for each element, without writing anything, for the lint rules (FR-ODP-504).</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options.</param>
    /// <param name="format">The format.</param>
    /// <param name="cancellationToken">A token that cancels the plan.</param>
    /// <returns>The losses.</returns>
    public static IReadOnlyList<ConversionLoss> ListLosses(Presentation presentation, SaveOptions options, DocumentFormat format, CancellationToken cancellationToken)
    {
        return PlanOnly(presentation, options, format, cancellationToken).ElementLosses;
    }

    private static OdfConversionPlan PlanOnly(Presentation presentation, SaveOptions options, DocumentFormat format, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        using var scope = new OperationScope(options.Limits, options.Diagnostics.CreateReporter(), options.Progress, options.TimeProvider, cancellation: cancellationToken);
        return scope.Run(plan => Plan(presentation, options, format, plan));
    }

    private static List<Slide> Select(Presentation presentation, IReadOnlyList<Slide>? requested)
    {
        if (requested is null)
        {
            return [.. presentation.Slides];
        }

        var wanted = new HashSet<Slide>(requested, ReferenceEqualityComparer.Instance);
        var slides = new List<Slide>(wanted.Count);
        foreach (Slide slide in presentation.Slides)
        {
            if (wanted.Contains(slide))
            {
                slides.Add(slide);
            }
        }

        if (slides.Count != wanted.Count)
        {
            throw new ArgumentException("SaveOptions.Slides holds a slide that is not a slide of the presentation that is saved.", nameof(requested));
        }

        return slides;
    }

    private static void Fail(ConversionLoss loss, DocumentFormat format, DiagnosticsReporter reporter)
    {
        var code = DiagnosticCode.Parse(loss.Code, CultureInfo.InvariantCulture);
        string target = loss.Target?.ToString() ?? "(no ref)";
        string extension = format switch { DocumentFormat.Fodp => ".fodp", DocumentFormat.Otp => ".otp", _ => ".odp" };
        string message = "Saving as " + extension + " would lose '" + MessageText.Sanitize(loss.Feature) + "' (" + MessageText.Sanitize(loss.Action) + ") at " + target
            + ", and the loss policy is Fail.";
        var exception = new FeatureNotSupportedException(code, message);
        exception.Data[PptErrors.FormatDataKey] = format.ToString();
        if (loss.Target is not null)
        {
            exception.Data[PptConversionPlanner.ElementRefDataKey] = target;
        }

        DiagnosticCategory category = CodeCatalog.TryGet(code, out CodeInfo? info) && info.Category is { } registered ? registered : DiagnosticCategory.DataLoss;
        reporter.ReportAndThrow(
            new Diagnostic
            {
                Code = code,
                Severity = DiagnosticSeverity.Error,
                Category = category,
                Message = message,
                ElementRef = loss.Target?.ToString(),
                Occurrences = loss.Occurrences,
            },
            exception);
    }
}
