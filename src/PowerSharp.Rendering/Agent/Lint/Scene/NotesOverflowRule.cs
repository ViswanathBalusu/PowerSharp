// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Text;
using PowerSharp.Shapes;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Lint;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>PSL2404: notes that are longer than their placeholder on the notes page, so that they are cut off or go on on further pages (spec 24 section 12.3).</summary>
internal sealed class NotesOverflowRule(ILayoutMeasurement measurement) : ILintRule
{
    private const string Tolerance = "tolerance";

    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL2404", LintRuleTarget.Slide, [new LintThreshold(Tolerance, 1, 0, 1000, "The overflow, in points, that is not reported.")], requiresLayout: true);

    public void Check(LintContext context)
    {
        if (context.Slide.Notes is not { } notes
            || NotesBodyEmitter.FindShape(notes) is not { TextBody: { } body }
            || !PlaceholderFilter.HasContent(body)
            || !ElementRef.TryOf(body, out ElementRef? reference)
            || TextFrame.Of(body, context.CancellationToken) is not { } frame)
        {
            return;
        }

        IFontProvider fonts = FontResolutionRules.GetFonts(context, measurement);
        float excess = GetExcess(frame.BuildInput().Box.Autofit);
        if (!(excess > context.GetThreshold(Tolerance)))
        {
            return;
        }

        // Text that is as small as autofit makes it gets no smaller.
        bool helps = GetExcess(new LayoutAutofit(LayoutAutofitKind.Normal, IsStale: true)) < excess;
        DeckOperation[] fix = helps ? [new SetAutofitOperation { Target = reference.ToString(), Mode = AutofitModeJson.Normal }] : [];
        context.Report(reference, "The notes are {points} points too high.", [new LintValue("points", Math.Round((double)excess, 1, MidpointRounding.ToEven))], fix);

        float GetExcess(LayoutAutofit autofit)
        {
            return frame.LayOut(fonts, autofit, context.CancellationToken).Overflow.ExcessHeightPt;
        }
    }
}
