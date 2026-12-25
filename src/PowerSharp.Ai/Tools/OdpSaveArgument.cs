// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;

namespace PowerSharp.Ai;

/// <summary>The argument <c>odpSaveOptions</c> of a tool that saves decks (spec 23 section 12.2, FR-ODP-502, FR-ODP-503).</summary>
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

    /// <summary>Gives the failure of a save that would lose content while the policy is <c>fail</c>.</summary>
    /// <param name="pointer">The JSON Pointer of the options.</param>
    /// <param name="report">What would be lost.</param>
    /// <returns>The failure, which carries the report.</returns>
    internal static ToolFailureException Refused(string pointer, ConversionReport report)
    {
        return new ToolFailureException(ToolError.Of(OdpSaveOptionsJson.LossRejected) with { Pointer = pointer + "/lossPolicy", Found = "fail", Report = report.ToJson() });
    }
}
