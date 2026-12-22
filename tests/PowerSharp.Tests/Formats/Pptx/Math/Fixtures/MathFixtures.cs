// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using static PowerSharp.Tests.Formats.Pptx.Omml.OmmlReadHarness;

namespace PowerSharp.Tests.Formats.Pptx.Omml;

/// <summary>
/// One <c>m:oMath</c> node for each structure of ECMA-376-1:2016 section 22.1.2 with all of its properties, written by hand in the order of the schema (CT_* of section 22.1 and annex A.6), in the form that
/// the writer gives: flags as 1 and 0, empty elements closed at once, no declarations (T19.03.01, T19.03.04).
/// </summary>
internal static class MathFixtures
{
    /// <summary>Control properties that every structure can hold.</summary>
    public const string Control = "<m:ctrlPr><a:rPr lang=\"en-US\" sz=\"2400\" i=\"1\"><a:latin typeface=\"Cambria Math\"/></a:rPr></m:ctrlPr>";

    /// <summary>The nodes, by name.</summary>
    public static IReadOnlyDictionary<string, string> Nodes { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["acc"] = "<m:acc><m:accPr><m:chr m:val=\"\u0303\"/>" + Control + "</m:accPr>" + Arg("e", "a") + "</m:acc>",
        ["bar"] = "<m:bar><m:barPr><m:pos m:val=\"top\"/>" + Control + "</m:barPr>" + Arg("e", "a") + "</m:bar>",
        ["borderBox"] = "<m:borderBox><m:borderBoxPr><m:hideTop m:val=\"1\"/><m:hideBot m:val=\"0\"/><m:hideLeft m:val=\"1\"/><m:hideRight m:val=\"0\"/><m:strikeH m:val=\"1\"/><m:strikeV m:val=\"0\"/>"
            + "<m:strikeBLTR m:val=\"1\"/><m:strikeTLBR m:val=\"0\"/>" + Control + "</m:borderBoxPr>" + Arg("e", "a") + "</m:borderBox>",
        ["box"] = "<m:box><m:boxPr><m:opEmu m:val=\"1\"/><m:noBreak m:val=\"0\"/><m:diff m:val=\"1\"/><m:brk m:alnAt=\"2\"/><m:aln m:val=\"1\"/>" + Control + "</m:boxPr>" + Arg("e", "a") + "</m:box>",
        ["d"] = "<m:d><m:dPr><m:begChr m:val=\"[\"/><m:sepChr m:val=\"\"/><m:endChr m:val=\"]\"/><m:grow m:val=\"0\"/><m:shp m:val=\"match\"/>" + Control + "</m:dPr>" + Arg("e", "a") + Arg("e", "b") + Arg("e", "c") + "</m:d>",
        ["eqArr"] = "<m:eqArr><m:eqArrPr><m:baseJc m:val=\"top\"/><m:maxDist m:val=\"1\"/><m:objDist m:val=\"0\"/><m:rSpRule m:val=\"3\"/><m:rSp m:val=\"120\"/>" + Control + "</m:eqArrPr>" + Arg("e", "a") + Arg("e", "b") + "</m:eqArr>",
        ["f"] = "<m:f><m:fPr><m:type m:val=\"lin\"/>" + Control + "</m:fPr>" + Arg("num", "a") + Arg("den", "b") + "</m:f>",
        ["func"] = "<m:func><m:funcPr>" + Control + "</m:funcPr>" + Arg("fName", "sin") + Arg("e", "x") + "</m:func>",
        ["groupChr"] = "<m:groupChr><m:groupChrPr><m:chr m:val=\"\u23DE\"/><m:pos m:val=\"top\"/><m:vertJc m:val=\"bot\"/>" + Control + "</m:groupChrPr>" + Arg("e", "a") + "</m:groupChr>",
        ["limLow"] = "<m:limLow><m:limLowPr>" + Control + "</m:limLowPr>" + Arg("e", "lim") + Arg("lim", "n") + "</m:limLow>",
        ["limUpp"] = "<m:limUpp><m:limUppPr>" + Control + "</m:limUppPr>" + Arg("e", "lim") + Arg("lim", "n") + "</m:limUpp>",
        ["m"] = "<m:m><m:mPr><m:baseJc m:val=\"center\"/><m:plcHide m:val=\"1\"/><m:rSpRule m:val=\"4\"/><m:cGpRule m:val=\"3\"/><m:rSp m:val=\"2\"/><m:cSp m:val=\"240\"/><m:cGp m:val=\"360\"/>"
            + "<m:mcs><m:mc><m:mcPr><m:count m:val=\"2\"/><m:mcJc m:val=\"center\"/></m:mcPr></m:mc><m:mc><m:mcPr><m:count m:val=\"1\"/><m:mcJc m:val=\"right\"/></m:mcPr></m:mc></m:mcs>" + Control + "</m:mPr>"
            + "<m:mr>" + Arg("e", "1") + Arg("e", "2") + Arg("e", "3") + "</m:mr><m:mr>" + Arg("e", "4") + "<m:e/>" + Arg("e", "6") + "</m:mr></m:m>",
        ["nary"] = "<m:nary><m:naryPr><m:chr m:val=\"\u2211\"/><m:limLoc m:val=\"undOvr\"/><m:grow m:val=\"1\"/><m:subHide m:val=\"0\"/><m:supHide m:val=\"1\"/>" + Control + "</m:naryPr>" + Arg("sub", "i") + "<m:sup/>" + Arg("e", "x") + "</m:nary>",
        ["phant"] = "<m:phant><m:phantPr><m:show m:val=\"0\"/><m:zeroWid m:val=\"1\"/><m:zeroAsc m:val=\"0\"/><m:zeroDesc m:val=\"1\"/><m:transp m:val=\"0\"/>" + Control + "</m:phantPr>" + Arg("e", "a") + "</m:phant>",
        ["rad"] = "<m:rad><m:radPr><m:degHide m:val=\"1\"/>" + Control + "</m:radPr><m:deg/>" + Arg("e", "x") + "</m:rad>",
        ["sPre"] = "<m:sPre><m:sPrePr>" + Control + "</m:sPrePr>" + Arg("sub", "a") + Arg("sup", "b") + Arg("e", "x") + "</m:sPre>",
        ["sSub"] = "<m:sSub><m:sSubPr>" + Control + "</m:sSubPr>" + Arg("e", "x") + Arg("sub", "a") + "</m:sSub>",
        ["sSup"] = "<m:sSup><m:sSupPr>" + Control + "</m:sSupPr>" + Arg("e", "x") + Arg("sup", "b") + "</m:sSup>",
        ["sSubSup"] = "<m:sSubSup><m:sSubSupPr><m:alnScr m:val=\"1\"/>" + Control + "</m:sSubSupPr>" + Arg("e", "x") + Arg("sub", "a") + Arg("sup", "b") + "</m:sSubSup>",
        ["argument"] = "<m:sSup><m:e><m:argPr><m:argSz m:val=\"-1\"/></m:argPr>" + Run("x") + Control + "</m:e><m:sup><m:argPr><m:argSz m:val=\"2\"/></m:argPr>" + Run("y") + "</m:sup></m:sSup>",
        ["run with a style"] = "<m:r><m:rPr><m:lit m:val=\"1\"/><m:scr m:val=\"script\"/><m:sty m:val=\"bi\"/><m:brk m:alnAt=\"3\"/><m:aln m:val=\"1\"/></m:rPr><a:rPr lang=\"en-US\" b=\"1\"/><m:t xml:space=\"preserve\"> x </m:t></m:r>",
        ["run of normal text"] = "<m:r><m:rPr><m:nor m:val=\"1\"/></m:rPr><w:rPr><w:rFonts w:ascii=\"Cambria Math\"/><w:b/></w:rPr><m:t>if  </m:t></m:r>".Replace("<m:t>", "<m:t xml:space=\"preserve\">", StringComparison.Ordinal),
        ["revision marks"] = "<m:f><m:fPr><m:ctrlPr><w:ins w:id=\"1\" w:author=\"A\"/></m:ctrlPr></m:fPr>" + Arg("num", "a") + Arg("den", "b") + "</m:f>",
        ["bare"] = "<m:f><m:num/><m:den/></m:f>",
    };

    /// <summary>A display paragraph with every node on its own zone.</summary>
    public static string Paragraph { get; } = "<m:oMathPara><m:oMathParaPr><m:jc m:val=\"left\"/></m:oMathParaPr>" + string.Concat(Nodes.Values.Select(static node => "<m:oMath>" + node + "</m:oMath>")) + "</m:oMathPara>";
}
