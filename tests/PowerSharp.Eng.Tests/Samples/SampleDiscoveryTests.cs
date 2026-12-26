// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Samples;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Samples;

/// <summary>Which projects <c>run-samples</c> runs and where it looks for their transcripts.</summary>
[TestClass]
public sealed class SampleDiscoveryTests
{
    [TestMethod]
    public void Find_ReturnsEveryProjectInOrdinalOrderWithItsSiblingExpectedFile()
    {
        using TempFolder folder = new();
        folder.Write("samples/Primitives/UnitsAndColors/UnitsAndColors.csproj", "<Project />");
        folder.Write("samples/Diagnostics/AspNetCoreLogging/AspNetCoreLogging.csproj", "<Project />");
        folder.Write("samples/Zeta/Deep/Er/Er.csproj", "<Project />");
        folder.Write("samples/Primitives/UnitsAndColors/Program.cs", "// not a project");

        IReadOnlyList<SampleProject> samples = SampleDiscovery.Find(folder.Combine("samples"));

        Assert.AreEqual("Diagnostics/AspNetCoreLogging|Primitives/UnitsAndColors|Zeta/Deep/Er", string.Join('|', samples.Select(static sample => sample.Name)));
        string sampleFolder = folder.Combine("samples", "Primitives", "UnitsAndColors");
        string project = Path.Combine(sampleFolder, "UnitsAndColors.csproj");
        string expected = Path.Combine(sampleFolder, "UnitsAndColors.expected.txt");
        Assert.AreEqual(project, samples[1].ProjectPath);
        Assert.AreEqual(expected, samples[1].ExpectedPath);
        Assert.AreEqual(sampleFolder, samples[1].Folder);
    }

    [TestMethod]
    public void Find_SkipsBuildOutputAndPackageFolders()
    {
        using TempFolder folder = new();
        folder.Write("samples/A/Real/Real.csproj", "<Project />");
        folder.Write("samples/A/Real/obj/Fake.csproj", "<Project />");
        folder.Write("samples/A/Real/bin/Release/Fake2.csproj", "<Project />");
        folder.Write("samples/node_modules/pkg/Fake3.csproj", "<Project />");

        IReadOnlyList<SampleProject> samples = SampleDiscovery.Find(folder.Combine("samples"));

        Assert.AreEqual("A/Real", samples.Single().Name);
    }

    [TestMethod]
    public void Find_LeavesOutWhatRunsInAPage()
    {
        using TempFolder folder = new();
        folder.Write("samples/Page/Page.csproj", "<Project Sdk=\"Microsoft.NET.Sdk.WebAssembly\">\n</Project>");
        folder.Write("samples/Console/Console.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n</Project>");

        Assert.AreEqual("Console", SampleDiscovery.Find(folder.Combine("samples")).Single().Name);
    }

    [TestMethod]
    public void Find_UsesTheProjectFileNameForTheExpectedFile()
    {
        using TempFolder folder = new();
        folder.Write("samples/Area/Other.csproj", "<Project />");

        SampleProject sample = SampleDiscovery.Find(folder.Combine("samples")).Single();

        Assert.AreEqual("Area", sample.Name);
        Assert.AreEqual("Other.expected.txt", Path.GetFileName(sample.ExpectedPath));
    }

    [TestMethod]
    public void Find_InAnEmptyFolder_ReturnsNothing()
    {
        using TempFolder folder = new();
        Directory.CreateDirectory(folder.Combine("samples"));

        Assert.IsEmpty(SampleDiscovery.Find(folder.Combine("samples")));
    }

    [TestMethod]
    public void FindRepositoryRoot_WalksUpToTheFolderWithTheSolution()
    {
        using TempFolder folder = new();
        folder.Write("PowerSharp.slnx", "<Solution />");
        Directory.CreateDirectory(folder.Combine("a", "b"));

        Assert.AreEqual(folder.Path, SampleDiscovery.FindRepositoryRoot(folder.Combine("a", "b")));
    }
}
