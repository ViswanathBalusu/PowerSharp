// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Binding;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Benchmarks.Enhancements;

/// <summary>
/// T40.38.02: binding a template of 20 slides with 500 tags (under 50 ms, NFR-ENH-002). A slide has a title and four text boxes with six tags each, among them filters, formats and
/// a condition. The binding makes the bound deck, a copy of the template, which counts.
/// </summary>
internal static class BindBenchmarks
{
    private const int Slides = 20;
    private const int Boxes = 4;
    private const int Tags = 500;

    public static IEnumerable<IBenchmark> Create()
    {
        yield return Micro.Of("enh.bind.500", "enhancements", CreateTemplate, static template =>
        {
            using Presentation bound = template.Presentation.Bind(template.Data).Presentation;
        }, "NFR-ENH-002");
    }

    private static Template CreateTemplate()
    {
        var presentation = Presentation.Create();
        var data = new StringBuilder("{\"company\":\"Example\",\"slides\":[");
        int tags = 0;
        for (int s = 0; s < Slides; s++)
        {
            string slide = string.Create(CultureInfo.InvariantCulture, $"slides[{s}]");
            Slide page = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
            Add(page, 0, "Results of {{" + slide + ".name}}");
            tags++;
            for (int b = 0; b < Boxes; b++)
            {
                string box = string.Create(CultureInfo.InvariantCulture, $"{slide}.boxes[{b}]");
                Add(page, b + 1, "{{" + box + ".label}}: {{" + box + ".value | number(\"#,##0.0\")}} of {{" + box + ".goal}} for {{company}}{{#if " + box + ".good}} reached{{/if}}");
                tags += 6;
            }

            _ = data.Append(s == 0 ? string.Empty : ",").Append(CultureInfo.InvariantCulture, $"{{\"name\":\"Region {s}\",\"boxes\":[");
            for (int b = 0; b < Boxes; b++)
            {
                _ = data.Append(b == 0 ? string.Empty : ",")
                    .Append(CultureInfo.InvariantCulture, $"{{\"label\":\"Quarter {b + 1}\",\"value\":{(s * 1234) + b}.5,\"goal\":{s * 1300},\"good\":{(b % 2 == 0 ? "true" : "false")}}}");
            }

            _ = data.Append("]}");
        }

        return tags == Tags ? new Template(presentation, JsonDocument.Parse(data.Append("]}").ToString())) : throw new InvalidOperationException("The template does not have its tags.");
    }

    private static void Add(Slide slide, int row, string text)
    {
        _ = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(40), Length.FromPoints(40 + (row * 90)), Length.FromPoints(800), Length.FromPoints(70)), text);
    }

    private sealed class Template(Presentation presentation, JsonDocument data) : IDisposable
    {
        public Presentation Presentation { get; } = presentation;

        public JsonElement Data => data.RootElement;

        public void Dispose()
        {
            Presentation.Dispose();
            data.Dispose();
        }
    }
}
