// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint.Style;

/// <summary>PSL1010: more effects on one shape than can be told apart.</summary>
internal sealed class EffectClutterRule : ILintRule
{
    private const string Maximum = "maxEffects";

    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL1010",
        LintRuleTarget.Slide,
        [new LintThreshold(Maximum, 3, 0, 8, "The number of effects that one shape may have.")]);

    public void Check(LintContext context)
    {
        int maximum = (int)context.GetThreshold(Maximum);
        foreach (Shape shape in StyleRules.Formatted(context))
        {
            if (shape.GetEffectiveFormat().Effects.Value is not EffectList list)
            {
                continue;
            }

            List<string> names = StyleRules.NamesOf(list);
            if (names.Count <= maximum)
            {
                continue;
            }

            // The shadows and the glow, which come last, are what is meant to stay.
            var reference = ElementRef.Of(shape);
            string json = "{" + string.Join(',', names.Take(names.Count - maximum).Select(static name => "\"" + name + "\":null")) + "}";
            context.Report(reference, "The shape has {effects} effects.", [new LintValue("effects", names.Count)], [StyleRules.Effects(reference, json)]);
        }
    }
}
