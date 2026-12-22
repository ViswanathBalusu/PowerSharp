// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.AgentInterface.Operations.Media;

/// <summary>The errors of the media operations, PSA1501 to PSA1517 (spec 15 section 12.4).</summary>
internal static class MediaOperationErrors
{
    internal const string UnrecognizedMedia = "PSA1501";
    internal const string SourceNotFound = "PSA1502";
    internal const string TimeOutOfRange = "PSA1503";
    internal const string InvalidCaptions = "PSA1504";
    internal const string LinkNotAllowed = "PSA1506";
    internal const string NoCaptionGenerator = "PSA1512";
    internal const string UnsupportedTarget = "PSA1514";
    internal const string CaptionsNotGenerated = "PSA1517";

    internal static void Report(ValidationContext context, string code, string pointer, string? detail = null, string? target = null, IReadOnlyList<string>? expected = null, string? found = null)
    {
        context.Report(code, pointer, PsaCodes.Format(code, detail), target, expected, found, PsaCodes.DefaultHint(code));
    }

    internal static void OutOfRange(ValidationContext context, string pointer, string detail, string hint)
    {
        context.Report(PsaCodes.ValueOutOfRange, pointer, detail, null, null, null, hint);
    }
}
