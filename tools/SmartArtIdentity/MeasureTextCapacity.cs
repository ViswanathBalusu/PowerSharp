#!/usr/bin/env dotnet
// MeasureTextCapacity: measures the textCapacity of the built-in SmartArt layouts (T18.31.01, spec 18 section 6.13).
//
//   dotnet run tools/SmartArtIdentity/MeasureTextCapacity.cs -- [--check] [--root <dir>]
//
// For every layout with a definition it lays out a frame of 480 x 320 points with the default number of top-level nodes and finds the longest text, of words
// of four letters, that still fits at a font size of at least 12 points. It writes the value into src/PowerSharp/SmartArt/Library/layouts.json; --check only
// compares. The numbers depend on the fonts of the machine; they were measured with those of Windows.
//
// Exit codes: 0 success, 1 the table is out of date, 2 usage error.
#:project ../../src/PowerSharp.Rendering/PowerSharp.Rendering.csproj
#:property PublishAot=false
#:property RestorePackagesWithLockFile=false
#:property InvariantGlobalization=true
// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Lint;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

const float MinimumPt = 12;
const int Longest = 2000;
bool check = args.Contains("--check");
int at = Array.IndexOf(args, "--root");
string root = at >= 0 && at + 1 < args.Length ? args[at + 1] : Directory.GetCurrentDirectory();
string path = Path.Combine(root, "src", "PowerSharp", "SmartArt", "Library", "layouts.json");
string table = File.ReadAllText(path);
string result = table;
using var measurement = new LayoutMeasurement();
var provider = new RenderingLayoutProvider(measurement);
foreach (string line in table.Split('\n'))
{
    if (!line.TrimStart().StartsWith("{\"member\"", StringComparison.Ordinal))
    {
        continue;
    }

    using var row = JsonDocument.Parse(line.Trim().TrimEnd(','));
    if (row.RootElement.GetProperty("definition").ValueKind == JsonValueKind.Null)
    {
        continue;
    }

    SmartArtLayout layout = Enum.Parse<SmartArtLayout>(row.RootElement.GetProperty("member").GetString()!);
    int count = row.RootElement.GetProperty("defaultNodeCount").GetInt32();
    (int low, int high) = (0, Longest);
    while (low < high)
    {
        int middle = (low + high + 1) / 2;
        if (Fits(layout, count, middle))
        {
            low = middle;
        }
        else
        {
            high = middle - 1;
        }
    }

    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{layout}: {low}"));
    result = result.Replace(line, Regex.Replace(line, "\"textCapacity\":(null|[0-9]+)", "\"textCapacity\":" + low.ToString(CultureInfo.InvariantCulture)), StringComparison.Ordinal);
}

if (result == table)
{
    return 0;
}

if (check)
{
    Console.WriteLine("layouts.json is out of date.");
    return 1;
}

File.WriteAllText(path, result);
return 0;

bool Fits(SmartArtLayout layout, int count, int length)
{
    using var presentation = Presentation.Create();
    Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
    string words = string.Create(length, 0, static (span, _) =>
    {
        for (int i = 0; i < span.Length; i++)
        {
            span[i] = i % 5 == 4 && i != span.Length - 1 ? ' ' : 'n';
        }
    });
    Rect2D bounds = new(Length.FromPoints(0), Length.FromPoints(0), Length.FromPoints(480), Length.FromPoints(320));
    SmartArtFrame frame = slide.Shapes.Shapes.AddSmartArt(bounds, layout, new SmartArtCreateOptions { Nodes = [.. Enumerable.Range(0, count).Select(_ => new SmartArtNodeSpec(words))] });
    SmartArtLayoutResult laidOut = provider.LayoutSmartArt(frame, new SmartArtLayoutRequest(ProduceDrawing: false, ReportFit: true), CancellationToken.None)!;
    return laidOut.Fit.All(static report => !report.Overflows && report.FontSizePt >= MinimumPt);
}