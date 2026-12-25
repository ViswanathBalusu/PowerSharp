// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Animation;
using PowerSharp.Export.Web.Diagnostics;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Web.Lint;

/// <summary>PSL3001: effects that the player of a page shows in a simpler way (spec 30 section 12.4, FR-WEB-347). The rule writes the slide to nowhere and takes what the exporter reports.</summary>
internal sealed class AnimationFallbackRule : ILintRule
{
    private const int MostNamed = 8;

    public LintRuleDescriptor Descriptor { get; } = new("PSL3001", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        var settings = ExportLintSettings.Of(context);
        Html5ExportOptions options = settings.Options as Html5ExportOptions ?? new Html5ExportOptions();
        if (settings.SkipsTrials || !options.AnimateShapes || !settings.Exports(context.Slide) || context.Slide.Timing is null)
        {
            return;
        }

        using var page = new MemoryStream();
        WebExportResult result = context.Presentation.SaveAsHtml5(
            page,
            options with
            {
                Pages = ExportPageSelection.FromRefs([ElementRef.Of(context.Slide)]) with { IncludeHidden = true },
                Resources = HtmlResourceMode.Embed,
                Player = options.Player with { ExternalScript = false },
                Media = options.Media with { Mode = HtmlMediaMode.Omit },
                Runtime = new ExportRuntimeOptions { Limits = options.Runtime.Limits },
            },
            context.CancellationToken);
        string code = DiagnosticDescriptors.AnimationEffectsFellBack.Code.ToString();
        ElementRef[] effects =
        [
            .. result.Summary.Diagnostics.Where(item => item.Code.ToString() == code)
                .Select(static item => ElementRef.TryParse(item.ElementRef, out ElementRef? reference) ? reference : null).OfType<ElementRef>().Distinct(),
        ];
        if (effects.Length > 0)
        {
            string[] names = [.. effects.Select(reference => NameOf(context.Presentation, reference)).Distinct(StringComparer.Ordinal)];
            context.Report(
                effects[0],
                "{count} effects play in a simpler way, without what the page cannot show: {presets} at {refs}.",
                [new LintValue("count", effects.Length), new LintValue("presets", List(names)), new LintValue("refs", List([.. effects.Select(static item => item.ToString())]))]);
        }
    }

    private static string NameOf(Presentation presentation, ElementRef reference)
    {
        _ = RefResolver.Default.TryResolve(presentation, reference, out object? found, out _);

        // The exporter may name a node inside of the effect.
        for (var node = found as TimeNode; node is not null; node = node.Parent as TimeNode)
        {
            if (node.Timing is { PresetClass: { } effectClass, PresetId: { } id })
            {
                return EffectPresets.Find(effectClass, id)?.Name ?? "custom";
            }
        }

        return "custom";
    }

    private static string List(string[] items)
    {
        return string.Join(", ", items.Take(MostNamed)) + (items.Length > MostNamed ? " and more" : string.Empty);
    }
}
