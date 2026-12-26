// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Ai;

/// <summary>
/// Makes the tools with which an AI model reads, changes, checks and renders the decks of a <see cref="PresentationSession"/> (spec 39 section 4,
/// FR-AIS-010). They are <see cref="AIFunction"/> objects, so every chat client that calls functions and Microsoft Agent Framework agents take them as they are.
/// </summary>
/// <example>
/// <code>
/// using var session = new PresentationSession();
/// await session.CreateAsync("Plan");
/// var options = new ChatOptions { Tools = [.. PowerSharpTools.Create(new ToolsetOptions { Session = session })] };
/// ChatResponse answer = await functionInvokingClient.GetResponseAsync("Add a slide about our goals.", options);
/// </code>
/// </example>
public static class PowerSharpTools
{
    // The one list of built-in tools, in the order in which they are offered.
    private static readonly Func<ToolsetOptions, PowerSharpToolFunction>[] s_builtIn =
    [
        static options => new DescribePresentationTool(options),
        static options => new DescribeSlideTool(options),
        static options => new DescribeTemplateTool(options),
        static options => new FindTextTool(options),
        static options => new RenderSlideTool(options),
        static options => new RenderContactSheetTool(options),
        static options => new LintTool(options),
        static options => new ApplyOperationsTool(options),
        static options => new BuildFromOutlineTool(options),
        static options => new UndoTool(options),
        TextReadTool.Layout,
        TextReadTool.Measure,
        TextReadTool.Formatting,
        static options => new GetSchemaTool(options),
    ];

    // The reports of spec 40 section 12, which ToolsetOptions.IncludeReportTools adds.
    private static readonly Func<ToolsetOptions, PowerSharpToolFunction>[] s_reports =
    [
        static options => new InspectTool(options),
        static options => new ScanTool(options),
        static options => new CheckAccessibilityReportTool(options),
        static options => new CheckBrandTool(options),
        static options => new DeriveBrandTool(options),
    ];

    // The other tools of spec 40 section 12, which ToolsetOptions.IncludeEnhancementTools adds.
    private static readonly Func<ToolsetOptions, PowerSharpToolFunction?>[] s_enhancements =
    [
        static options => new DiffDecksToolFunction(options),
        static options => new MergeDecksToolFunction(options),
        static options => new SanitizeToolFunction(options),
        static options => new BindTemplateToolFunction(options),
        static options => new BindingSchemaToolFunction(options),
        static options => options.MarkdownImporter is null ? null : new ImportMarkdownToolFunction(options),
        static options => new DescribeImportSourceTool(options),
        static options => new PseudoLocalizeToolFunction(options),
        static options => new PreviewReflowToolFunction(options),
        static options => new ExportDeckAsCodeToolFunction(options),
        static options => new ImportDeckAsCodeToolFunction(options),
        static options => new ExportXliffToolFunction(options),
        static options => new ExportOperationLogToolFunction(options),
        static options => new EstimateRehearsalToolFunction(options),
        static options => options.ProvenanceReader is null ? null : new ReadProvenanceToolFunction(options),
        AddProvenanceToolFunction.Create,
    ];

    /// <summary>Makes the tools.</summary>
    /// <param name="options">The session and the settings.</param>
    /// <returns>The tools, always in the same order: the built-in ones, then those of <see cref="ToolsetOptions.AdditionalTools"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The options are invalid or have no session, two tools have the same name, a tool has the name of one that only an agent host offers (<c>ask_user</c>,
    /// <c>update_plan</c>), or <see cref="ToolsetOptions.Include"/> or
    /// <see cref="ToolsetOptions.Exclude"/> names a tool that does not exist.
    /// </exception>
    public static IReadOnlyList<AIFunction> Create(ToolsetOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        if (options.Session is null)
        {
            throw new ArgumentException("The tools need a session: set ToolsetOptions.Session.", nameof(options));
        }

        var all = new List<AIFunction>();
        foreach (Func<ToolsetOptions, PowerSharpToolFunction> create in options.IncludeReportTools ? s_builtIn.Concat(s_reports) : s_builtIn)
        {
            all.Add(create(options));
        }

        if (options.IncludeEnhancementTools)
        {
            all.AddRange(s_enhancements.Select(create => create(options)).OfType<PowerSharpToolFunction>());
        }

        if (options.Exporter is not null)
        {
            all.Add(new ExportTool(options));
        }

        if (options is { IncludeFeatureTools: true, Features: { } features })
        {
            all.AddRange(FeatureTools.Create(options, features));
        }

        all.AddRange(options.AdditionalTools);
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (AIFunction tool in all)
        {
            if (tool is null)
            {
                throw new ArgumentException("AdditionalTools must not contain null.", nameof(options));
            }

            if (ReservedToolNames.Contains(tool.Name))
            {
                throw new ArgumentException("The name '" + MessageText.Sanitize(tool.Name) + "' belongs to a tool of the agent host.", nameof(options));
            }

            if (!names.Add(tool.Name))
            {
                throw new ArgumentException("Two tools have the name '" + MessageText.Sanitize(tool.Name) + "'.", nameof(options));
            }
        }

        RequireKnown(options.Include, names, nameof(ToolsetOptions.Include), nameof(options));
        RequireKnown(options.Exclude, names, nameof(ToolsetOptions.Exclude), nameof(options));
        HashSet<string>? include = options.Include is { } included ? new(included, StringComparer.Ordinal) : null;
        var exclude = new HashSet<string>(options.Exclude, StringComparer.Ordinal);
        _ = all.RemoveAll(tool =>
            (include is not null && !include.Contains(tool.Name))
            || exclude.Contains(tool.Name)
            || (options.ReadOnly && tool is PowerSharpToolFunction { Annotations.ReadOnly: false } && !options.AdditionalTools.Contains(tool)));
        return all.AsReadOnly();
    }

    // A name with a typing mistake would otherwise offer, or hide, less than the host believes.
    private static void RequireKnown(IReadOnlyCollection<string>? wanted, HashSet<string> names, string property, string parameterName)
    {
        foreach (string name in wanted ?? [])
        {
            // A tool that needs a model can be named also where there is none.
            if (!names.Contains(name) && !FeatureTools.Names.Contains(name, StringComparer.Ordinal))
            {
                throw new ArgumentException(property + " names the tool '" + MessageText.Sanitize(name) + "', which does not exist.", parameterName);
            }
        }
    }
}
