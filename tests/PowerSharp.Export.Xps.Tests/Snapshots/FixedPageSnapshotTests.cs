// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Testing;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Export.Xps.Tests.Snapshots;

/// <summary>
/// The FixedPage markup of every conformance scene of the display list (T28.12.02, spec 28 TR-XPS-003) against golden files. Set the variable of
/// <see cref="Snapshot.UpdateEnvironmentVariable"/> to 1 to write them again after a change that is meant.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-XPS-003")]
public sealed class FixedPageSnapshotTests
{
    public static IEnumerable<string> Scenes()
    {
        return ConformanceScenes.All.Select(static scene => scene.Name);
    }

    [TestMethod]
    [DynamicData(nameof(Scenes))]
    public void Scene_Export_MatchesTheGoldenMarkup(string name)
    {
        byte[] package = Export(name, XpsVariant.MsXps);

        Snapshot.Match(Encoding.UTF8.GetString(XpsTestPackage.Read(package)[XpsExported.PageName]), name, ".xml");
    }

    [TestMethod]
    [DynamicData(nameof(Scenes))]
    [Requirement("TR-XPS-002")]
    public void Scene_Export_ValidatesAgainstTheSchemas(string name)
    {
        foreach (XpsVariant variant in (XpsVariant[])[XpsVariant.OpenXps, XpsVariant.MsXps])
        {
            using var package = new MemoryStream(Export(name, variant));

            XpsValidation.AssertValid(package, name + " as " + variant);
        }
    }

    private static byte[] Export(string name, XpsVariant variant)
    {
        ConformanceScene scene = ConformanceScenes.Load(name);
        using Presentation presentation = XpsTestPackage.Deck(1);
        foreach (System.ReadOnlyMemory<byte> asset in scene.Assets.Values)
        {
            _ = presentation.Images.Add(asset.ToArray());
        }

        using var output = new MemoryStream();
        var options = new XpsExportOptions { Thumbnail = null, Variant = variant };
        _ = XpsExportPipeline.Export(presentation, output, options, variant, extensionMismatch: false, default, _ => scene.List);
        _ = XpsTestPackage.Check(output.ToArray());
        return output.ToArray();
    }
}
