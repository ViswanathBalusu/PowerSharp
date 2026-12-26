// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Options;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Pptx;

namespace PowerSharp.Ai;

/// <summary>The arguments <c>odpSaveOptions</c> (spec 23 section 12.2, FR-ODP-502, FR-ODP-503) and <c>pptSaveOptions</c> (spec 22 section 12.2, FR-PPT-502, FR-PPT-503) and <c>package</c> (spec 06 section 12.2) of a tool that saves decks.</summary>
internal static class OdpSaveArgument
{
    /// <summary>Reads the options.</summary>
    /// <param name="given">The argument.</param>
    /// <param name="pointer">Its JSON Pointer.</param>
    /// <param name="format">The format of the save.</param>
    /// <returns>The options, with a collector for the report of the save.</returns>
    /// <exception cref="ToolFailureException">The options are wrong, or the format has no use for them.</exception>
    internal static OdpSaveOptions Read(JsonElement given, string pointer, DocumentFormat format)
    {
        if (format is not (DocumentFormat.Odp or DocumentFormat.Otp or DocumentFormat.Fodp))
        {
            throw new ToolFailureException(ToolError.Of(OdpSaveOptionsJson.InvalidValue, "The options are for .odp, .otp and .fodp.") with { Pointer = pointer, Hint = "Leave the options out for this extension." });
        }

        if (!OdpSaveOptionsJson.TryRead(given, out OdpSaveOptionsJson? options, out IReadOnlyList<OpError> errors) || (errors = options.Validate(format)).Count > 0)
        {
            throw new ToolFailureException(ToolError.From(errors[0], pointer));
        }

        return options.ToOptions() with { ReportCollector = new ConversionReportCollector() };
    }

    /// <summary>Reads the options of a file of PowerPoint 97 to 2003.</summary>
    /// <param name="given">The argument.</param>
    /// <param name="pointer">Its JSON Pointer.</param>
    /// <param name="format">The format of the save.</param>
    /// <returns>The options, with a collector for the report of the save.</returns>
    /// <exception cref="ToolFailureException">The options are wrong, or the format has no use for them.</exception>
    internal static PptSaveOptions ReadPpt(JsonElement given, string pointer, DocumentFormat format)
    {
        if (format is not (DocumentFormat.Ppt or DocumentFormat.Pps or DocumentFormat.Pot))
        {
            throw new ToolFailureException(ToolError.Of(PptSaveOptionsSchema.InvalidValue, "The options are for .ppt, .pps and .pot.") with { Pointer = pointer, Hint = "Leave the options out for this extension." });
        }

        if (!PptSaveOptionsSchema.TryRead(given, out PreviewConversionOptions? options, out IReadOnlyList<OpError> errors))
        {
            throw new ToolFailureException(ToolError.From(errors[0], pointer));
        }

        return PreviewConversionOperations.ToOptions(options) with { ReportCollector = new ConversionReportCollector() };
    }

    /// <summary>Reads the options of the package of a PPTX file (spec 06 section 12.2, FR-PKG-501).</summary>
    /// <param name="given">The argument.</param>
    /// <param name="pointer">Its JSON Pointer.</param>
    /// <param name="format">The format of the save.</param>
    /// <param name="presentation">The deck to save.</param>
    /// <param name="cancellationToken">Cancels the comparison with the deck.</param>
    /// <returns>The options.</returns>
    /// <exception cref="ToolFailureException">The options are wrong, the deck does not allow them, or the format has no use for them.</exception>
    internal static PptxSaveOptions ReadPackage(JsonElement given, string pointer, DocumentFormat format, Presentation presentation, CancellationToken cancellationToken)
    {
        if (!PptxVariants.IsPptxFamily(format) || format == DocumentFormat.PptxFlatXml)
        {
            throw new ToolFailureException(ToolError.Of(PackageOptionsParser.UnknownOption, "The options are for files of the PPTX family.") with { Pointer = pointer, Hint = "Leave the options out for this extension." });
        }

        return PackageOptionsParser.Parse(given, PackageDeckFacts.Of(presentation, cancellationToken), out IReadOnlyList<OpError> errors) is { } package
            ? PackageOptionsParser.Apply(package, new PptxSaveOptions())
            : throw new ToolFailureException(ToolError.From(errors[0], pointer));
    }

    /// <summary>Gives the failure of a save that would lose content while the policy is <c>fail</c>.</summary>
    /// <param name="format">The format of the save.</param>
    /// <param name="pointer">The JSON Pointer of the options.</param>
    /// <param name="report">What would be lost.</param>
    /// <returns>The failure, which carries the report.</returns>
    internal static ToolFailureException Refused(DocumentFormat format, string pointer, ConversionReport report)
    {
        string code = format is DocumentFormat.Ppt or DocumentFormat.Pps or DocumentFormat.Pot ? PptSaveOptionsSchema.LossRejected : OdpSaveOptionsJson.LossRejected;
        return new ToolFailureException(ToolError.Of(code) with { Pointer = pointer + "/lossPolicy", Found = "fail", Report = report.ToJson() });
    }
}
