// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.AgentInterface.Operations.Charts;

/// <summary>The error codes of the chart operations (spec 16 section 12.4, FR-CHM-431).</summary>
internal static class ChartErrorCodes
{
    public const string UnknownChartType = "PSA1601";
    public const string DataShapeInvalid = "PSA1602";
    public const string CombinationNotAllowed = "PSA1603";
    public const string IndexOutOfRange = "PSA1604";
    public const string DataParseError = "PSA1605";
    public const string NotSupportedByKind = "PSA1606";
    public const string AxisNotFound = "PSA1607";
    public const string InvalidNumberFormat = "PSA1608";
    public const string FormulaSyntax = "PSA1609";
    public const string CircularReference = "PSA1610";
    public const string InvalidCellReference = "PSA1611";
    public const string ResolverRequired = "PSA1612";
    public const string LabelPositionNotAllowed = "PSA1613";
    public const string InvalidManualLayout = "PSA1614";
    public const string PivotChart = "PSA1615";
    public const string WorkbookNotEditable = "PSA1616";
    public const string ExtendedNotSupported = "PSA1617";
    public const string TableNotUsable = "PSA1618";
    public const string LimitExceeded = "PSA1619";
    public const string UnknownStyleOrPalette = "PSA1620";
    public const string NoWorkbook = "PSA1621";
    public const string OutOfRange = "PSA3806";

    public static IReadOnlyList<string> Codes { get; } =
    [
        UnknownChartType, DataShapeInvalid, CombinationNotAllowed, IndexOutOfRange, DataParseError, NotSupportedByKind, AxisNotFound,
        InvalidNumberFormat, FormulaSyntax, CircularReference, InvalidCellReference, ResolverRequired, LabelPositionNotAllowed,
        InvalidManualLayout, PivotChart, WorkbookNotEditable, ExtendedNotSupported, TableNotUsable, LimitExceeded, UnknownStyleOrPalette,
        NoWorkbook,
    ];
}
