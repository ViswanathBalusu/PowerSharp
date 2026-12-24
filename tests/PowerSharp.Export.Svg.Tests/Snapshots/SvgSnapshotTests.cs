// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Graphics.Testing;
using PowerSharp.Rendering;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Export.Svg.Tests.Snapshots;

/// <summary>
/// The markup of every conformance scene of the display list in both profiles and both text modes (T29.16.02, spec 29 TR-SVG-002) against golden files. The golden file of a
/// scene is that of SVG 1.1 with text; another profile or text mode has a golden file of its own only where its markup differs. A data URI stands in the files as the hash of
/// its bytes. Set the variable of <see cref="Snapshot.UpdateEnvironmentVariable"/> to 1 to write the files again after a change that is meant.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-SVG-002")]
public sealed partial class SvgSnapshotTests
{
    private static readonly (string Suffix, SvgProfile Profile, SvgTextMode Text)[] s_variants =
    [
        (".svg2", SvgProfile.Svg2, SvgTextMode.Text),
        (".outlines", SvgProfile.Svg11, SvgTextMode.Outlines),
        (".svg2-outlines", SvgProfile.Svg2, SvgTextMode.Outlines),
    ];

    public static IEnumerable<string> Scenes()
    {
        return ConformanceScenes.All.Select(static scene => scene.Name);
    }

    [TestMethod]
    [DynamicData(nameof(Scenes))]
    public void Scene_Export_MatchesTheGoldenMarkup(string name)
    {
        string basic = Export(name, SvgProfile.Svg11, SvgTextMode.Text);
        Snapshot.Match(basic, name, ".svg");
        foreach ((string suffix, SvgProfile profile, SvgTextMode text) in s_variants)
        {
            string markup = Export(name, profile, text);
            string golden = GoldenOfVariant(name + suffix);
            if (File.Exists(golden) || markup != basic)
            {
                Snapshot.Match(markup, name + suffix, ".svg");
            }
        }
    }

    // The path that Match uses for this test, so that a variant that differs without a golden file fails as a missing file.
    private static string GoldenOfVariant(string name, [CallerFilePath] string file = "")
    {
        return Snapshot.GetGoldenPath(file, nameof(Scene_Export_MatchesTheGoldenMarkup), name, ".svg");
    }

    private static string Export(string name, SvgProfile profile, SvgTextMode text)
    {
        ConformanceScene scene = ConformanceScenes.Load(name);
        using var presentation = Presentation.Create();
        foreach (System.ReadOnlyMemory<byte> asset in scene.Assets.Values)
        {
            _ = presentation.Images.Add(asset.ToArray());
        }

        SvgExportOptions options = SvgExportOptions.Default with { Profile = profile, Text = text };
        using var writer = SvgDocumentWriter.Start(presentation, options, SlidePageLayout.Default);
        using var document = new MemoryStream();
        _ = writer.WriteList(scene.List, document, name, 1, declaration: true, default);
        string markup = Encoding.UTF8.GetString(document.ToArray());
        _ = XDocument.Parse(markup);

        // One element to a line, so that a difference is readable.
        return DataUri().Replace(markup, static match => match.Groups[1].Value + "sha256:" + System.Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(match.Groups[2].Value))))
            .Replace("><", ">\n<", System.StringComparison.Ordinal);
    }

    [GeneratedRegex("(data:[^;\"']+;base64,)([A-Za-z0-9+/=]+)")]
    private static partial Regex DataUri();
}
