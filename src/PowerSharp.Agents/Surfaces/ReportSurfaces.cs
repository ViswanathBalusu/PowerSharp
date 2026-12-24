// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Agents;

/// <summary>Makes the surfaces that only tell something. None of them has a button (FR-AGT-303).</summary>
internal static class ReportSurfaces
{
    private const int MaxText = 200;
    private const int MaxSlides = 100;

    internal static A2uiSurface Lint(string surfaceId, LintSummary lint)
    {
        var builder = new SurfaceBuilder(surfaceId);
        LintCounts counts = lint.Counts;
        builder.Say("title", counts.Error + counts.Warning + counts.Info == 0 ? "The check found no problems" : "The check found problems");
        builder.Say("counts", string.Create(CultureInfo.InvariantCulture, $"Errors: {counts.Error}. Warnings: {counts.Warning}. Remarks: {counts.Info}."));
        builder.SayLines("findings", [.. lint.Top.Select(entry => NameOf(entry.Severity) + " at " + entry.Ref + ": " + entry.Message + " (" + entry.Code + ")")]);
        if (lint.Truncated)
        {
            builder.Say("rest", "Not all findings are shown, or a part of the deck was not checked.", isCaption: true);
        }

        return builder.Build();
    }

    internal static A2uiSurface Outline(string surfaceId, JsonElement outline)
    {
        var builder = new SurfaceBuilder(surfaceId);
        builder.Say("title", "Outline of the deck");
        builder.SayLines("outline", DescribeOutline(outline));
        return builder.Build();
    }

    internal static A2uiSurface Export(ArtifactSummary artifact)
    {
        var builder = new SurfaceBuilder(artifact.Id);
        builder.Say("title", "A file is ready");
        builder.Say("name", artifact.Name);
        builder.Say("details", string.Create(CultureInfo.InvariantCulture, $"{artifact.MediaType}, {artifact.Size} bytes"), isCaption: true);
        return builder.Build();
    }

    /// <summary>Gets a line for the deck and for each slide of an outline. A model wrote it, so nothing about its shape is taken for granted.</summary>
    internal static List<string> DescribeOutline(JsonElement outline)
    {
        var lines = new List<string>();
        if (ReadText(outline, "title") is { } title)
        {
            lines.Add("Deck: " + title);
        }

        if (outline.ValueKind != JsonValueKind.Object || !outline.TryGetProperty("slides"u8, out JsonElement slides) || slides.ValueKind != JsonValueKind.Array)
        {
            return lines;
        }

        int number = 0;
        foreach (JsonElement slide in slides.EnumerateArray().Take(MaxSlides))
        {
            number++;
            int points = slide.ValueKind == JsonValueKind.Object && slide.TryGetProperty("bullets"u8, out JsonElement bullets) && bullets.ValueKind == JsonValueKind.Array
                ? bullets.GetArrayLength()
                : 0;
            string line = string.Create(CultureInfo.InvariantCulture, $"Slide {number}: ") + (ReadText(slide, "title") ?? "no title");
            string? kind = ReadText(slide, "kind");
            string[] details = [.. new[] { kind, points > 0 ? string.Create(CultureInfo.InvariantCulture, $"{points} points") : null }.OfType<string>()];
            lines.Add(details.Length == 0 ? line : line + " (" + string.Join(", ", details) + ")");
        }

        int rest = slides.GetArrayLength() - number;
        if (rest > 0)
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"{rest} more slides"));
        }

        return lines;
    }

    private static string? ReadText(JsonElement owner, string name)
    {
        return owner.ValueKind == JsonValueKind.Object && owner.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            && HostText.ToPlainText(value.GetString(), MaxText) is { Length: > 0 } text
            ? text
            : null;
    }

    private static string NameOf(DiagnosticSeverity severity)
    {
        return severity switch
        {
            DiagnosticSeverity.Error => "Error",
            DiagnosticSeverity.Warning => "Warning",
            _ => "Remark",
        };
    }
}
