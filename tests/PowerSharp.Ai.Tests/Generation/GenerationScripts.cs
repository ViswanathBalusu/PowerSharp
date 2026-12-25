// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.Ai.TestKit;
using PowerSharp.Ai.Tests.Features;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.Ai.Tests.Generation;

/// <summary>Answers and options for the tests of the generation of presentations.</summary>
internal static class GenerationScripts
{
    public const string Outline = """
        {"title":"Plan","slides":[
          {"kind":"title","title":"Plan for the shop","subtitle":"Board"},
          {"kind":"bullets","title":"Two goals for spring","bullets":[{"text":"Open the second shop"},{"text":"Train four people"}],"notes":"Both need the lease."}]}
        """;

    public const string NoFixes = """{"fixes":[],"operations":[]}""";

    private static readonly byte[] s_png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    /// <summary>Makes an outline with one title and slides with bullets.</summary>
    public static string OutlineOf(int slides, int bullets)
    {
        var list = Enumerable.Range(1, bullets).Select(static i => new { text = "Point " + i }).ToArray();
        return JsonSerializer.Serialize(new { slides = Enumerable.Range(1, slides).Select(i => new { kind = "bullets", title = "Slide " + i, bullets = list }).ToArray() });
    }

    /// <summary>Makes a request without review rounds.</summary>
    public static GenerateOptions Options(IChatClient client)
    {
        return new GenerateOptions { Client = client, MaxReviewRounds = 0, TimeProvider = new Clock() };
    }

    public static Task<GenerationResult> GenerateAsync(GenerateOptions options, IReadOnlyList<GenerationSource>? sources = null, Presentation? template = null)
    {
        return PresentationAssistant.GenerateAsync("A plan for the second shop", sources, template, options);
    }

    public static string[] TitlesOf(Presentation deck)
    {
        return [.. deck.Slides.Select(static slide => slide.GetTitle() ?? string.Empty)];
    }

    /// <summary>A clock that stands still.</summary>
    internal sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return Disclosure.DisclosureDecks.Time;
        }
    }

    /// <summary>Knows some pictures, and remembers what it was asked for.</summary>
    internal sealed class Pictures(params string[] known) : IResourceResolver
    {
        public List<string> Asked { get; } = [];

        public ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
        {
            Asked.Add(request.Target);
            return ValueTask.FromResult<ResourceResolution>(
                known.Contains(request.Target) ? new ResourceResolution.Provided(ResourceContent.FromBytes(s_png, "image/png")) : new ResourceResolution.NotFound());
        }
    }
}
