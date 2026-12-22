// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Testing;
using static PowerSharp.Tests.Formats.Pptx.Omml.OmmlReadHarness;

namespace PowerSharp.Tests.Formats.Pptx.Omml;

/// <summary>Writing of the structures (T19.03.01, SR-MTH-001 to SR-MTH-003, SR-MTH-010, SR-MTH-011, SR-MTH-020 to SR-MTH-037). The expected XML is written by hand from the schema.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-MTH-010")]
[Requirement("SR-MTH-011")]
[Requirement("SR-MTH-031")]
public sealed class StructureWriteTests
{
    public static IEnumerable<object[]> Fixtures => MathFixtures.Nodes.Keys.Select(static name => new object[] { name });

    [TestMethod]
    [DynamicData(nameof(Fixtures))]
    public void AFixture_IsWrittenInTheOrderOfTheSchema(string name)
    {
        Assert.AreEqual(MathFixtures.Nodes[name], OmmlWriteHarness.RoundTrip(MathFixtures.Nodes[name]));
    }

    [TestMethod]
    [Requirement("SR-MTH-037")]
    public void TheSizeOfAnArgument_IsLeftOut_WhenTheArgumentShowsNothing()
    {
        // PowerPoint 16.0 (build 20625) does not open a file with m:argSz in such an argument.
        const string Size = "<m:argPr><m:argSz m:val=\"2\"/></m:argPr>";
        const string EmptyRun = "<m:r><m:t/></m:r>";

        Assert.AreEqual("<m:sSup><m:e/><m:sup/></m:sSup>", OmmlWriteHarness.RoundTrip("<m:sSup><m:e>" + Size + "</m:e><m:sup>" + Size + "</m:sup></m:sSup>"));
        Assert.AreEqual("<m:sSup><m:e/><m:sup>" + EmptyRun + "</m:sup></m:sSup>", OmmlWriteHarness.RoundTrip("<m:sSup><m:e/><m:sup>" + Size + EmptyRun + "</m:sup></m:sSup>"));
    }

    [TestMethod]
    public void ADisplayParagraph_IsWrittenWithItsJustificationAndZones()
    {
        var item = (MathItem)Read(MathFixtures.Paragraph, out _);

        Assert.AreEqual(MathFixtures.Paragraph, OmmlWriteHarness.Write(item.Content));
    }

    [TestMethod]
    public void AStructureBuiltInCode_DeclaresNothingThatWasNotSet()
    {
        var fraction = new MathFraction();
        fraction.Numerator.Add(new MathRun("a"));
        const string Numerator = "<m:num><m:r><a:rPr><a:latin typeface=\"Cambria Math\"/></a:rPr><m:t>a</m:t></m:r></m:num>";
        Assert.AreEqual("<m:f>" + Numerator + "<m:den/></m:f>", OmmlWriteHarness.Write(fraction));

        fraction = (MathFraction)fraction.Clone();
        fraction.Kind = MathFractionKind.NoBar;
        Assert.AreEqual("<m:f><m:fPr><m:type m:val=\"noBar\"/></m:fPr>" + Numerator + "<m:den/></m:f>", OmmlWriteHarness.Write(fraction));
    }

    [TestMethod]
    public void AMatrixBuiltInCode_HasColumnsThatCoverIt()
    {
        Assert.AreEqual(
            "<m:m><m:mPr><m:mcs><m:mc><m:mcPr><m:count m:val=\"3\"/></m:mcPr></m:mc></m:mcs></m:mPr><m:mr><m:e/><m:e/><m:e/></m:mr></m:m>",
            OmmlWriteHarness.Write(new MathMatrix(1, 3)));
    }

    [TestMethod]
    public void TheColumnsOfAMatrix_AreNormalized()
    {
        const string Center = "<m:mcJc m:val=\"center\"/></m:mcPr></m:mc>";
        string rows = "<m:mr>" + Arg("e", "1") + Arg("e", "2") + Arg("e", "3") + "</m:mr></m:m>";

        Assert.AreEqual(
            "<m:m><m:mPr><m:mcs><m:mc><m:mcPr><m:count m:val=\"3\"/>" + Center + "</m:mcs></m:mPr>" + rows,
            OmmlWriteHarness.RoundTrip("<m:m><m:mPr><m:mcs><m:mc><m:mcPr><m:count m:val=\"2\"/>" + Center + "<m:mc><m:mcPr><m:count m:val=\"1\"/>" + Center + "</m:mcs></m:mPr>" + rows));
    }

    [TestMethod]
    public void UnknownContent_StaysWhereItWas()
    {
        const string Unknown = "<x:u x:v=\"1\"><x:c>t</x:c></x:u>";
        string[] cases =
        [
            "<m:f><m:fPr><m:type m:val=\"bar\"/>" + Unknown + MathFixtures.Control + "</m:fPr>" + Arg("num", "a") + Arg("den", "b") + "</m:f>",
            "<m:f>" + Arg("num", "a") + Unknown + Arg("den", "b") + "</m:f>",
            "<m:f x:k=\"1\">" + Arg("num", "a") + Arg("den", "b") + Unknown + "</m:f>",
            "<m:sSup><m:e x:k=\"1\">" + Run("a") + Unknown + Run("b") + "</m:e><m:sup/></m:sSup>",
            Run("a") + Unknown + Run("b"),
            "<m:future m:val=\"1\"><m:e/></m:future>",
            "<m:r x:k=\"1\">" + Unknown + "<m:rPr x:k=\"2\"><m:lit m:val=\"1\"/>" + Unknown + "<m:sty m:val=\"p\"/>" + Unknown + "</m:rPr>" + Unknown + "<a:rPr b=\"1\"/>" + Unknown + "<m:t>x</m:t>" + Unknown + "</m:r>",
            "<m:m><m:mPr><m:mcs><m:mc><m:mcPr><m:count m:val=\"2\"/></m:mcPr></m:mc></m:mcs></m:mPr>" + Unknown + "<m:mr>" + Arg("e", "1") + Unknown + Arg("e", "2") + "</m:mr>" + Unknown + "<m:mr>" + Arg("e", "3")
                + Arg("e", "4") + "</m:mr>" + Unknown + "</m:m>",
        ];

        foreach (string xml in cases)
        {
            Assert.AreEqual(xml, OmmlWriteHarness.RoundTrip(xml));
        }
    }
}
