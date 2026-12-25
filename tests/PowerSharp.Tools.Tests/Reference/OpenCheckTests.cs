// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using PowerSharp.ReferenceRenderTool;
using PowerSharp.Testing;
using PowerSharp.Testing.Visual;

namespace PowerSharp.Tools.Tests.Reference;

/// <summary>Tests of <c>powersharp-reference-render open-check</c> (T36.15.05; FR-TST-097, FR-TST-176, FR-TST-504).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-097")]
[Requirement("FR-TST-504")]
public sealed class OpenCheckTests
{
    [TestMethod]
    public void Files_AreOpenedAndTheControlIsRefused()
    {
        using ReferenceFixture fixture = new ReferenceFixture().With("a", "source");
        string folder = Write(fixture, ("1.pptx", "slides=2", 2, false), ("control.pptx", "refuse", 2, true));

        (int code, string output, _) = fixture.Tool(new FakePowerPoint(), "open-check", "--folder", folder);

        Assert.AreEqual(Cli.Success, code, output);
        OpenCheckReport report = Read(folder);
        Assert.AreEqual("Opened Refused", string.Join(' ', report.Results.Select(static result => result.Outcome)));
        Assert.AreEqual(("windows", "16.0", "100"), (report.Platform, report.Version, report.Build));
    }

    [TestMethod]
    [DataRow("refuse", false, "without a repair")]
    [DataRow("hang", false, "in time")]
    [DataRow("slides=3", false, "found 3 slides instead of 2")]
    [DataRow("slides=2", true, "opened the damaged control file")]
    public void Problem_FailsTheRun(string text, bool isControl, string problem)
    {
        using ReferenceFixture fixture = new ReferenceFixture().With("a", "source");
        string folder = Write(fixture, ("1.pptx", text, 2, isControl));

        (int code, string output, _) = fixture.Tool(new FakePowerPoint(), "open-check", "--folder", folder);

        Assert.AreEqual(Cli.Failed, code);
        StringAssert.Contains(output, problem);
    }

    // PowerPoint for macOS would show a dialog for the damaged file.
    [TestMethod]
    public void Mac_IsNotGivenTheControl()
    {
        using ReferenceFixture fixture = new ReferenceFixture().With("a", "source");
        string folder = Write(fixture, ("1.pptx", "slides=2", 2, false), ("control.pptx", "refuse", 2, true));
        FakePowerPoint session = new(ReferenceProvenance.MacOS);

        Assert.AreEqual(Cli.Success, fixture.Tool(session, "open-check", "--folder", folder).Code);

        CollectionAssert.DoesNotContain(session.Calls, "open refuse");
        Assert.AreEqual(OpenOutcome.Skipped, Read(folder).Results[1].Outcome);
    }

    // Only files of the list that were made of a corpus file reach PowerPoint.
    [TestMethod]
    [DataRow("../1.pptx", "team/a", null)]
    [DataRow("1.pptx", "team/unknown", null)]
    [DataRow("1.pptx", "team/bad", null)]
    [DataRow("1.pptx", "team/a", "0000")]
    [DataRow("2.pptx", "team/a", null)]
    public void OtherFiles_AreNotOpened(string name, string corpus, string? sha256)
    {
        using ReferenceFixture fixture = new ReferenceFixture().With("a", "source").With("bad", "source 2", tags: ["malformed"]);
        string folder = Write(fixture, ("1.pptx", "slides=2", 2, false));
        var list = OpenCheckList.Parse(File.ReadAllText(Path.Combine(folder, OpenCheckList.FileName)));
        OpenCheckItem item = list.Items[0] with { Name = name, Corpus = corpus, Sha256 = sha256 ?? list.Items[0].Sha256 };
        File.WriteAllText(Path.Combine(folder, OpenCheckList.FileName), new OpenCheckList([item]).ToJson());
        FakePowerPoint session = new();

        _ = fixture.Tool(session, "open-check", "--folder", folder);

        Assert.AreEqual("start, end", string.Join(", ", session.Calls));
        Assert.AreEqual(OpenOutcome.Skipped, Read(folder).Results[0].Outcome);
    }

    private static string Write(ReferenceFixture fixture, params (string Name, string Text, int Slides, bool IsControl)[] files)
    {
        string folder = Path.Combine(fixture.Root, "check");
        _ = Directory.CreateDirectory(folder);
        List<OpenCheckItem> items = [];
        foreach ((string name, string text, int slides, bool isControl) in files)
        {
            byte[] content = Encoding.UTF8.GetBytes(text);
            File.WriteAllBytes(Path.Combine(folder, name), content);
            items.Add(new OpenCheckItem(name, "team/a", "pptx", Convert.ToHexStringLower(SHA256.HashData(content)), slides, isControl));
        }

        File.WriteAllText(Path.Combine(folder, OpenCheckList.FileName), new OpenCheckList(items).ToJson());
        return folder;
    }

    private static OpenCheckReport Read(string folder)
    {
        return OpenCheckReport.Parse(File.ReadAllText(Path.Combine(folder, OpenCheckReport.FileName)));
    }
}
