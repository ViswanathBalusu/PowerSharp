// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.GeometryGen;

namespace PowerSharp.Tools.Tests;

/// <summary>
/// Tests of tools/GeometryGen (T09.03.01, FR-SHP-081, FR-SHP-082, IR-SHP-004, FR-SHP-153): the tables generated from a three-preset
/// sample compared with golden files, determinism, the <c>--check</c> mode, every failure case of the definition checks, the errata
/// of the ECMA-376 attachment, the byte format read back, the member names, and that the committed tables equal a regeneration from
/// the pinned attachments. Set <c>POWERSHARP_UPDATE_GOLDEN=1</c> to rewrite the golden files from the current output.
/// </summary>
[TestClass]
public sealed class GeometryGeneratorTests
{
    private const string Ns = "http://schemas.openxmlformats.org/drawingml/2006/main";

    private static readonly string[] s_outputFiles = [GeometryGenerator.ShapeFileName, GeometryGenerator.WarpFileName];

    // ---- Golden output, determinism and --check ----

    [TestMethod]
    public void Generate_Sample_MatchesTheGoldenFiles()
    {
        using var folder = new Folder();

        CliOutput result = folder.Run(FixturePath("sample-shapes.xml"), FixturePath("sample-warps.xml"), "--partial");

        Assert.AreEqual(0, result.ExitCode, result.Error);
        StringAssert.Contains(result.Output, "PresetShapeTable.g.cs: 4 of 187 definitions");
        StringAssert.Contains(result.Output, "PresetTextWarpTable.g.cs: 3 of 41 definitions");
        foreach (string name in s_outputFiles)
        {
            AssertGolden(name, folder.Read(name));
        }

        List<GeometryDefinition> shapes = DefinitionParser.Parse(FixturePath("sample-shapes.xml"));
        List<GeometryDefinition> warps = DefinitionParser.Parse(FixturePath("sample-warps.xml"));
        AssertGolden("sample-definitions.txt", DefinitionText.Describe(shapes.Concat(warps)));
    }

    [TestMethod]
    public void Generate_Twice_GivesByteIdenticalFilesWithLfAndNoByteOrderMark()
    {
        using var first = new Folder();
        using var second = new Folder();

        Assert.AreEqual(0, first.Run(FixturePath("sample-shapes.xml"), FixturePath("sample-warps.xml"), "--partial").ExitCode);
        Assert.AreEqual(0, second.Run(FixturePath("sample-shapes.xml"), FixturePath("sample-warps.xml"), "--partial").ExitCode);

        foreach (string name in s_outputFiles)
        {
            byte[] bytes = first.ReadBytes(name);
            CollectionAssert.AreEqual(bytes, second.ReadBytes(name), name);
            Assert.IsFalse(bytes.Contains((byte)'\r'), name + " has a CR.");
            Assert.AreNotEqual(0xEF, bytes[0], name + " starts with a byte order mark.");
        }
    }

    [TestMethod]
    public void Generate_Sample_RecordsTheInputHashesInTheHeaders()
    {
        using var folder = new Folder();

        Assert.AreEqual(0, folder.Run(FixturePath("sample-shapes.xml"), FixturePath("sample-warps.xml"), "--partial").ExitCode);

        StringAssert.Contains(folder.Read(GeometryGenerator.ShapeFileName), "// Input SHA-256: " + Sha256(FixturePath("sample-shapes.xml")) + "\n");
        StringAssert.Contains(folder.Read(GeometryGenerator.WarpFileName), "// Input SHA-256: " + Sha256(FixturePath("sample-warps.xml")) + "\n");
        StringAssert.Contains(folder.Read(GeometryGenerator.ShapeFileName), "internal const string SourceSha256 = \"" + Sha256(FixturePath("sample-shapes.xml")) + "\";");
    }

    [TestMethod]
    public void Check_AfterGenerate_Succeeds()
    {
        using var folder = new Folder();
        Assert.AreEqual(0, folder.Run(FixturePath("sample-shapes.xml"), FixturePath("sample-warps.xml"), "--partial").ExitCode);

        CliOutput result = folder.Run(FixturePath("sample-shapes.xml"), FixturePath("sample-warps.xml"), "--partial", "--check");

        Assert.AreEqual(0, result.ExitCode, result.Error);
        StringAssert.Contains(result.Output, "the committed files match");
    }

    [TestMethod]
    public void Check_WithAChangedOrMissingFile_FailsAndWritesNothing()
    {
        using var folder = new Folder();
        Assert.AreEqual(0, folder.Run(FixturePath("sample-shapes.xml"), FixturePath("sample-warps.xml"), "--partial").ExitCode);
        string stale = folder.Read(GeometryGenerator.ShapeFileName).Replace("RoundRectangle = 25", "RoundRectangle = 26", StringComparison.Ordinal);
        folder.Write(GeometryGenerator.ShapeFileName, stale);
        File.Delete(Path.Combine(folder.Root, GeometryGenerator.WarpFileName));

        CliOutput result = folder.Run(FixturePath("sample-shapes.xml"), FixturePath("sample-warps.xml"), "--partial", "--check");

        Assert.AreEqual(1, result.ExitCode);
        StringAssert.Contains(result.Error, "PresetShapeTable.g.cs differs from a regeneration");
        StringAssert.Contains(result.Error, "PresetTextWarpTable.g.cs differs from a regeneration");
        Assert.AreEqual(stale, folder.Read(GeometryGenerator.ShapeFileName), "--check must not write.");
        Assert.IsFalse(File.Exists(Path.Combine(folder.Root, GeometryGenerator.WarpFileName)));
    }

    [TestMethod]
    public void Check_AcceptsCrLfLineEndsInTheCommittedFiles()
    {
        using var folder = new Folder();
        Assert.AreEqual(0, folder.Run(FixturePath("sample-shapes.xml"), FixturePath("sample-warps.xml"), "--partial").ExitCode);
        foreach (string name in s_outputFiles)
        {
            folder.Write(name, folder.Read(name).ReplaceLineEndings("\r\n"));
        }

        Assert.AreEqual(0, folder.Run(FixturePath("sample-shapes.xml"), FixturePath("sample-warps.xml"), "--partial", "--check").ExitCode);
    }

    [TestMethod]
    public void Run_WithBadArguments_ExitsWithTwo()
    {
        using var folder = new Folder();

        Assert.AreEqual(2, folder.Run("--frobnicate").ExitCode);
        Assert.AreEqual(2, Run("one", "two", "three").ExitCode);
        Assert.AreEqual(2, Run().ExitCode);
        Assert.AreEqual(2, Run("frobnicate", "--root", folder.Root).ExitCode);
        CliOutput missing = folder.Run(Path.Combine(folder.Root, "missing.xml"), FixturePath("sample-warps.xml"));
        Assert.AreEqual(2, missing.ExitCode);
    }

    // ---- Failure cases of the definition checks (FR-SHP-082) ----

    [TestMethod]
    [DataRow("<gd name=\"a\" fmla=\"frob 1 2\" />", "the guide 'a' uses the unknown operator 'frob'", DisplayName = "unknown operator")]
    [DataRow("<gd name=\"a\" fmla=\"pin 0 adj\" />", "the operator 'pin' takes 3 operand(s), the formula has 2", DisplayName = "too few operands")]
    [DataRow("<gd name=\"a\" fmla=\"val 1 2\" />", "the operator 'val' takes 1 operand(s), the formula has 2", DisplayName = "too many operands")]
    [DataRow("<gd name=\"a\" fmla=\"   \" />", "the guide 'a' has an empty formula", DisplayName = "empty formula")]
    [DataRow("<gd name=\"\" fmla=\"val 1\" />", "a guide has an empty name", DisplayName = "empty name")]
    [DataRow("<gd name=\"a\" fmla=\"+- nope 0 0\" />", "the guide 'a' references 'nope', which is neither a built-in guide", DisplayName = "unknown guide")]
    [DataRow("<gd name=\"a\" fmla=\"+- a 0 0\" />", "the guide 'a' references 'a'", DisplayName = "self reference")]
    [DataRow("<gd name=\"a\" fmla=\"+- later 0 0\" /><gd name=\"later\" fmla=\"val 1\" />", "the guide 'a' references 'later'", DisplayName = "forward reference")]
    [DataRow("<gd name=\"a\" fmla=\"+- xH 0 dxB 0\" />", "the operator '+-' takes 3 operand(s), the formula has 4", DisplayName = "four operands outside the errata")]
    [DataRow("<gd name=\"a\" fmla=\"val cd3\" />", "references 'cd3'", DisplayName = "cd3 outside curvedLeftArrow")]
    [DataRow("<gd name=\"a\" fmla=\"val 2000000000000\" />", "the literal '2000000000000' is out of range", DisplayName = "literal out of range")]
    [DataRow("<gd name=\"a\" fmla=\"val 1\" extra=\"1\" />", "unknown attribute 'extra' on 'gd'", DisplayName = "unknown attribute")]
    public void Generate_InvalidGuide_ExitsWithTwoAndNamesTheProblem(string guides, string message)
    {
        AssertInvalid(Shape("rect", "<gdLst xmlns=\"" + Ns + "\">" + guides + "</gdLst>" + SquarePath), message);
    }

    [TestMethod]
    [DataRow("<moveTo><pt x=\"l\" y=\"t\" /></moveTo><arcTwo />", "unknown path command 'arcTwo'", DisplayName = "unknown path command")]
    [DataRow("<cubicBezTo><pt x=\"l\" y=\"t\" /><pt x=\"r\" y=\"b\" /></cubicBezTo>", "'cubicBezTo' must have 3 'pt' element(s), it has 2", DisplayName = "too few points")]
    [DataRow("<lnTo><pos x=\"l\" y=\"t\" /></lnTo>", "unknown element 'pos' in 'lnTo'", DisplayName = "point element misnamed")]
    [DataRow("<arcTo wR=\"w\" hR=\"h\" stAng=\"0\" />", "'arcTo' has no 'swAng' attribute", DisplayName = "arc without swing")]
    [DataRow("<lnTo><pt x=\"l\" /></lnTo>", "'pt' has no 'y' attribute", DisplayName = "point without y")]
    [DataRow("<close><pt x=\"l\" y=\"t\" /></close>", "'close' must have 0 'pt' element(s), it has 1", DisplayName = "close with a point")]
    public void Generate_InvalidPathCommand_ExitsWithTwoAndNamesTheProblem(string commands, string message)
    {
        AssertInvalid(Shape("rect", "<pathLst xmlns=\"" + Ns + "\"><path>" + commands + "</path></pathLst>"), message);
    }

    [TestMethod]
    [DataRow("<pathLst xmlns=\"" + Ns + "\"><path fill=\"brighten\" /></pathLst>", "unknown fill mode 'brighten'", DisplayName = "unknown fill mode")]
    [DataRow("<pathLst xmlns=\"" + Ns + "\"><path w=\"-1\" /></pathLst>", "'w' must be a non-negative coordinate, not '-1'", DisplayName = "negative path width")]
    [DataRow("<pathLst xmlns=\"" + Ns + "\"><path stroke=\"yes\" /></pathLst>", "'stroke' must be a boolean, not 'yes'", DisplayName = "bad boolean")]
    [DataRow("<pathLst xmlns=\"" + Ns + "\"><path frob=\"1\" /></pathLst>", "unknown attribute 'frob' on 'path'", DisplayName = "unknown path attribute")]
    [DataRow("<extLst xmlns=\"" + Ns + "\" />", "unknown element 'extLst'", DisplayName = "unknown element")]
    [DataRow("<pathLst xmlns=\"" + Ns + "\" /><pathLst xmlns=\"" + Ns + "\" />", "the element 'pathLst' appears twice", DisplayName = "list twice")]
    [DataRow("<pathLst />", "the element 'pathLst' is not in the DrawingML namespace", DisplayName = "no namespace")]
    [DataRow("<gdLst xmlns=\"" + Ns + "\"><guide name=\"a\" fmla=\"val 1\" /></gdLst>", "unknown element 'guide' in 'gdLst'", DisplayName = "unknown list item")]
    [DataRow("<ahLst xmlns=\"" + Ns + "\"><ahXY gdRefX=\"w\"><pos x=\"l\" y=\"t\" /></ahXY></ahLst>", "'gdRefX' names 'w', which is not an adjust value of the definition", DisplayName = "handle reference not an adjust value")]
    [DataRow("<ahLst xmlns=\"" + Ns + "\"><ahXY /></ahLst>", "'ahXY' must have exactly one 'pos' element", DisplayName = "handle without position")]
    [DataRow("<ahLst xmlns=\"" + Ns + "\"><ahRound /></ahLst>", "unknown element 'ahRound' in 'ahLst'", DisplayName = "unknown handle")]
    [DataRow("<ahLst xmlns=\"" + Ns + "\"><ahPolar minX=\"0\"><pos x=\"l\" y=\"t\" /></ahPolar></ahLst>", "unknown attribute 'minX' on 'ahPolar'", DisplayName = "XY attribute on a polar handle")]
    [DataRow("<cxnLst xmlns=\"" + Ns + "\"><cxn ang=\"nope\"><pos x=\"l\" y=\"t\" /></cxn></cxnLst>", "'cxn' references 'nope'", DisplayName = "unknown site angle")]
    [DataRow("<rect l=\"l\" t=\"t\" r=\"r\" xmlns=\"" + Ns + "\" />", "'rect' has no 'b' attribute", DisplayName = "text rectangle without bottom")]
    [DataRow("<avLst xmlns=\"" + Ns + "\"><gd name=\"adj\" fmla=\"val 1\" /><gd name=\"adj2\" fmla=\"val adj\" /></avLst>", "the guide 'adj2' references 'adj'", DisplayName = "adjust value sees built-ins only")]
    public void Generate_InvalidDefinition_ExitsWithTwoAndNamesTheProblem(string body, string message)
    {
        AssertInvalid(Shape("rect", body), message);
    }

    [TestMethod]
    public void Generate_TokenOutsideTheSimpleType_Fails()
    {
        AssertInvalid(Shape("roundedRect", SquarePath), "roundedRect: not a token of ST_ShapeType");
    }

    [TestMethod]
    public void Generate_DuplicateDefinitionOutsideTheErrata_Fails()
    {
        AssertInvalid(Shapes("<rect>" + SquarePath + "</rect><rect>" + SquarePath + "</rect>"), "rect: the definition appears twice");
    }

    [TestMethod]
    public void Generate_DefinitionWithANamespace_Fails()
    {
        AssertInvalid(Shapes("<a:rect xmlns:a=\"" + Ns + "\" />"), "a definition element must have no namespace");
    }

    [TestMethod]
    public void Generate_MalformedXmlOrADocumentTypeDeclaration_Fails()
    {
        AssertInvalid("<presetShapeDefinitons><rect></presetShapeDefinitons>", "not well-formed XML");
        AssertInvalid("<!DOCTYPE x [<!ENTITY e \"x\">]><presetShapeDefinitons />", "not well-formed XML");
    }

    [TestMethod]
    public void Generate_WithoutPartial_RequiresEveryToken()
    {
        using var folder = new Folder();

        CliOutput result = folder.Run(FixturePath("sample-shapes.xml"), FixturePath("sample-warps.xml"));

        Assert.AreEqual(2, result.ExitCode);
        StringAssert.Contains(result.Error, "no definition for 183 token(s) of ST_ShapeType: line, lineInv,");
        Assert.IsFalse(File.Exists(Path.Combine(folder.Root, GeometryGenerator.ShapeFileName)), "a failed run writes nothing.");
    }

    // ---- Errata of the attachment ----

    [TestMethod]
    public void Parse_ListedFourOperandFormula_ReadsTheFirstThreeOperands()
    {
        var used = new HashSet<(string Token, string Guide)>();
        GeometryDefinition definition = Single(Shape("circularArrow", "<gdLst xmlns=\"" + Ns + "\"><gd name=\"xH\" fmla=\"val 5\" /><gd name=\"dxB\" fmla=\"val 2\" /><gd name=\"xB\" fmla=\"+- xH 0 dxB 0\" /></gdLst>"), used);

        StringAssert.Contains(DefinitionText.Describe([definition]), "  gd xB = +- g:xH 0 g:dxB\n");
        Assert.Contains(("circularArrow", "xB"), used);
    }

    [TestMethod]
    public void Parse_ListedFourOperandFormulaWithANonZeroExtra_Fails()
    {
        AssertInvalid(Shape("circularArrow", "<gdLst xmlns=\"" + Ns + "\"><gd name=\"xH\" fmla=\"val 5\" /><gd name=\"dxB\" fmla=\"val 2\" /><gd name=\"xB\" fmla=\"+- xH 0 dxB 1\" /></gdLst>"), "the formula has 4");
    }

    [TestMethod]
    public void Parse_Cd3InCurvedLeftArrow_ReadsAsCd2()
    {
        var used = new HashSet<(string Token, string Guide)>();
        GeometryDefinition definition = Single(Shape("curvedLeftArrow", "<cxnLst xmlns=\"" + Ns + "\"><cxn ang=\"cd3\"><pos x=\"l\" y=\"vc\" /></cxn></cxnLst>"), used);

        Assert.AreEqual(new Operand(OperandKind.BuiltIn, Array.IndexOf(GeometryVocabulary.BuiltInGuides, "cd2")), definition.Sites[0].Angle);
        Assert.Contains(("curvedLeftArrow", "cd3"), used);
    }

    [TestMethod]
    public void Parse_IdenticalDuplicateOfUpDownArrow_IsDropped()
    {
        var used = new HashSet<(string Token, string Guide)>();
        List<GeometryDefinition> definitions = DefinitionParser.Parse(Stream(Shapes("<upDownArrow>" + SquarePath + "</upDownArrow><upDownArrow>" + SquarePath + "</upDownArrow>")), "test.xml", used);

        Assert.HasCount(1, definitions);
        Assert.Contains(("upDownArrow", "*"), used);
        AssertInvalid(Shapes("<upDownArrow>" + SquarePath + "</upDownArrow><upDownArrow />"), "upDownArrow: the definition appears twice");
    }

    [TestMethod]
    public void Parse_WiderBuiltInsOfTheAttachment_AreBuiltIn()
    {
        GeometryDefinition definition = Single(Shape("rtTriangle", "<rect l=\"wd12\" t=\"hd10\" r=\"wd32\" b=\"7cd8\" xmlns=\"" + Ns + "\" />"), []);

        Assert.IsTrue(definition.TextRect!.All(static o => o.Kind == OperandKind.BuiltIn));
    }

    [TestMethod]
    public void Generate_Sample_FillsUpArrowAndTextNoShapeFromTheSupplement()
    {
        using var folder = new Folder();

        Assert.AreEqual(0, folder.Run(FixturePath("sample-shapes.xml"), FixturePath("sample-warps.xml"), "--partial").ExitCode);

        StringAssert.Contains(folder.Read(GeometryGenerator.ShapeFileName), "// upArrow: not defined by the attachment; team-authored in tools/GeometryGen");
        StringAssert.Contains(folder.Read(GeometryGenerator.WarpFileName), "// textNoShape: not defined by the attachment; team-authored in tools/GeometryGen");
    }

    [TestMethod]
    public void Generate_AttachmentThatNoLongerNeedsAnErratum_Fails()
    {
        // The pinned attachment with an upArrow of its own: the supplement is no longer needed, which a full generation reports.
        string root = RepositoryRoot();
        string shapes = File.ReadAllText(Path.Combine(root, "eng", "ecma376", "part1-5th-2016", GeometryGenerator.ShapeInputName));
        int start = GeometryVocabulary.Supplement.IndexOf("<upArrow>", StringComparison.Ordinal);
        int end = GeometryVocabulary.Supplement.IndexOf("</upArrow>", StringComparison.Ordinal) + "</upArrow>".Length;
        shapes = shapes.Replace("</presetShapeDefinitons>", GeometryVocabulary.Supplement[start..end] + "</presetShapeDefinitons>", StringComparison.Ordinal);
        using var folder = new Folder();
        folder.Write(GeometryGenerator.ShapeInputName, shapes);

        CliOutput result = folder.Run(Path.Combine(folder.Root, GeometryGenerator.ShapeInputName), Path.Combine(root, "eng", "ecma376", "part1-5th-2016", GeometryGenerator.WarpInputName));

        Assert.AreEqual(2, result.ExitCode);
        StringAssert.Contains(result.Error, "the input no longer needs the errata upArrow supplement");
    }

    // ---- Byte format and member names ----

    [TestMethod]
    public void Codec_SampleDefinitions_ReadBackAsParsed()
    {
        GeometryDefinition?[] definitions = [.. DefinitionParser.Parse(FixturePath("sample-shapes.xml")), null, .. DefinitionParser.Parse(FixturePath("sample-warps.xml"))];

        (byte[] data, int[] starts, string[] names) = DefinitionCodec.Encode(definitions);

        CollectionAssert.AreEqual(names.Order(StringComparer.Ordinal).ToArray(), names, "the name pool is sorted ordinally");
        Assert.AreEqual(starts[3], starts[4], "a missing definition encodes as no bytes");
        for (int i = 0; i < definitions.Length; i++)
        {
            if (definitions[i] is GeometryDefinition definition)
            {
                GeometryDefinition back = DefinitionCodec.Decode(definition.Token, data.AsSpan(starts[i], starts[i + 1] - starts[i]), names);
                Assert.AreEqual(DefinitionText.Describe([definition]), DefinitionText.Describe([back]), definition.Token);
            }
        }
    }

    [TestMethod]
    public void Codec_TruncatedOrTrailingBytes_Throw()
    {
        GeometryDefinition?[] definitions = [.. DefinitionParser.Parse(FixturePath("sample-shapes.xml"))];
        (byte[] data, int[] starts, string[] names) = DefinitionCodec.Encode(definitions);
        byte[] roundRect = data[starts[1]..starts[2]];

        Assert.ThrowsExactly<InvalidDataException>(() => DefinitionCodec.Decode("roundRect", roundRect.AsSpan(0, roundRect.Length - 1), names));
        Assert.ThrowsExactly<InvalidDataException>(() => DefinitionCodec.Decode("roundRect", [.. roundRect, 0], names));
    }

    [TestMethod]
    public void Codec_Literals_RoundTripAtTheirLimits()
    {
        var definition = new GeometryDefinition("rect");
        foreach (long value in (long[])[0, 1, -1, 63, -64, 2147483647, -2147483647, GeometryVocabulary.MaxLiteralMagnitude, -GeometryVocabulary.MaxLiteralMagnitude])
        {
            definition.Guides.Add(new Formula("g", 16, [new Operand(OperandKind.Literal, value)]));
        }

        (byte[] data, _, string[] names) = DefinitionCodec.Encode([definition]);

        Assert.AreEqual(DefinitionText.Describe([definition]), DefinitionText.Describe([DefinitionCodec.Decode("rect", data, names)]));
    }

    [TestMethod]
    [DataRow("line", "Line")]
    [DataRow("lineInv", "LineInverse")]
    [DataRow("rtTriangle", "RightTriangle")]
    [DataRow("rect", "Rectangle")]
    [DataRow("roundRect", "RoundRectangle")]
    [DataRow("round1Rect", "Round1Rectangle")]
    [DataRow("round2DiagRect", "Round2DiagonalRectangle")]
    [DataRow("snip2SameRect", "Snip2SameRectangle")]
    [DataRow("diagStripe", "DiagonalStripe")]
    [DataRow("uturnArrow", "UTurnArrow")]
    [DataRow("wedgeRoundRectCallout", "WedgeRoundRectangleCallout")]
    [DataRow("flowChartMultidocument", "FlowChartMultidocument")]
    [DataRow("star10", "Star10")]
    [DataRow("chartPlus", "ChartPlus")]
    public void MemberName_OfShapeTokens_WritesOutTheAbbreviations(string token, string member)
    {
        Assert.AreEqual(member, TableSpec.For(DefinitionKind.Shape).MemberName(token));
    }

    [TestMethod]
    public void MemberName_OfTextWarpTokens_DropsTheTextPrefix()
    {
        var spec = TableSpec.For(DefinitionKind.TextWarp);

        Assert.AreEqual("NoShape", spec.MemberName("textNoShape"));
        Assert.AreEqual("DeflateInflateDeflate", spec.MemberName("textDeflateInflateDeflate"));
        Assert.ThrowsExactly<InvalidDataException>(() => spec.MemberName("archUp"));
    }

    [TestMethod]
    public void SimpleTypes_HaveTheCountsOfTheSchema()
    {
        Assert.HasCount(187, SimpleTypes.ShapeTypes);
        Assert.HasCount(41, SimpleTypes.TextShapeTypes);
        Assert.HasCount(187, SimpleTypes.ShapeTypes.Distinct(StringComparer.Ordinal));
        Assert.HasCount(41, SimpleTypes.TextShapeTypes.Distinct(StringComparer.Ordinal));
    }

    // ---- The repository ----

    [TestMethod]
    public void Repository_PinnedAttachmentsMatchTheManifest()
    {
        CliOutput result = Run("verify", "--root", RepositoryRoot());

        Assert.AreEqual(0, result.ExitCode, result.Error);
        StringAssert.Contains(result.Output, "ECMA-376-1:2016");
    }

    [TestMethod]
    public void Repository_CommittedTablesEqualARegeneration()
    {
        CliOutput result = Run("generate", "--check", "--root", RepositoryRoot());

        Assert.AreEqual(0, result.ExitCode, result.Error);
    }

    // ---- Helpers ----

    private const string SquarePath = "<pathLst xmlns=\"" + Ns + "\"><path><moveTo><pt x=\"l\" y=\"t\" /></moveTo><lnTo><pt x=\"r\" y=\"b\" /></lnTo><close /></path></pathLst>";

    private static string Shapes(string body)
    {
        return "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<presetShapeDefinitons>" + body + "</presetShapeDefinitons>\n";
    }

    private static string Shape(string token, string body)
    {
        return Shapes("<" + token + ">" + body + "</" + token + ">");
    }

    private static MemoryStream Stream(string xml)
    {
        return new MemoryStream(Encoding.UTF8.GetBytes(xml));
    }

    private static GeometryDefinition Single(string xml, HashSet<(string Token, string Guide)> used)
    {
        return DefinitionParser.Parse(Stream(xml), "test.xml", used).Single();
    }

    private static void AssertInvalid(string shapesXml, string message)
    {
        using var folder = new Folder();
        folder.Write("shapes.xml", shapesXml);

        CliOutput result = folder.Run(Path.Combine(folder.Root, "shapes.xml"), FixturePath("sample-warps.xml"), "--partial");

        Assert.AreEqual(2, result.ExitCode, result.Output);
        StringAssert.Contains(result.Error, message);
        Assert.IsFalse(File.Exists(Path.Combine(folder.Root, GeometryGenerator.ShapeFileName)), "a failed run writes nothing.");
    }

    private static void AssertGolden(string name, string actual, [CallerFilePath] string testFile = "")
    {
        // The golden files live in the source tree, so that updating them changes the repository, not the output folder.
        string source = Path.Combine(Path.GetDirectoryName(testFile)!, "Fixtures", "GeometryGen", "Golden", name + ".golden");
        string golden = Path.Combine(AppContext.BaseDirectory, "Fixtures", "GeometryGen", "Golden", name + ".golden");
        if (Environment.GetEnvironmentVariable("POWERSHARP_UPDATE_GOLDEN") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(source)!);
            File.WriteAllText(source, actual, new UTF8Encoding(false));
            golden = source;
        }

        Assert.IsTrue(File.Exists(golden), "Missing golden file " + golden);
        Assert.AreEqual(File.ReadAllText(golden, Encoding.UTF8).ReplaceLineEndings("\n"), actual, name);
    }

    private static string FixturePath(string name)
    {
        return Path.Combine(AppContext.BaseDirectory, "Fixtures", "GeometryGen", name);
    }

    private static string Sha256(string path)
    {
        return Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
    }

    private static string RepositoryRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("PowerSharp.slnx was not found above " + AppContext.BaseDirectory);
    }

    private static CliOutput Run(params string[] args)
    {
        using var output = new StringWriter { NewLine = "\n" };
        using var error = new StringWriter { NewLine = "\n" };
        int exitCode = GeometryGenerator.Run(args, output, error);
        return new CliOutput(exitCode, output.ToString(), error.ToString());
    }

    private sealed record CliOutput(int ExitCode, string Output, string Error);

    /// <summary>A temporary output folder.</summary>
    private sealed class Folder : IDisposable
    {
        public Folder()
        {
            Root = Path.Combine(Path.GetTempPath(), "powersharp-geometrygen-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
        }

        public string Root { get; }

        public CliOutput Run(params string[] args)
        {
            return GeometryGeneratorTests.Run([.. args, "--out", Root]);
        }

        public string Read(string name)
        {
            return File.ReadAllText(Path.Combine(Root, name), Encoding.UTF8);
        }

        public byte[] ReadBytes(string name)
        {
            return File.ReadAllBytes(Path.Combine(Root, name));
        }

        public void Write(string name, string content)
        {
            File.WriteAllText(Path.Combine(Root, name), content, new UTF8Encoding(false));
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (IOException)
            {
                // Best effort: a locked temp folder must not fail the test.
            }
        }
    }
}
