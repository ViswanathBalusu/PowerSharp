// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using PowerSharp.AgentInterface.Operations.Fonts;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Equations;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.RichText;

namespace PowerSharp.AgentInterface.Operations.Equations;

/// <summary>The font, size and color of whole equations.</summary>
internal static class MathFormatting
{
    /// <summary>The properties of the first run of an equation, which the deck view shows as those of the equation.</summary>
    public static RunProperties? Of(MathContent content)
    {
        return MathViewBuilder.FirstRun(content)?.DeclaredDrawingProperties;
    }

    /// <summary>Gives detached content that takes the place of an equation the math font and what it keeps of the old one.</summary>
    public static void Prepare(MathContent content, RunProperties? old)
    {
        var item = MathItem.FromContent(content);
        Complete(item);
        Keep(item, old);
        item.SetContent(new MathZone());
    }

    /// <summary>Gives the math font to the runs of a new equation that declare none, as Office Math read from XML may have.</summary>
    public static void Complete(MathItem item)
    {
        foreach (MathRun run in MathViewBuilder.Walk(item.Content).OfType<MathRun>())
        {
            if (run.DeclaredDrawingProperties?.Latin is null)
            {
                run.GetOrCreateDrawingProperties().Latin = new TextFont(MathDefaults.MathFont);
            }
        }
    }

    /// <summary>Gives a new equation the size, the fill and, in place of the default one, the font of the equation that it replaces.</summary>
    private static void Keep(MathItem item, RunProperties? old)
    {
        if (old is null)
        {
            return;
        }

        RunProperties? own = Of(item.Content);
        TextFont? font = own?.Latin is null || own.Latin.Typeface == MathDefaults.MathFont ? old.Latin : null;
        Length? size = own?.Size is null ? old.Size : null;
        Fill? fill = own?.Fill is null ? old.Fill : null;
        if (font is null && size is null && fill is null)
        {
            return;
        }

        item.ApplyFormat(properties =>
        {
            properties.Latin = font ?? properties.Latin;
            properties.Size = size ?? properties.Size;
            properties.Fill = fill ?? properties.Fill;
        });
    }
}

/// <summary>What the math operations report beside the refs.</summary>
internal static class MathReports
{
    /// <summary>The entries that a list of a result has at most; the counts are always of all.</summary>
    public const int MaxListed = 200;

    /// <summary>Reports what the MathML has and the equation does not.</summary>
    public static void Losses(ApplyContext context, MathConversionReport? report)
    {
        if (report is null || report.Losses.Count == 0)
        {
            return;
        }

        var losses = new JsonArray();
        foreach (ConversionLoss loss in report.Losses.Take(MaxListed))
        {
            losses.Add((JsonNode)new JsonObject { ["feature"] = loss.Feature, ["count"] = loss.Occurrences, ["action"] = loss.Action });
        }

        context.ReportData(FontEmbeddingOperations.ToData(new JsonObject { ["losses"] = losses }));
    }
}
