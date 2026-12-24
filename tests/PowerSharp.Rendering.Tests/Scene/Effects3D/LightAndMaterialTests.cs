// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PowerSharp.Formatting;
using PowerSharp.Rendering.Scene;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Rendering.Tests.Scene.Effects3D;

/// <summary>
/// The tables of light rigs, materials and bevels (T24.06.02): they are complete, and <c>docs/rendering/3d-presets.md</c> holds the values that
/// the rendering reads. <c>POWERSHARP_UPDATE_GOLDEN=1</c> writes the tables of the document.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-186")]
public sealed class LightAndMaterialTests
{
    private const string Begin = "<!-- light-and-material:begin -->\n";
    private const string End = "<!-- light-and-material:end -->";

    private static string Number(double value)
    {
        return value.ToString("0.######", CultureInfo.InvariantCulture);
    }

    private static string Color(LightIntensity light)
    {
        return Number(light.Red) + " " + Number(light.Green) + " " + Number(light.Blue);
    }

    private static string Tables()
    {
        var text = new StringBuilder("\n### Light rigs\n\nAmbient light and each light of a rig as red, green and blue intensities; the direction points from the surface to the light.\n\n| Rig | Ambient | Lights (direction x y z / diffuse / specular) |\n|---|---|---|\n");
        foreach (LightRigType rig in Enum.GetValues<LightRigType>().Where(static rig => rig != LightRigType.Unknown).OrderBy(static rig => (int)rig))
        {
            LightRigDefinition definition = LightRigPresets.Get(rig);
            string lights = string.Join("; ", definition.Lights.Select(static light => $"{Number(light.X)} {Number(light.Y)} {Number(light.Z)} / {Color(light.Diffuse)} / {Color(light.Specular)}"));
            text.Append(CultureInfo.InvariantCulture, $"| {rig} | {Color(definition.Ambient)} | {lights} |\n");
        }

        text.Append("\n### Directions\n\n| Direction | Turn of the rig in degrees, clockwise |\n|---|---|\n");
        foreach (LightRigDirection direction in Enum.GetValues<LightRigDirection>().Where(static direction => direction != LightRigDirection.Unknown).OrderBy(static direction => (int)direction))
        {
            text.Append(CultureInfo.InvariantCulture, $"| {direction} | {Number(LightRigPresets.GetDirectionAngle(direction).Degrees)} |\n");
        }

        text.Append("\n### Materials\n\n| Material | Ambient | Diffuse | Emission | Specular | Exponent | Model | Tint | Whitening | Facing opacity | Edge opacity | Opacity exponent | Edge level | Edge strength | Edge exponent |\n|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|\n");
        foreach (PresetMaterial material in Enum.GetValues<PresetMaterial>().Where(static material => material != PresetMaterial.Unknown).OrderBy(static material => (int)material))
        {
            MaterialDefinition m = MaterialPresets.Get(material);
            text.Append(CultureInfo.InvariantCulture, $"| {material} | {Number(m.Ambient)} | {Number(m.Diffuse)} | {Number(m.Emission)} | {Number(m.Specular)} | {Number(m.SpecularExponent)} | {m.SpecularModel} | {Number(m.SpecularTint)} | {Number(m.Whitening)} | {Number(m.FacingOpacity)} | {Number(m.EdgeOpacity)} | {Number(m.OpacityExponent)} | {Number(m.EdgeLevel)} | {Number(m.EdgeStrength)} | {Number(m.EdgeExponent)} |\n");
        }

        text.Append("\n### Bevels\n\nThe tilt of the surface in degrees at 60 places from the outer to the inner edge of the bevel: place i is at (i + 0.75) / 60 of its width. A positive tilt faces away from the shape, a negative one its middle.\n\n| Bevel | Tilt |\n|---|---|\n");
        foreach (BevelPreset bevel in Enum.GetValues<BevelPreset>().Where(static bevel => bevel != BevelPreset.Unknown).OrderBy(static bevel => (int)bevel))
        {
            text.Append(CultureInfo.InvariantCulture, $"| {bevel} | {string.Join(' ', BevelProfiles.Get(bevel).ToArray().Select(Number))} |\n");
        }

        return text.Append('\n').ToString();
    }

    [TestMethod]
    public void TheDocument_HoldsTheTablesThatTheRenderingReads()
    {
        string path = RepositoryFiles.Path("docs/rendering/3d-presets.md");
        string document = File.ReadAllText(path).ReplaceLineEndings("\n");
        int start = document.IndexOf(Begin, StringComparison.Ordinal) + Begin.Length;
        int end = document.IndexOf(End, StringComparison.Ordinal);
        Assert.IsTrue(start >= Begin.Length && end >= start, "The markers of the tables are missing.");
        if (Environment.GetEnvironmentVariable("POWERSHARP_UPDATE_GOLDEN") == "1")
        {
            document = document[..start] + Tables() + document[end..];
            File.WriteAllText(path, document);
            end = document.IndexOf(End, StringComparison.Ordinal);
        }

        Assert.AreEqual(Tables(), document[start..end]);
    }

    [TestMethod]
    public void EveryBevelPreset_HasAProfile()
    {
        foreach (BevelPreset preset in Enum.GetValues<BevelPreset>())
        {
            Assert.AreEqual(BevelProfiles.SampleCount, BevelProfiles.Get(preset).Length, preset.ToString());
        }
    }
}
