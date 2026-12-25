// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;

namespace PowerSharp.Export.Svg.Lint;

/// <summary>PSL2901: effects that are no filters in the file: they become images, or are gone when the request drops effects (spec 29 section 12.3, FR-SVG-155).</summary>
internal sealed class SvgEffectsRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL2901", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        // Who asks for images of all effects knows it.
        SvgEffectsMode mode = SvgTrial.OptionsOf(context).Effects;
        if (mode == SvgEffectsMode.RasterIslands || !SvgTrial.IsWanted(context))
        {
            return;
        }

        SvgWriteLog log = SvgTrial.Write(context);
        if (log.Effects.Count > 0)
        {
            context.Report(
                ElementRef.Of(context.Slide),
                "{effects} effects are {result}: {kinds}.",
                [
                    new LintValue("effects", log.Effects.Values.Sum()),
                    new LintValue("result", mode == SvgEffectsMode.Drop ? "left out" : "written as images"),
                    new LintValue("kinds", string.Join(", ", log.Effects.Select(static pair => JsonNamingPolicy.CamelCase.ConvertName(pair.Key) + " " + pair.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)))),
                ]);
        }
    }
}
