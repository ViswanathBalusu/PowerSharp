// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Text;
using PowerSharp.Themes;

namespace PowerSharp.Ai.Generation;

/// <summary>Has a model write the outline of a presentation (FR-AIS-020, FR-AIS-160, T39.09.01).</summary>
internal static partial class OutlinePlanner
{
    private const int MaxErrors = 20;

    private static readonly Lazy<StructuredResponses> s_responses = new(static () => new StructuredResponses("deck_outline", ReadSchema()));

    /// <summary>Asks for the outline. An outline that breaks a limit or cannot be built goes back to the model.</summary>
    /// <param name="run">The run.</param>
    /// <param name="request">What the caller wants.</param>
    /// <param name="sources">The sources.</param>
    /// <param name="template">The template, or <see langword="null"/> for the built-in one.</param>
    /// <param name="options">The options.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The outline.</returns>
    internal static async Task<DeckOutline> PlanAsync(
        FeatureRun run, string request, SourceContext sources, Presentation? template, GenerateOptions options, CancellationToken cancellationToken)
    {
        DeckOutline? outline = null;
        _ = run.Require(await RepairLoop.RunAsync(
            options,
            run.Meter,
            PromptTemplate.Outline.Render(
                [
                    new("Language", options.Language ?? "the language of the request"),
                    new("Most slides", FeatureSettings.Number(options.SlideLimit)),
                    new("Most bullets on a slide", FeatureSettings.Number(options.BulletLimit)),
                    new("Pictures", options.Resources is null ? "none" : "only those that the request or a source names"),
                    new("Themes", template is null ? string.Join(", ", BuiltInThemes.Names) : "none, the template has one"),
                ],
                [new("Template", DescribeTemplate(template, options, cancellationToken)), .. sources.Pieces, new("Request", request)]),
            s_responses.Value,
            value => Check(value, template, options, out outline, cancellationToken),
            cancellationToken).ConfigureAwait(false));
        return outline!;
    }

    private static IReadOnlyList<string> Check(JsonElement answer, Presentation? template, GenerateOptions options, out DeckOutline? outline, CancellationToken cancellationToken)
    {
        outline = null;
        DeckOutline read;
        try
        {
            read = DeckOutline.FromJson(answer.GetRawText());
        }
        catch (JsonException exception)
        {
            return ["/: The outline cannot be read at " + (exception.Path ?? "$") + "."];
        }

        (string Pointer, OutlineSlide Slide)[] slides = [.. OutlineImages.SlidesOf(read)];
        var errors = new List<string>();
        if (slides.Length == 0)
        {
            errors.Add("/slides: The outline has no slides.");
        }
        else if (slides.Length > options.SlideLimit)
        {
            errors.Add(string.Create(CultureInfo.InvariantCulture, $"/slides: The outline has {slides.Length} slides. At most {options.SlideLimit} are allowed."));
        }

        if (template is not null && read.Theme is not null)
        {
            errors.Add("/theme: The template has its own theme. Leave theme out.");
        }

        foreach ((string pointer, OutlineSlide slide) in slides)
        {
            foreach ((string place, int bullets) in new[] { (pointer + "/bullets", Count(slide.Bullets, slide.Body)), (pointer + "/left", CountOf(slide.Left)), (pointer + "/right", CountOf(slide.Right)) })
            {
                if (bullets > options.BulletLimit)
                {
                    errors.Add(string.Create(CultureInfo.InvariantCulture, $"{place}: There are {bullets} bullets, those of the levels below included. At most {options.BulletLimit} are allowed."));
                }
            }

            if (options.Resources is null)
            {
                errors.AddRange(OutlineImages.ImagesOf(pointer, slide).Select(static image => image.Pointer + ": There are no pictures. Leave image out."));
            }
        }

        if (errors.Count == 0)
        {
            // Pictures are read after somebody has approved the outline, and not here.
            DeckBuildResult tried = DeckBuilder.Build(OutlineImages.Only(read, static _ => false), CreateBuildOptions(template), cancellationToken);
            tried.Presentation?.Dispose();
            if (tried.Presentation is null)
            {
                errors.AddRange(tried.Report.Errors.Select(static error => (string.IsNullOrEmpty(error.JsonPointer) ? "/" : error.JsonPointer) + ": " + error.Message + (error.Hint is null ? string.Empty : " " + error.Hint)));
            }
        }

        if (errors.Count == 0)
        {
            outline = read;
        }

        return [.. errors.Take(MaxErrors)];
    }

    /// <summary>Makes the options of the builder that all builds of a generation share.</summary>
    internal static BuildOptions CreateBuildOptions(Presentation? template)
    {
        return new BuildOptions { Template = template, Layout = RenderingLayoutServices.Default, Capacity = new LayoutCapacityEstimator() };
    }

    private static int CountOf(OutlineColumn? column)
    {
        return column is null ? 0 : Count(column.Bullets, column.Body);
    }

    private static int Count(IReadOnlyList<OutlineBullet> bullets, string? body)
    {
        return CountBullets(bullets) + (body is null ? 0 : ListItem().Count(body));
    }

    private static int CountBullets(IReadOnlyList<OutlineBullet> bullets)
    {
        return bullets.Sum(static bullet => 1 + CountBullets(bullet.Items));
    }

    // A small model gets the names of the layouts and what each is for; the whole view would take the room of the sources.
    private static string DescribeTemplate(Presentation? template, GenerateOptions options, CancellationToken cancellationToken)
    {
        using Presentation? builtIn = template is null ? Presentation.Create() : null;
        TemplateView view = (template ?? builtIn!).DescribeTemplate(new LayoutCapacityEstimator(), cancellationToken);
        return options.Profile.View.MaxTokens is null
            ? TemplateViewWriter.ToJson(view)
            : string.Join('\n', view.Layouts.Select(static layout => "layout " + layout.Name + (layout.Hint is { } hint ? ", for " + JsonNamingPolicy.CamelCase.ConvertName(hint.ToString()) : string.Empty)));
    }

    // The published schema of an outline, without the member that names a template: that is for the caller to choose.
    private static JsonElement ReadSchema()
    {
        if (!AgentSchemas.TryGetText("deck-outline", out string? text))
        {
            throw new InvalidOperationException("The schema of the outline is not embedded.");
        }

        JsonObject schema = JsonNode.Parse(text)!.AsObject();
        foreach (string member in (string[])["$schema", "$id", "title", "description"])
        {
            _ = schema.Remove(member);
        }

        _ = schema["properties"]!.AsObject().Remove("template");
        return JsonElement.Parse(ToolJson.Write(schema));
    }

    [GeneratedRegex(@"^[ \t]*(?:[-*+]|[0-9]{1,9}[.)])[ \t]", RegexOptions.Multiline | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex ListItem();
}
