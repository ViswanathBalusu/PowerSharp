// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;

namespace PowerSharp.Fuzz.Targets;

/// <summary>The chart style part (spec 16 section 5.10): the input is the whole part of a deck with one chart. What is refused is refused with an exception of the library.</summary>
internal sealed class ChartStyleTarget : IFuzzTarget
{
    private const string Cs = "http://schemas.microsoft.com/office/drawing/2012/chartStyle";
    private const string Start = "<cs:chartStyle xmlns:cs=\"" + Cs + "\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" id=\"201\">";

    private static readonly (byte[] Deck, string Part) s_deck = Build();

    public string Name => "chart-style";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Xml;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        Seed("<cs:chartArea><cs:lnRef idx=\"0\"/><cs:fillRef idx=\"0\"/><cs:effectRef idx=\"0\"/><cs:fontRef idx=\"minor\"><a:schemeClr val=\"tx1\"/></cs:fontRef><cs:spPr><a:solidFill><a:schemeClr val=\"bg1\"/></a:solidFill></cs:spPr></cs:chartArea>"),
        Seed("<cs:title><cs:lnRef idx=\"0\"/><cs:fillRef idx=\"0\"/><cs:effectRef idx=\"0\"/><cs:fontRef idx=\"major\"/><cs:defRPr sz=\"1400\" b=\"1\"/><cs:bodyPr rot=\"0\"/></cs:title><cs:dataPointMarkerLayout symbol=\"circle\" size=\"5\"/>"),
    ];

    public IReadOnlyList<string> Dictionary { get; } = ["<cs:chartArea>", "<cs:dataPoint>", "<cs:lnRef idx=\"", "<cs:fontRef idx=\"", "<cs:spPr>", "<cs:defRPr ", "<cs:bodyPr ", "<a:schemeClr val=\"", "4294967295", "-1"];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var options = new LoadOptions { Limits = scope.Limits, TimeProvider = scope.TimeProvider };
        try
        {
            using var presentation = Presentation.Load(new MemoryStream(Replace(input.ToArray()), writable: false), options);
            ChartStylePart? style = presentation.Slides[0].Shapes.Shapes.OfType<ChartFrame>().Single().Chart.StylePart;
            return new FuzzRunResult(style?.Entries.Count ?? 0, style is null ? "no-style" : TextInput.Ok);
        }
        catch (Exception exception) when (exception is ResourceLimitExceededException or CorruptDocumentException)
        {
            return new FuzzRunResult(0, exception.GetType().Name);
        }
    }

    private static byte[] Replace(byte[] content)
    {
        var result = new MemoryStream();
        result.Write(s_deck.Deck);
        using (var archive = new ZipArchive(result, ZipArchiveMode.Update, leaveOpen: true))
        {
            archive.GetEntry(s_deck.Part)!.Delete();
            ZipArchiveEntry entry = archive.CreateEntry(s_deck.Part);
            entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
            using Stream part = entry.Open();
            part.Write(content);
        }

        return result.ToArray();
    }

    private static (byte[] Deck, string Part) Build()
    {
        using var presentation = Presentation.Create();
        var bounds = new Rect2D(default, default, new Primitives.Length(3_000_000), new Primitives.Length(2_000_000));
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddChart(ChartType.ClusteredColumn, bounds);
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        byte[] deck = output.ToArray();
        using var archive = new ZipArchive(new MemoryStream(deck, writable: false), ZipArchiveMode.Read);
        return (deck, archive.Entries.First(static entry => entry.FullName.StartsWith("ppt/charts/style", StringComparison.Ordinal)).FullName);
    }

    private static byte[] Seed(string entries)
    {
        return Encoding.UTF8.GetBytes(Start + entries + "</cs:chartStyle>");
    }
}
