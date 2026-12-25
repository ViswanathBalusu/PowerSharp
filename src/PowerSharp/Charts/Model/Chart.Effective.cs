// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.RichText;

namespace PowerSharp.Charts;

/// <content>The effective formatting (spec 16 section 6.1).</content>
public sealed partial class Chart
{
    private static readonly EffectiveGroup<Chart, EffectiveChart> s_effective = new("EffectiveChart", static chart => new EffectiveChart(chart));

    /// <summary>Gets or sets a value indicating whether Office 2007 wrote the file, which some defaults depend on.</summary>
    internal bool IsOffice2007 { get; set; }

    /// <summary>Gets or sets a value indicating whether the style has the form of Office 2010 (<c>c14:style</c>), as the writer gives it to every new chart. PowerPoint then uses the defaults of Office 2007 too.</summary>
    internal bool HasOffice2010Style { get; set; } = true;

    /// <summary>Gets the effective formatting of the chart and its elements (FR-CHM-010).</summary>
    /// <returns>An immutable snapshot, cached until the presentation changes. Safe to call from several threads while nothing changes the presentation.</returns>
    public EffectiveChart GetEffective()
    {
        return s_effective.Get(this);
    }

    /// <summary>Formats all text of the chart: gives the declared properties to the text format of the chart, which every other text inherits (FR-CHM-195).</summary>
    /// <param name="properties">The properties. Those that are <see langword="null"/> stay as they are; hyperlinks are ignored.</param>
    /// <param name="clearOverrides">Whether titles, labels, axes, the legend and the data table lose their own values of these properties, so that they follow. Without it they keep them.</param>
    /// <exception cref="ArgumentNullException"><paramref name="properties"/> is <see langword="null"/>.</exception>
    /// <remarks>The title of the chart is 1.2 times as large as the size given here, as in PowerPoint.</remarks>
    public void SetTextProperties(RunProperties properties, bool clearOverrides = false)
    {
        ArgumentNullException.ThrowIfNull(properties);
        ChartTextProperties.Set(this, properties, clearOverrides);
    }
}
