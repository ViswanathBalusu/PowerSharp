// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.AgentInterface.Operations.SmartArt;

/// <summary>The errors of the SmartArt operations (spec 18 section 12.3, FR-SMA-320).</summary>
internal static class SmartArtErrors
{
    internal const string NotAFrame = "PSA1801";
    internal const string NodeNotFound = "PSA1802";
    internal const string UnknownLayout = "PSA1803";
    internal const string UnknownStyle = "PSA1804";
    internal const string InvalidTree = "PSA1805";
    internal const string CannotPromote = "PSA1806";
    internal const string CannotDemote = "PSA1807";
    internal const string MoveUnderItself = "PSA1808";
    internal const string PositionOutOfRange = "PSA1809";
    internal const string NotForLayout = "PSA1810";
    internal const string NoLayoutService = "PSA1811";
    internal const string UnknownShapeName = "PSA1812";
    internal const string DuplicateId = "PSA1813";
    internal const string UnknownGeometry = "PSA1814";
    internal const string NoPictureShape = "PSA1815";
    internal const string InconsistentOutline = "PSA1816";
    internal const string NoParagraphs = "PSA1817";
    internal const string NodesHidden = "PSA1818";

    internal static void Report(ValidationContext context, string code, string pointer, string? detail = null, string? target = null, IReadOnlyList<string>? expected = null, string? found = null)
    {
        context.Report(code, pointer, PsaCodes.Format(code, detail), target, expected, found, PsaCodes.DefaultHint(code));
    }
}
