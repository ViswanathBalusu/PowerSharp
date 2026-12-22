// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Unicode;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint.Rules;

/// <summary>
/// PSL4001 (spec 40 FR-ENH-102, FR-ENH-910): the effective typeface of a run or field is not an allowed family of the brand kit. The
/// Latin, East Asian and complex-script slots are judged each on the characters of the text that use it; symbol fonts are not judged.
/// It reports nothing without a kit or when the kit allows every font.
/// </summary>
internal sealed class FontFamilyRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL4001", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        if (context.Options.BrandKit is not { AllowedFonts.Count: > 0 } kit || !ElementRef.TryOf(context.Slide, out ElementRef? slide))
        {
            return;
        }

        var allowed = new HashSet<string>(kit.AllowedFonts, StringComparer.OrdinalIgnoreCase);
        foreach (Shape shape in BrandContent.Shapes(context.Slide))
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            ElementRef shapeRef = shape.Id == 0 ? slide : slide.Append(RefStep.Shape(shape.Id));
            var reported = new HashSet<(ElementRef, string, string)>();
            foreach ((string text, EffectiveRunProperties run, ElementRef target) in BrandContent.Text(shape, shapeRef))
            {
                var slots = new FontSlot[text.Length];
                CoreUnicode.ClassifyFontSlots(text, slots, run.Language, run.AlternateLanguage, run.Symbol is not null);
                foreach ((FontSlot slot, string name, string typeface) in (ReadOnlySpan<(FontSlot, string, string)>)[
                    (FontSlot.Latin, "latin", run.Latin.Typeface),
                    (FontSlot.EastAsian, "eastAsian", run.EastAsian.Typeface),
                    (FontSlot.ComplexScript, "complexScript", run.ComplexScript.Typeface)])
                {
                    if (typeface.Length > 0 && Array.IndexOf(slots, slot) >= 0 && !allowed.Contains(typeface) && reported.Add((target, name, typeface)))
                    {
                        context.Report(target, "The {slot} typeface is {font}.", [new LintValue("font", typeface), new LintValue("slot", name)]);
                    }
                }
            }
        }
    }
}
