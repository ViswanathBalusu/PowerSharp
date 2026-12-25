// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.OutOfScope;

/// <summary>
/// The request keys of the register that code looks up by name. <c>OutOfScopeRegisterTests</c> proves that every key is in the register, so a
/// rename in <c>docs/out-of-scope/register.json</c> fails a test instead of silently turning a refusal into a generic error.
/// </summary>
internal static class OutOfScopeKeys
{
    /// <summary>SWF export: the <c>.swf</c> extension and the format name.</summary>
    public const string Swf = "swf";

    /// <summary>PowerPoint 95: the format (<c>DocumentFormat.Ppt95</c>).</summary>
    public const string PowerPoint95 = "ppt95";

    /// <summary>A map-chart change that needs geodata PowerSharp cannot obtain.</summary>
    public const string MapChartGeodata = "map-chart-geodata";
}
