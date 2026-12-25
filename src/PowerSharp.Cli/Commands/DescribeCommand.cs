// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Cli.Parsing;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Lint;
using PowerSharp.Rendering.Text;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Cli.Commands;

/// <summary><c>describe</c> (FR-LOW-149): the <see cref="DeckView"/> or the <see cref="TemplateView"/>, as the tools <c>describe_presentation</c> and <c>describe_template</c> give them.</summary>
internal static class DescribeCommand
{
    private static readonly string[] s_viewOptions = ["detail", "scope", "max-tokens"];

    /// <summary>Gets the command.</summary>
    public static CommandSpec Spec { get; } = new(
        "describe",
        "Describe a presentation or its layouts for a language model.",
        "<input> [--detail level] [--scope ref] [--max-tokens n] [--format json|prompt] [--template]",
        1,
        1,
        [
            new("detail", "outline, content (default), layout, style or full.", "level"),
            new("scope", "Describe only this element, such as slide:256 or slide#1. Can be repeated.", "ref", Repeatable: true),
            new("max-tokens", "Shorten the view until its JSON has at most this many estimated tokens.", "n"),
            new("format", "prompt (default), an outline for a prompt; or json, which --json gives too.", "form"),
            new("template", "Describe the theme and the layouts instead: what a template offers for new slides."),
        ],
        Run);

    private static int Run(CommandContext context)
    {
        string input = InputFiles.Single(context.Line.Arguments[0]);
        bool isJson = context.Line.GetChoice("format", ("json", true), ("prompt", false)) ?? context.Options.Json;
        if (context.Options.Json && !isJson)
        {
            throw new UsageException("The option --json excludes --format prompt.");
        }

        bool isTemplate = context.Line.Has("template");
        foreach (string name in s_viewOptions)
        {
            if (isTemplate && context.Line.Has(name))
            {
                throw new UsageException("The option --template describes all layouts, so it excludes --" + name + ".");
            }
        }

        DetailLevel detail = context.Line.GetChoice(
            "detail",
            ("outline", DetailLevel.Outline), ("content", DetailLevel.Content), ("layout", DetailLevel.Layout), ("style", DetailLevel.Style), ("full", DetailLevel.Full)) ?? DetailLevel.Content;
        int? maxTokens = context.Line.GetNumber("max-tokens", 1, int.MaxValue);
        using Presentation presentation = context.Load(input);
        string text;
        if (isTemplate)
        {
            using FontProvider? fonts = context.Options.Fonts is { } options ? FontProvider.Create(options) : null;
            TemplateView view = presentation.DescribeTemplate(new LayoutCapacityEstimator(new MeasureOptions { Fonts = fonts }), context.Token);
            text = isJson ? view.ToJson() : view.ToPromptText();
        }
        else
        {
            // As for the tools: positions that need text layout are measured from the level that shows them.
            using LayoutMeasurement? measurement = detail >= DetailLevel.Layout ? new LayoutMeasurement(context.Options.ToExecution().Own(new RenderOptions())) : null;
            DeckView view = presentation.Describe(new DescribeOptions(detail, Scope(presentation, context.Line.GetAll("scope")))
            {
                MaxTokens = maxTokens,
                Layout = measurement is null ? null : new RenderingLayoutProvider(measurement),
            });
            text = isJson ? view.ToJson() : view.ToPromptText();
        }

        context.Token.ThrowIfCancellationRequested();
        context.Output.Result(text);
        return ExitCodes.Success;
    }

    private static List<ElementRef>? Scope(Presentation presentation, IReadOnlyList<string> texts)
    {
        if (texts.Count == 0)
        {
            return null;
        }

        var refs = new List<ElementRef>(texts.Count);
        foreach (string text in texts)
        {
            RefAliasResult normalized = RefAliases.Normalize(presentation, text);
            if (normalized.Ref is not { } reference)
            {
                throw Unknown(normalized.Message);
            }

            if (!RefResolver.Default.TryResolve(presentation, reference, out object? node, out RefError? error))
            {
                throw Unknown(error.Message);
            }

            refs.Add(reference.Range is null && ElementRef.TryOf(node, out ElementRef? canonical) ? canonical : reference);
        }

        return refs;

        static UsageException Unknown(string? reason)
        {
            return new UsageException("A value of --scope is not in the presentation. " + reason);
        }
    }
}
