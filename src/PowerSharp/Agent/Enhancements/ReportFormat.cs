// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Enhancements;

/// <summary>How a report tool writes its report (spec 40 FR-ENH-906): both have the same findings with the same refs.</summary>
internal enum ReportFormat
{
    /// <summary>The compact JSON report of the tool, the default.</summary>
    Json,

    /// <summary>A SARIF 2.1.0 log of the findings.</summary>
    Sarif,
}

/// <summary>Reads the parameter <c>format</c>, which every report tool has.</summary>
internal static class ReportFormats
{
    /// <summary>The JSON Pointer of the parameter in a request.</summary>
    internal const string Pointer = "/format";

    /// <summary>Reads a format.</summary>
    /// <param name="text"><c>json</c>, <c>sarif</c> or <see langword="null"/> for the default; case matters.</param>
    /// <param name="format">The format.</param>
    /// <param name="error">What is wrong with <paramref name="text"/>, or an empty text.</param>
    /// <returns><see langword="true"/> when it is a format.</returns>
    internal static bool TryParse(string? text, out ReportFormat format, out string error)
    {
        format = text == "sarif" ? ReportFormat.Sarif : ReportFormat.Json;
        bool isKnown = text is null or "json" or "sarif";
        error = isKnown ? string.Empty : "'" + MessageText.Sanitize(text) + "' is not a format. The formats are json, sarif.";
        return isKnown;
    }
}
