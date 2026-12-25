// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Graphics.Testing;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Export.Pdf.Tests.Snapshots;

/// <summary>
/// The operators of every conformance scene of the display list (T27.24.02, spec 27 TR-PDF-002) against golden files: the content of the page and
/// of the Form XObjects and tiling patterns that it draws, one operator to a line. Set the variable of
/// <see cref="Snapshot.UpdateEnvironmentVariable"/> to 1 to write the files again after a change that is meant.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-PDF-002")]
public sealed partial class ContentStreamSnapshotTests
{
    public static IEnumerable<string> Scenes()
    {
        return ConformanceScenes.All.Select(static scene => scene.Name);
    }

    [TestMethod]
    [DynamicData(nameof(Scenes))]
    public void Scene_Export_MatchesTheGoldenOperators(string name)
    {
        ConformanceScene scene = ConformanceScenes.Load(name);
        using var blobs = new BlobStore();
        foreach (ReadOnlyMemory<byte> asset in scene.Assets.Values)
        {
            _ = blobs.Add(asset.Span);
        }

        PdfDocumentWriterSettings settings = ExportedPdf.PlainClassic with { ImageMaterializer = new ImageMaterializer(new ImageMaterializerOptions { Blobs = blobs }) };
        byte[] file = ExportedPdf.Export([scene.List], settings);

        Snapshot.Match(Describe(file), name);
    }

    // The library covers what the requirement lists; a kind of command that no scene has would have no golden file.
    [TestMethod]
    public void Scenes_CoverPaintsStrokesAndLayers()
    {
        string[] categories = [.. ConformanceScenes.All.Select(static scene => scene.Category).Distinct()];

        CollectionAssert.IsSubsetOf((string[])["fill", "stroke", "paint", "image", "glyph", "composite", "effects"], categories);
    }

    private static string Describe(byte[] file)
    {
        var text = new StringBuilder();
        List<string> pages = ExportedPdf.ContentStreams(file);
        foreach (string page in pages)
        {
            Append(text, "page", page);
        }

        // Object numbers are left out: they change with every object that the writer adds.
        foreach ((int _, string dictionary, byte[] data) in ExportedPdf.TopLevelStreams(file))
        {
            string? kind = dictionary.Contains("/Subtype/Form", StringComparison.Ordinal) ? "form"
                : dictionary.Contains("/PatternType 1", StringComparison.Ordinal) ? "pattern" : null;
            if (kind is not null)
            {
                string placement = string.Concat(Placement().Matches(dictionary).Select(static match => " " + match.Value));
                Append(text, kind + placement, Encoding.Latin1.GetString(data));
            }
        }

        return text.ToString();
    }

    private static void Append(StringBuilder text, string heading, string operators)
    {
        _ = text.Append(CultureInfo.InvariantCulture, $"% {heading}\n").Append(operators.TrimEnd('\n')).Append('\n');
    }

    [GeneratedRegex("/(?:BBox|Matrix) ?\\[[^\\]]*\\]|/(?:XStep|YStep) [-0-9.]+", RegexOptions.CultureInvariant)]
    private static partial Regex Placement();
}
