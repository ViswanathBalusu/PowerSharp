// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

public sealed partial class Presentation
{
    /// <summary>
    /// Gets or sets a value indicating whether the formatting and the labels of chart points follow the cells of the points when rows or columns move in the workbook, and not the position of the
    /// points. <see langword="false"/> when a file does not say it.
    /// </summary>
    public bool ChartPropertiesFollowDataPoint
    {
        get => _settings.ChartTrackingRefBased ?? false;
        set
        {
            if (value != ChartPropertiesFollowDataPoint)
            {
                _settings.ChartTrackingRefBased = value;
            }
        }
    }
}
