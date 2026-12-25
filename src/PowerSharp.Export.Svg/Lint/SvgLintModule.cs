// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.IO;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Svg.Lint;

/// <summary>
/// The rules of the profiles <c>export:svg</c> and <c>export:emf</c> that need the writers (spec 29 section 12.3): PSL2901, PSL2902 and PSL2903. Register it next to the other modules with
/// <see cref="LintRuleRegistryBuilder.Add"/>; without it a run with a profile notes that the rules are not there.
/// </summary>
public sealed class SvgLintModule : ILintRuleModule
{
    /// <inheritdoc/>
    public string Name => "PowerSharp.Export.Svg";

    /// <inheritdoc/>
    public IReadOnlyList<ILintRule> Rules { get; } = [new SvgEffectsRule(), new SvgOutlinedTextRule(), new EmfGdiFallbackRule()];
}

/// <summary>Writes a slide to nowhere, so that a rule sees what the writer decides.</summary>
internal static class SvgTrial
{
    // The images of the trial are not kept, so they are as small as the options allow.
    internal const float Dpi = 72f;

    /// <summary>Gets the options of the export, or its defaults.</summary>
    public static SvgExportOptions OptionsOf(LintContext context)
    {
        return (ExportLintSettings.Of(context).Options as SvgDeckOptions)?.Svg ?? SvgExportOptions.Default;
    }

    /// <summary>Tells whether a rule that writes a slide has something to do.</summary>
    public static bool IsWanted(LintContext context)
    {
        var settings = ExportLintSettings.Of(context);
        return !settings.SkipsTrials && settings.Exports(context.Slide);
    }

    /// <summary>Writes the slide of a run; the rules share what was noted.</summary>
    public static SvgWriteLog Write(LintContext context)
    {
        return context.GetShared("PowerSharp.Export.Svg:" + context.Slide.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), () =>
        {
            var log = new SvgWriteLog();
            SvgExportOptions options = OptionsOf(context);
            using var file = new MemoryStream();
            _ = context.Slide.SaveAsSvg(
                file,
                options with
                {
                    Log = log,
                    RasterIslandDpi = Dpi,
                    Images = SvgResourceMode.DataUri,
                    Fonts = options.Fonts == SvgFontMode.Link ? SvgFontMode.EmbedWoff2 : options.Fonts,
                    Resources = null,
                    ResourceUrl = null,
                    Callbacks = null,
                    Runtime = new ExportRuntimeOptions { Limits = options.Runtime.Limits },
                },
                context.CancellationToken);
            return log;
        });
    }
}
