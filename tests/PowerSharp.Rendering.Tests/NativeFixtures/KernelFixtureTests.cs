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
