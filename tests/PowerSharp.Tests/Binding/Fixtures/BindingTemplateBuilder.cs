// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Binding;
using PowerSharp.Charts;
using PowerSharp.Enhancements;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Tests.Pictures;

namespace PowerSharp.Tests.Binding.Fixtures;

/// <summary>A generated template with its data.</summary>
/// <param name="Name">The name, which is that of its snapshot.</param>
/// <param name="Build">Makes the template.</param>
/// <param name="Data">The data as JSON.</param>
/// <param name="Options">The options.</param>
/// <param name="Code">The code of the error that the binding ends with, or <see langword="null"/>.</param>
internal sealed record BindingFixture(string Name, Func<Presentation> Build, string Data, BindOptions? Options = null, string? Code = null);

/// <summary>The fixtures of template binding: every construct, every filter, every limit and every error (T40.09.05, TR-ENH-003).</summary>
internal static class BindingTemplateBuilder
{
    /// <summary>The data for <see cref="Report"/>.</summary>
    public const string ReportData = """
        {
          "title": "Sales {{title}}", "date": "2026-03-31", "paid": true, "draft": false, "logo": "$LOGO", "total": 1234.5,
          "lines": [ { "name": "Alpha", "amount": 1000, "share": 0.81 }, { "name": "Beta", "amount": 234.5, "share": 0.19 } ],
          "regions": [ { "name": "North", "points": [ "Up", "Stable" ] }, { "name": "South", "points": [] } ],
          "sales": { "categories": [ "Q1", "Q2", "Q3" ], "series": [ { "name": "2025", "values": [ 1, 2, 3 ] }, { "name": "2026", "values": [ 2, 3, null ] }, { "name": "Plan", "values": [ 3, 4, 5 ] } ] }
        }
        """;

    public static IReadOnlyList<BindingFixture> All { get; } =
    [
        new("report", Report, ReportData.Replace("$LOGO", BindingDecks.Png, StringComparison.Ordinal)),
        Text("values", """{ "s": "text", "n": 12.50, "t": true, "z": null, "o": { "a": [ 1, { "b": "deep" } ], "full name": "quoted" } }""", null,
            "{{s}} {{n}} {{t}} [{{z}}]", "{{o.a[0]}} {{ o . a [ 1 ] . b }} {{o[\"full name\"]}}", "\\{{s}} }} { {"),
        Text("filters", """{ "n": 1234.567, "p": 0.256, "d": "2026-03-04T05:06:07", "s": "Straße Long Text" }""", new BindOptions { Culture = Comma() },
            "{{n | number(\"#,##0.00\")}}", "{{p | percent(1)}}", "{{n | currency(\"EUR\")}}", "{{d | date(\"yyyy-MM-dd\")}}", "{{s | upper}}", "{{s | lower}}", "{{s | truncate(6)}}", "{{s | truncate(6) | upper}}"),
        Text("blocks", """{ "items": [ { "n": "a", "sub": [ { "v": 1 } ] }, { "n": "b", "sub": [] } ], "yes": 1, "none": [] }""", null,
            "{{#each items}}", "{{@index}} {{n}} {{@first}} {{@last}}", "{{#each sub}}", "{{../n}} {{v}} {{yes}}", "{{/each}}", "{{/each}}", "{{#each items}}{{n}};{{/each}}",
            "{{#if yes}}", "yes", "{{else}}", "no", "{{/if}}", "{{#if none}}some{{else}}none{{/if}}"),
        Text("unresolved-keep", "{}", null, "{{a | upper}} {{b.c}}", "{{#each d}}", "{{e}}", "{{/each}}", "{{#if f}}x{{/if}}z"),
        Text("unresolved-blank", "{}", new BindOptions { Unresolved = UnresolvedPolicy.Blank }, "{{a | upper}} {{b.c}}", "{{#each d}}", "{{e}}", "{{/each}}", "{{#if f}}x{{/if}}z"),
        Text("injection", """{ "a": "{{b}} {{#each c}}", "b": "secret", "c": [ "{{/each}}" ] }""", null, "{{a}}", "{{#each c}}{{a}}{{/each}}"),
        Text("error-unresolved", "{}", new BindOptions { Unresolved = UnresolvedPolicy.Error }, "PSA4003", "{{a}}", "{{b}}"),
        Text("error-syntax", "{}", null, "PSA4003", "{{a + b}}"),
        Text("error-filter-unknown", """{ "a": 1 }""", null, "PSA4003", "{{a | shout}}"),
        Text("error-filter-argument", """{ "a": 1 }""", null, "PSA4003", "{{a | truncate(\"x\")}}"),
        Text("error-filter-value", """{ "a": "x" }""", null, "PSA4003", "{{a | number(\"0\")}}"),
        Text("error-not-an-array", """{ "a": 1 }""", null, "PSA4003", "{{#each a}}x{{/each}}"),
        Text("error-not-a-text", """{ "a": {} }""", null, "PSA4003", "{{a}}"),
        Text("error-block-open", """{ "a": [] }""", null, "PSA4003", "{{#each a}}x"),
        Text("error-schema", "{}", new BindOptions { Schema = BindingDecks.Json("""{ "type": "object", "required": [ "a" ] }""") }, "PSA4003", "{{a}}"),
        new("error-marker", () => Marked("bind:a+b"), """{ "a": 1 }""", null, "PSA4003"),
        new("error-image", () => Pictured("bind:a"), """{ "a": "data:image/png;base64,QUJD" }""", null, "PSA4003"),
        new("error-chart", () => Charted("bind:a"), """{ "a": [] }""", null, "PSA4003"),
        Text("limit-paragraphs", """{ "a": [ 1, 2, 3 ] }""", new BindOptions { Limits = new EnhancementLimits { MaxGeneratedParagraphs = 2 } }, "PSA4002", "{{#each a}}", "x", "{{/each}}"),
        Text("limit-nesting", """{ "a": [ 1 ] }""", new BindOptions { Limits = new EnhancementLimits { MaxBindingNestingDepth = 1 } }, "PSA4002", "{{#each a}}{{#if @first}}x{{/if}}{{/each}}"),
        new("limit-slides", () => Marked("bind:each=a"), """{ "a": [ 1, 2, 3 ] }""", new BindOptions { Limits = new EnhancementLimits { MaxGeneratedSlides = 2 } }, "PSA4002"),
    ];

    /// <summary>A template with every construct: tags in a text and in a table, and markers of texts, pictures, charts, shapes and slides.</summary>
    public static Presentation Report()
    {
        Presentation deck = BindingDecks.Create(4);
        Slide first = deck.Slides[0];
        first.Shapes.Shapes.AddTextBox(BindingDecks.Box, "Title").Name = "Heading bind:title";
        _ = BindingDecks.AddText(first, "As of {{date | date(\"d MMMM yyyy\")}}", "{{#if paid}}Paid{{else}}Open{{/if}}: {{total | number(\"#,##0.00\")}}");
        ImageReference logo = deck.Images.Add(PictureDeck.Png(10, 10)).Reference;
        first.Shapes.Shapes.AddPicture(logo, BindingDecks.Box).AltText = "The logo bind:logo;fit=cover";
        BindingDecks.AddText(first, "DRAFT").Name = "Stamp bind:if=draft";

        Table table = deck.Slides[1].Shapes.Shapes.AddTable(3, 3, BindingDecks.Box);
        string[][] cells = [["Name", "Amount", "Share"], ["{{#each lines}}{{name}}", "{{amount | number(\"0.0\")}}", "{{share | percent(0)}}{{/each}}"], ["Total", "{{total}}", ""]];
        for (int r = 0; r < 3; r++)
        {
            for (int c = 0; c < 3; c++)
            {
                table.SetText(r, c, cells[r][c]);
            }
        }

        AddChart(deck.Slides[1], "Chart bind:sales");

        _ = BindingDecks.AddMarker(deck.Slides[2], "bind:each=regions");
        _ = BindingDecks.AddText(deck.Slides[2], "{{@index}} {{name}} of {{title}}", "{{#each points}}", "- {{../name}} {{@index}}", "{{/each}}");
        _ = BindingDecks.AddMarker(deck.Slides[3], "bind:if=draft");
        _ = BindingDecks.AddText(deck.Slides[3], "Only for drafts");
        return deck;
    }

    // The tests also run without culture data, so the culture is made here.
    private static CultureInfo Comma()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NumberGroupSeparator = ".";
        culture.NumberFormat.PercentDecimalSeparator = ",";
        culture.NumberFormat.CurrencyDecimalSeparator = ",";
        culture.NumberFormat.CurrencyGroupSeparator = ".";
        return CultureInfo.ReadOnly(culture);
    }

    private static BindingFixture Text(string name, string data, BindOptions? options, params string[] paragraphs)
    {
        string? code = paragraphs[0].StartsWith("PSA", StringComparison.Ordinal) ? paragraphs[0] : null;
        return new BindingFixture(name, () => Texts(code is null ? paragraphs : paragraphs[1..]), data, options, code);
    }

    private static Presentation Texts(string[] paragraphs)
    {
        Presentation deck = BindingDecks.Create();
        _ = BindingDecks.AddText(deck, paragraphs);
        return deck;
    }

    private static Presentation Marked(string marker)
    {
        Presentation deck = BindingDecks.Create();
        _ = BindingDecks.AddMarker(deck.Slides[0], marker);
        return deck;
    }

    private static Presentation Pictured(string marker)
    {
        Presentation deck = BindingDecks.Create();
        deck.Slides[0].Shapes.Shapes.AddPicture(deck.Images.Add(PictureDeck.Png(10, 10)).Reference, BindingDecks.Box).Name = marker;
        return deck;
    }

    private static Presentation Charted(string marker)
    {
        Presentation deck = BindingDecks.Create();
        AddChart(deck.Slides[0], marker);
        return deck;
    }

    private static void AddChart(Slide slide, string name)
    {
        slide.Shapes.Shapes.AddChart(ChartType.ClusteredColumn, BindingDecks.Box, new NewChartData([new("A", [1, 2]), new("B", [3, 4])]) { Levels = [["a", "b"]] }).Name = name;
    }
}
