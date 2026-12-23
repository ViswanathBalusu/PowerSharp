// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering;

/// <content>The limits of charts (spec 17 section 8.2).</content>
public sealed partial record RenderOptions
{
    /// <summary>Gets the most content of one chart that is drawn. The default is <see cref="ChartRenderLimits.Default"/>.</summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public ChartRenderLimits ChartLimits
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(ChartLimits));
    } = ChartRenderLimits.Default;
}
