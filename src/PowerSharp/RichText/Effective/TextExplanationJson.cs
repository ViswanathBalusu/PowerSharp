// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Shapes;

namespace PowerSharp.RichText;

/// <summary>
/// Writes the explanation of an effective text value as JSON (spec 11 FR-TXT-146), so that an agent can answer "why is this text 18 pt and red" without reading XML.
/// </summary>
/// <example>
/// <code>
/// string json = TextExplanationJson.Serialize(run.GetEffective().Explain(RunProperty.Size));
/// // {"property":"Size","value":"28pt","source":"MasterTextStyle","chain":[{"level":"Declared","ref":"...","value":null}, ...]}
/// </code>
/// </example>
public static class TextExplanationJson
{
    /// <summary>Writes an explanation.</summary>
    /// <param name="explanation">The explanation, for example of <see cref="EffectiveRunProperties.Explain"/>.</param>
    /// <returns>
    /// A JSON object: <c>property</c>, <c>value</c>, <c>source</c> (the level that counts) and <c>chain</c>, the levels that exist for the element, strongest first, each with <c>level</c>,
    /// <c>ref</c> (the ref of the element that holds it, or <c>null</c> when it has none) and <c>value</c> (<c>null</c> when the level inherits); a declaration that PowerPoint ignores also has <c>ignored</c>: <c>true</c>. Lengths are in points, and the text
    /// does not depend on the culture.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="explanation"/> is <see langword="null"/>.</exception>
    public static string Serialize(EffectiveExplanation explanation)
    {
        ArgumentNullException.ThrowIfNull(explanation);
        var chain = new List<TextExplanationLevel>(explanation.Steps.Count);
        foreach (EffectiveExplanationStep step in explanation.Steps)
        {
            if (step.State != EffectiveStepState.Absent)
            {
                chain.Add(new TextExplanationLevel(EffectiveText.Level(step.Level), RefOf(step.Node), step.State == EffectiveStepState.Inherit ? null : Format(step.Value), step.State == EffectiveStepState.Ignored));
            }
        }

        var document = new TextExplanationDocument(explanation.Property, Format(explanation.Value), EffectiveText.Level(explanation.Source), chain);
        return JsonSerializer.Serialize(document, TextExplanationJsonContext.Default.TextExplanationDocument);
    }

    // The ref of the nearest element that has one: a level is a properties node inside a run, paragraph, shape or page.
    private static string? RefOf(ModelNode? node)
    {
        for (ModelNode? current = node; current is not null; current = current.Parent)
        {
            string? found = current switch
            {
                Shape or Paragraph or InlineItem => HyperlinkQuery.FormatRef(current),
                Slide { Id: not 0 } slide => "slide:" + slide.Id.ToString(CultureInfo.InvariantCulture),
                SlideLayout { Id: not 0 } layout => "layout:" + layout.Id.ToString(CultureInfo.InvariantCulture),
                SlideMaster { Id: not 0 } master => "master:" + master.Id.ToString(CultureInfo.InvariantCulture),
                NotesMaster => "notesMaster",
                HandoutMaster => "handoutMaster",
                _ => null,
            };
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    private static string? Format(object? value)
    {
        return value switch
        {
            null => null,
            Length length => length.ToString("pt", CultureInfo.InvariantCulture),
            TextFont font => font.Typeface,
            SolidFill solid => solid.Color.ToString(),
            TextSpacing { Unit: TextSpacingUnit.Points } spacing => spacing.Points.ToString("pt", CultureInfo.InvariantCulture),
            TextSpacing spacing => spacing.Percent.ToString(),
            Bullet.None => "none",
            Bullet.Character character => character.Char,
            Bullet.AutoNumber number => string.Create(CultureInfo.InvariantCulture, $"{number.Scheme} from {number.StartAt}"),
            Bullet.Picture => "picture",
            BulletColor.FollowText or BulletSize.FollowText or BulletTypeface.FollowText or UnderlineLine.FollowText or UnderlineFill.FollowText => "followText",
            BulletColor.Explicit color => color.Color.ToString(),
            BulletSize.Percent percent => percent.Value.ToString(),
            BulletSize.Points points => points.Value.ToString("pt", CultureInfo.InvariantCulture),
            BulletTypeface.Explicit typeface => typeface.Font.Typeface,
            IReadOnlyList<TabStop> tabs => FormatTabs(tabs),
            _ => EffectiveText.Value(value),
        };
    }

    private static string FormatTabs(IReadOnlyList<TabStop> tabs)
    {
        string[] texts = new string[tabs.Count];
        for (int i = 0; i < texts.Length; i++)
        {
            texts[i] = tabs[i].Position.ToString("pt", CultureInfo.InvariantCulture) + " " + tabs[i].Alignment;
        }

        return string.Join(", ", texts);
    }
}

/// <summary>The JSON shape of an explanation.</summary>
internal sealed record TextExplanationDocument(string Property, string? Value, string Source, IReadOnlyList<TextExplanationLevel> Chain);

/// <summary>The JSON shape of one level.</summary>
internal sealed record TextExplanationLevel(
    string Level,
    string? Ref,
    string? Value,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Ignored);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(TextExplanationDocument))]
internal sealed partial class TextExplanationJsonContext : JsonSerializerContext;
