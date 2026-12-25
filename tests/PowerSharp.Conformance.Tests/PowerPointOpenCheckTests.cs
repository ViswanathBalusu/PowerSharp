// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Xml;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Visual;

namespace PowerSharp.Conformance.Tests;

/// <summary>
/// T36.15.05: what the round trip sends to the open check of the reference tool, and how it judges the answer. The answers are made here; the nightly job gets them from
/// PowerPoint.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-TST-097")]
public sealed class PowerPointOpenCheckTests
{
    [TestMethod]
    public void Write_AddsADamagedControl()
    {
        using var folder = new TestTempDirectory();
        byte[] deck = MinimalPptx.CreateBuilder().Build();

        OpenCheckList list = PowerPointOpenCheck.Write([new RoundTripOutput("team/a", "pptx", deck, 1), new RoundTripOutput("team/b", "pptx", deck, 1)], folder.Path);

        Assert.AreEqual("output-0001.pptx output-0002.pptx " + PowerPointOpenCheck.ControlName, string.Join(' ', list.Items.Select(static item => item.Name)));
        Assert.AreEqual(list.ToJson(), OpenCheckList.Parse(File.ReadAllText(folder.GetPath(OpenCheckList.FileName))).ToJson());
        foreach (OpenCheckItem item in list.Items)
        {
            Assert.AreEqual(item.Sha256, Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(folder.GetPath(item.Name)))));
        }

        // The control is a whole archive with one part that is no XML.
        Assert.IsTrue(list.Items[2].IsControl);
        using ZipArchive zip = ZipFile.OpenRead(folder.GetPath(PowerPointOpenCheck.ControlName));
        using Stream slide = zip.GetEntry("ppt/slides/slide1.xml")!.Open();
        using var reader = XmlReader.Create(slide);
        _ = Assert.ThrowsExactly<XmlException>(() =>
        {
            while (reader.Read())
            {
            }
        });
    }

    // A repair prompt, a hang, a lost slide and a control that opens each fail their file.
    [TestMethod]
    [DataRow(OpenOutcome.Opened, 2, false, RoundTripOutcome.Passed)]
    [DataRow(OpenOutcome.Opened, 1, false, RoundTripOutcome.Failed)]
    [DataRow(OpenOutcome.Refused, null, false, RoundTripOutcome.Failed)]
    [DataRow(OpenOutcome.NoAnswer, null, false, RoundTripOutcome.Failed)]
    [DataRow(OpenOutcome.Skipped, null, false, RoundTripOutcome.Skipped)]
    [DataRow(OpenOutcome.NotRun, null, false, RoundTripOutcome.Skipped)]
    [DataRow(OpenOutcome.Refused, null, true, RoundTripOutcome.Passed)]
    [DataRow(OpenOutcome.Opened, 2, true, RoundTripOutcome.Failed)]
    public void Judge_FailsWhatPowerPointRepairs(OpenOutcome outcome, int? slides, bool isControl, RoundTripOutcome expected)
    {
        OpenCheckItem item = new("output-0001.pptx", "team/a", "pptx", new string('a', 64), 2, isControl);
        OpenCheckReport report = new("windows", "16.0", "20625", [new OpenCheckResult(item, outcome, slides, "PowerPoint found a problem with content.")], null);

        RoundTripReport judged = PowerPointOpenCheck.Judge(OpenCheckReport.Parse(report.ToJson()));

        RoundTripFileResult result = judged.Results.Single();
        Assert.AreEqual(expected, result.Outcome);
        Assert.AreEqual(isControl ? PowerPointOpenCheck.ControlName : "team/a", result.Id);
        Assert.AreEqual(expected == RoundTripOutcome.Failed, result.Failures.Any(static failure => failure.RuleId == "PSH-RT-011"));
        StringAssert.Contains(judged.ToString(), "PowerPoint 16.0 (20625) on windows");
    }
}
