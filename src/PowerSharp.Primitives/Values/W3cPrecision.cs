// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Values;

/// <summary>The six precisions of a W3CDTF date-time (FR-CORE-282). The order is that of increasing precision.</summary>
public enum W3cPrecision
{
    /// <summary>Year only, "YYYY".</summary>
    Year = 0,

    /// <summary>Year and month, "YYYY-MM".</summary>
    YearMonth = 1,

    /// <summary>Complete date, "YYYY-MM-DD".</summary>
    Date = 2,

    /// <summary>Date with hours and minutes, "YYYY-MM-DDThh:mm".</summary>
    Minutes = 3,

    /// <summary>Date with hours, minutes and seconds, "YYYY-MM-DDThh:mm:ss".</summary>
    Seconds = 4,

    /// <summary>Date with hours, minutes and a decimal fraction of the second, "YYYY-MM-DDThh:mm:ss.s".</summary>
    FractionalSeconds = 5,
}
