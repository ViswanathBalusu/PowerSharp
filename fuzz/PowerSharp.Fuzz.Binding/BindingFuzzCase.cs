// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using PowerSharp.Binding;
using PowerSharp.Charts;
using PowerSharp.Enhancements;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Fuzz.Binding;

/// <summary>
/// The work of the fuzz target of template binding (T40.37.03, FR-ENH-047, FR-ENH-400), apart from the fuzzer so that the unit tests run it too. An input is a text: a template, a line with
/// <see cref="Separator"/>, and the data as JSON. A line of the template that starts with <c>name:</c> is the name of an empty text box, <c>row:</c> starts a table row with cells separated by an ampersand, <c>chart:</c> is the name of a chart,
/// and every other line is a paragraph.
/// </summary>
internal static class BindingFuzzCase
{
    /// <summary>The line between the template and the data.</summary>
    public const string Separator = "\n===\n";

    /// <summary>The most bytes that one run may allocate.</summary>
    public const long MaxAllocatedBytes = 128L * 1024 * 1024;

    private const int MaxLines = 64;
    private const int MaxNameLength = 1_000;

    // Low limits, so that mutations of short inputs reach them.
    private static readonly BindOptions s_options = new() { InPlace = true, Limits = new EnhancementLimits { MaxGeneratedParagraphs = 12, MaxGeneratedSlides = 4, MaxBindingNestingDepth = 3, Resources = new ResourceLimits { MaxChartDataPoints = 24, MaxChartSeries = 6 } } };

    /// <summary>Gets inputs that reach every part of the binder.</summary>
    public static IReadOnlyList<string> Seeds { get; } =
    [
        "Dear {{customer.name | upper}},\n{{#each items}}\n{{@index}} {{name}}: {{price | number(\"0.00\")}}\n{{/each}}" + Separator + """{"customer":{"name":"Ada"},"items":[{"name":"a","price":1},{"name":"b","price":2.5}]}""",
        "{{#if paid}}yes{{else}}no{{/if}} {{#each a}}{{#each b}}{{../n}}{{/each}}{{/each}}" + Separator + """{"paid":true,"a":[{"n":1,"b":[1,2]},{"n":2,"b":[]}]}""",
        "name:bind:each=items bind:if=!hidden\nname:Title bind:n\n{{n}} {{title}}" + Separator + """{"title":"{{n}}","items":[{"n":1},{"n":2,"hidden":true}]}""",
        "row:Name&Value\nrow:{{#each items}}{{k}}&{{v | percent(1)}}{{/each}}" + Separator + """{"items":[{"k":"x","v":0.5},{"k":"y","v":0.25}]}""",
        "{{d | date(\"yyyy\")}} {{c | currency(\"EUR\")}} {{t | truncate(3) | lower}} \\{{x}} {{[\"a b\"][0]}}" + Separator + """{"d":"2026-12-24","c":3,"t":"ABCDEF","a b":["z"]}""",
        "chart:Sales bind:sales" + Separator + """{"sales":{"categories":["a",2,null],"series":[{"name":"North","values":[1,2.5,null]},{"values":[]}]}}""",
    ];

    /// <summary>Gets pieces for mutations.</summary>
    public static IReadOnlyList<string> Dictionary { get; } =
    [
        "{{", "}}", "{{#each a}}", "{{#each items}}", "{{/each}}", "{{#if a}}", "{{else}}", "{{/if}}", "{{../", "{{@index}}", "{{@last}}", "\\{{", " | upper", " | truncate(9)", " | number(\"0\")", "[0]", "[\"", "\n",
        "name:bind:", "bind:if=", "bind:each=", ";fit=cover", "row:", "&", "chart:bind:sales\n", "null,null,null,null,null,", "{\"values\":[]},{\"values\":[]},", Separator, "[", "]", "{\"a\":", "null", "true", "\"\"", "1e999", "\\u0000", "\\ud800", "\u2028",
    ];

    /// <summary>Binds one input.</summary>
    /// <param name="input">The input.</param>
    /// <returns>What came of it: <c>bound</c>, <c>notJson</c> or the code of the error, and the number of slides.</returns>
    /// <exception cref="InvalidOperationException">The binding broke a rule that no input may break.</exception>
    public static (string Outcome, int Slides) Run(string input)
    {
        ArgumentNullException.ThrowIfNull(input);
        int end = input.IndexOf(Separator, StringComparison.Ordinal);
        string template = end < 0 ? input : input[..end];
        JsonDocument data;
        try
        {
            data = JsonDocument.Parse(end < 0 ? "{}" : input[(end + Separator.Length)..]);
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            // An ArgumentException is for text with half of a surrogate pair, which has no UTF-8 form.
            return ("notJson", 0);
        }

        using (data)
        {
            if (data.RootElement.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
            {
                return ("notJson", 0);
            }

            using Presentation deck = Build(template);
            long before = GC.GetAllocatedBytesForCurrentThread();
            string outcome = "bound";
            try
            {
                _ = deck.Bind(data.RootElement, s_options);
            }
            catch (BindingException exception)
            {
                outcome = exception.Errors[0].Code;
                Require(exception.Errors.All(static error => error.Code is "PSA4002" or "PSA4003"), "A binding failed with another code: " + outcome + ".");
                Require(deck.Slides.Count == 1, "A binding that failed changed the deck.");
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Require(allocated <= MaxAllocatedBytes, string.Create(CultureInfo.InvariantCulture, $"A binding allocated {allocated} bytes."));
            Require(deck.Slides.Count <= 5, "A binding made more slides than its limit.");
            return (outcome, deck.Slides.Count);
        }
    }

    private static Presentation Build(string template)
    {
        var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts.First(static layout => layout.Name == "Blank"));
        AutoShape? body = null;
        foreach (string line in template.Split('\n').Take(MaxLines).Select(Clean))
        {
            if (line.StartsWith("name:", StringComparison.Ordinal))
            {
                AddBox(slide, string.Empty).Name = line.Length > MaxNameLength ? line[5..MaxNameLength] : line[5..];
            }
            else if (line.StartsWith("chart:", StringComparison.Ordinal))
            {
                slide.Shapes.Shapes.AddChart(ChartType.ClusteredColumn, Box).Name = line.Length > MaxNameLength ? line[6..MaxNameLength] : line[6..];
            }
            else if (line.StartsWith("row:", StringComparison.Ordinal))
            {
                string[] cells = [.. line[4..].Split('&').Take(8)];
                Table table = slide.Shapes.Shapes.AddTable(1, cells.Length, Box);
                for (int c = 0; c < cells.Length; c++)
                {
                    table.SetText(0, c, cells[c]);
                }
            }
            else if (body is null)
            {
                body = AddBox(slide, line);
            }
            else
            {
                _ = body.TextBody!.AddParagraph(line);
            }
        }

        return deck;
    }

    private static Rect2D Box => new(Length.Zero, Length.Zero, Length.FromPoints(200), Length.FromPoints(100));

    private static AutoShape AddBox(Slide slide, string text)
    {
        return slide.Shapes.Shapes.AddTextBox(Box, text);
    }

    // The model takes only text that a file can hold, so other characters cannot be in a template.
    private static string Clean(string line)
    {
        var text = new StringBuilder(line.Length);
        foreach (Rune rune in line.EnumerateRunes())
        {
            _ = rune.Value < 0x20 || rune.Value is 0x7F or 0xFFFE or 0xFFFF ? text.Append(' ') : text.Append(rune.ToString());
        }

        return text.ToString();
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
