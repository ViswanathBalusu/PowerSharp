// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Rendering.Tests.NativeFixtures;

/// <summary>The committed kernel fixtures are what the managed kernels compute today (T26.05.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class KernelFixtureTests
{
    [TestMethod]
    [Requirement("RR-NAT-001")]
    public void Math_Regenerated_EqualsTheCommittedFile()
    {
        KernelFixture math = KernelFixtureWriter.Math();

        Verify("math.txt", math.Cases);
        Verify("math.sums", math.Sums);
    }

    [TestMethod]
    [Requirement("RR-NAT-001")]
    public void Flatten_Regenerated_EqualsTheCommittedFile()
    {
        KernelFixture flatten = KernelFixtureWriter.Flatten();

        Verify("flatten.txt", flatten.Cases);
        Verify("flatten.sums", flatten.Sums);
    }

    [TestMethod]
    [Requirement("RR-NAT-001")]
    public void Coverage_Regenerated_EqualsTheCommittedFile()
    {
        KernelFixture coverage = KernelFixtureWriter.Coverage();

        Verify("coverage.txt", coverage.Cases);
        Verify("coverage.sums", coverage.Sums);
    }

    [TestMethod]
    [Requirement("RR-NAT-001")]
    public void Clips_Regenerated_EqualTheCommittedFile()
    {
        Verify("clip.txt", KernelFixtureWriter.Clips());
    }

    [TestMethod]
    [Requirement("RR-NAT-001")]
    public void Strokes_Regenerated_EqualTheCommittedFile()
    {
        Verify("stroke.txt", KernelFixtureWriter.Strokes());
    }

    [TestMethod]
    [Requirement("RR-NAT-001")]
    public void Dashes_Regenerated_EqualTheCommittedFile()
    {
        Verify("dash.txt", KernelFixtureWriter.Dashes());
    }

    [TestMethod]
    [Requirement("RR-NAT-001")]
    public void Hairlines_Regenerated_EqualTheCommittedFile()
    {
        Verify("hairline.txt", KernelFixtureWriter.Hairlines());
    }

    [TestMethod]
    [Requirement("RR-NAT-001")]
    public void GradientTables_Regenerated_EqualTheCommittedFile()
    {
        Verify("gradient-lut.txt", KernelFixtureWriter.GradientTables());
    }

    [TestMethod]
    [Requirement("RR-NAT-001")]
    public void Gradients_Regenerated_EqualTheCommittedFile()
    {
        Verify("gradient-t.txt", KernelFixtureWriter.Gradients());
    }

    [TestMethod]
    [Requirement("RR-NAT-001")]
    public void Patterns_Regenerated_EqualTheCommittedFile()
    {
        Verify("pattern.txt", KernelFixtureWriter.Patterns());
    }

    [TestMethod]
    [Requirement("RR-NAT-001")]
    public void ImagePaints_Regenerated_EqualTheCommittedFile()
    {
        Verify("image-paint.txt", KernelFixtureWriter.ImagePaints());
    }

    [TestMethod]
    [Requirement("RR-NAT-001")]
    public void Sampling_Regenerated_EqualTheCommittedFile()
    {
        Verify("sampling.txt", KernelFixtureWriter.Sampling());
    }

    [TestMethod]
    [Requirement("RR-NAT-001")]
    public void DistanceTransforms_Regenerated_EqualTheCommittedFile()
    {
        Verify("edt.txt", KernelFixtureWriter.DistanceTransforms());
    }

    [TestMethod]
    [Requirement("RR-NAT-001")]
    public void Resampling_Regenerated_EqualTheCommittedFile()
    {
        Verify("resample.txt", KernelFixtureWriter.Resampling());
    }

    [TestMethod]
    [Requirement("RR-NAT-001")]
    public void Blurs_Regenerated_EqualTheCommittedFile()
    {
        Verify("blur.txt", KernelFixtureWriter.Blurs());
    }

    [TestMethod]
    [Requirement("RR-NAT-001")]
    public void Layers_Regenerated_EqualTheCommittedFile()
    {
        Verify("layers.txt", KernelFixtureWriter.LayerPagesText());
    }

    [TestMethod]
    [Requirement("RR-NAT-001")]
    public void SoftMasks_Regenerated_EqualTheCommittedFile()
    {
        Verify("softmask.txt", KernelFixtureWriter.SoftMasks());
    }

    [TestMethod]
    [Requirement("RR-NAT-001")]
    public void Effects_Regenerated_EqualTheCommittedFile()
    {
        Verify("effects.txt", KernelFixtureWriter.EffectPages());
    }

    [TestMethod]
    [Requirement("RR-NAT-001")]
    public void Blends_Regenerated_EqualTheCommittedFile()
    {
        Verify("blend.txt", KernelFixtureWriter.Blends());
    }

    [TestMethod]
    [Requirement("RR-NAT-001")]
    public void Operators_Regenerated_EqualTheCommittedFile()
    {
        Verify("operators.txt", KernelFixtureWriter.Operators());
    }

    [TestMethod]
    [Requirement("RR-NAT-001")]
    public void Sweeps_Regenerated_EqualTheCommittedFile()
    {
        Verify("sweep.txt", KernelFixtureWriter.Sweeps());
    }

    private static void Verify(string file, string generated)
    {
        string path = RepositoryFiles.Path(KernelFixtureWriter.Directory + "/" + file);
        if (SnapshotMode.IsUpdateMode())
        {
            File.WriteAllText(path, generated);
        }

        string committed = File.ReadAllText(path);
        if (!string.Equals(committed, generated, StringComparison.Ordinal))
        {
            string[] expected = committed.Split('\n');
            string[] actual = generated.Split('\n');
            int line = 0;
            while (line < expected.Length && line < actual.Length && expected[line] == actual[line])
            {
                line++;
            }

            Assert.Fail($"{file} differs at line {line + 1}: the managed kernel gives '{actual.ElementAtOrDefault(line)}', the file says '{expected.ElementAtOrDefault(line)}'. See the README beside the file.");
        }
    }
}
