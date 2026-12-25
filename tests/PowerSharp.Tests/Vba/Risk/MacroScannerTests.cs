// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Vba;
using PowerSharp.Vba.Modules;
using PowerSharp.Vba.Risk;

namespace PowerSharp.Tests.Vba.Risk;

/// <summary>
/// Tests of the macro rule table and the scanner (T33.08.01, FR-VBA-160, FR-VBA-167, FR-VBA-169, FR-VBA-170, FR-VBA-203). The sources
/// are written out here line by line and the expected lines, offsets and texts are counted by hand from them. Custom rule tables stand in
/// for the capability rules of T33.08.02.
/// </summary>
[TestClass]
public sealed class MacroScannerTests
{
    private static MacroRule Rule(string id, params MacroPattern[] patterns)
    {
        return new MacroRule(id, MacroCategory.ShellAndProcess, MacroSeverity.Medium, "Title " + id, "Explanation of " + id, patterns);
    }

    private static MacroRuleTable Table(params MacroRule[] rules)
    {
        return new MacroRuleTable(1, rules);
    }

    private static MacroScanResult ScanWith(string source, MacroPattern pattern, VbaModuleKind kind = VbaModuleKind.Standard)
    {
        return MacroScanner.ScanSource("M", kind, source, Table(Rule("VBAR001", pattern)));
    }

    private static IReadOnlyList<MacroFinding> Find(string source, MacroPattern pattern)
    {
        return ScanWith(source, pattern).Findings;
    }

    private static string Lines(params string[] lines)
    {
        return string.Join("\r\n", lines);
    }

    private static void AssertNoFinding(string source, MacroPattern pattern)
    {
        IReadOnlyList<MacroFinding> findings = Find(source, pattern);
        Assert.IsEmpty(findings, "Unexpected finding in: " + source);
    }

    private static void AssertSingle(string source, MacroPattern pattern, int line, string matchedText)
    {
        IReadOnlyList<MacroFinding> findings = Find(source, pattern);
        Assert.HasCount(1, findings, "Expected one finding in: " + source);
        Assert.AreEqual(line, findings[0].Line);
        Assert.AreEqual(matchedText, findings[0].MatchedText);
    }

    // ---- findings carry what FR-VBA-160 lists

    [TestMethod]
    [Requirement("FR-VBA-160")]
    public void Finding_CarriesRuleCategorySeverityModuleLineTextAndExplanation()
    {
        var rule = new MacroRule(
            "VBAR042",
            MacroCategory.NetworkAndDownload,
            MacroSeverity.High,
            "Download",
            "Downloads a file.",
            [MacroPattern.Identifier("URLDownloadToFile")]);

        MacroScanResult result = MacroScanner.ScanSource("Loader", VbaModuleKind.Class, Lines("Option Explicit", "x = URLDownloadToFile(0, u, f, 0, 0)"), Table(rule));

        MacroFinding finding = Assert.ContainsSingle(result.Findings);
        Assert.AreEqual("VBAR042", finding.RuleId);
        Assert.AreEqual(MacroCategory.NetworkAndDownload, finding.Category);
        Assert.AreEqual(MacroSeverity.High, finding.Severity);
        Assert.AreEqual("Loader", finding.ModuleName);
        Assert.AreEqual(2, finding.Line);
        Assert.AreEqual("URLDownloadToFile", finding.MatchedText);
        Assert.AreEqual("Downloads a file.", finding.Explanation);
        Assert.IsNull(finding.Detail);
        Assert.AreEqual(1, result.ModulesScanned);
        Assert.IsFalse(result.IsTruncated);
    }

    [TestMethod]
    [Requirement("FR-VBA-160")]
    public void Scan_ProjectScansEveryModuleInProjectOrderWithAttributeLinesCounted()
    {
        var project = new VbaProject();
        VbaStandardModule standard = project.Modules.AddStandardModule("Module1");
        VbaClassModule widget = project.Modules.AddClassModule("Widget");
        standard.SourceCode = "Attribute VB_Name = \"Module1\"\r\nAttribute VB_Description = \"Shell\"\r\nSub Go()\r\n    Shell \"calc\"\r\nEnd Sub\r\n";
        widget.SourceCode = "Attribute VB_Name = \"Widget\"\nShell \"x\"\n";
        MacroRuleTable table = Table(Rule("VBAR001", MacroPattern.Identifier("Shell")));

        MacroScanResult result = MacroScanner.Scan(project, table);

        Assert.AreEqual(2, result.ModulesScanned);
        Assert.AreEqual(1, result.RuleTableVersion);
        Assert.AreEqual(
            "Module1:4:Shell|Widget:2:Shell",
            string.Join('|', result.Findings.Select(f => f.ModuleName + ":" + f.Line + ":" + f.MatchedText)));
    }

    [TestMethod]
    public void Scan_ProjectWithDefaultTableRunsAndRecordsTheTableVersion()
    {
        var project = new VbaProject();
        project.Modules.AddStandardModule("Module1");

        MacroScanResult result = MacroScanner.Scan(project);

        Assert.AreEqual(MacroRuleTable.Default.Version, result.RuleTableVersion);
        Assert.AreEqual(1, result.ModulesScanned);
    }

    [TestMethod]
    public void Scan_RejectsNullArguments()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => MacroScanner.Scan(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => MacroScanner.ScanSource(null!, VbaModuleKind.Standard, string.Empty, Table()));
        Assert.ThrowsExactly<ArgumentNullException>(() => MacroScanner.ScanSource("M", VbaModuleKind.Standard, null!, Table()));
        Assert.ThrowsExactly<ArgumentNullException>(() => MacroScanner.ScanSource("M", VbaModuleKind.Standard, string.Empty, null!));
    }

    [TestMethod]
    public void Scan_EmptyAndBlankSourcesHaveNoFindings()
    {
        var pattern = MacroPattern.Identifier("Shell");

        Assert.IsEmpty(Find(string.Empty, pattern));
        Assert.IsEmpty(Find("\r\n\r\n   \t\r\n", pattern));
        Assert.AreEqual(1, ScanWith(string.Empty, pattern).ModulesScanned);
    }

    // ---- comments and strings (FR-VBA-167)

    [TestMethod]
    [Requirement("FR-VBA-167")]
    public void Comments_AreIgnored()
    {
        var pattern = MacroPattern.Identifier("Shell");

        AssertNoFinding("' Shell \"x\"", pattern);
        AssertNoFinding("    ' Shell \"x\"", pattern);
        AssertNoFinding("Rem Shell \"x\"", pattern);
        AssertNoFinding("   rEm shell \"x\"", pattern);
        AssertNoFinding("x = 1 ' Shell", pattern);
        AssertNoFinding("x = 1: Rem Shell \"x\"", pattern);
        AssertNoFinding("If a Then Rem Shell \"x\"", pattern);
        AssertNoFinding("Else Rem Shell \"x\"", pattern);
        AssertNoFinding("x = 1 ' it's \"Shell", pattern);
    }

    [TestMethod]
    [Requirement("FR-VBA-167")]
    public void Comments_DoNotHideCodeAroundThem()
    {
        var pattern = MacroPattern.Identifier("Shell");

        AssertSingle("Shell \"x\" ' run it", pattern, 1, "Shell");
        AssertSingle("s = \"it's\": Shell \"x\"", pattern, 1, "Shell");
        AssertSingle("Remark = Shell(\"x\")", pattern, 1, "Shell");
        AssertSingle("Foo a:=Shell(\"x\")", pattern, 1, "Shell");
        AssertSingle(Lines("Rem first", "Shell \"x\""), pattern, 2, "Shell");
        AssertSingle("s = \"a \"\"quoted\"\" ' b\": Shell \"x\"", pattern, 1, "Shell");
    }

    [TestMethod]
    [Requirement("FR-VBA-167")]
    public void RemInsideAStatementIsNotAComment()
    {
        // "Rem" is a comment only where a statement starts; as an argument or a name it is code.
        var pattern = MacroPattern.Identifier("Shell");

        AssertSingle("x = Rem + Shell(\"a\")", pattern, 1, "Shell");
        AssertSingle("Foo Rem, Shell(\"a\")", pattern, 1, "Shell");
    }

    [TestMethod]
    [Requirement("FR-VBA-167")]
    public void StringContents_AreData()
    {
        var pattern = MacroPattern.Identifier("Shell");

        AssertNoFinding("MsgBox \"Shell\"", pattern);
        AssertNoFinding("x = \"a \"\"Shell\"\" b\"", pattern);
        AssertNoFinding("x = \"Shell", pattern);
        AssertSingle("x = \"a\"\"\": Shell \"z\"", pattern, 1, "Shell");
        AssertSingle("x = \"unterminated: ' not a comment\" & Shell(\"a\")", pattern, 1, "Shell");
    }

    [TestMethod]
    [Requirement("FR-VBA-167")]
    public void LineContinuation_JoinsStatementsAndReportsTheLineOfTheMatchStart()
    {
        var openForOutput = MacroPattern.Sequence("Open ... For Output|Append");

        AssertSingle(Lines("Open f _", "    For Output As #1"), openForOutput, 1, "Open f      For Output");
        AssertSingle(Lines("x = 1", "Open f _", "  For _", "  Append As #2"), openForOutput, 2, "Open f    For    Append");
        AssertSingle(Lines("Foo(1, _", "    Shell(\"a\"))"), MacroPattern.Identifier("Shell"), 2, "Shell");
        AssertSingle(Lines("Open f _"), MacroPattern.Identifier("Open"), 1, "Open");
    }

    [TestMethod]
    [Requirement("FR-VBA-167")]
    public void LineContinuation_NeedsASpaceBeforeTheUnderscoreAndNoComment()
    {
        var openForOutput = MacroPattern.Sequence("Open ... For Output|Append");

        AssertNoFinding(Lines("Open f_", "For Output"), openForOutput);
        AssertNoFinding(Lines("Open f ' note _", "For Output"), openForOutput);
        AssertNoFinding(Lines("Open f", "For Output"), openForOutput);
    }

    [TestMethod]
    public void LineContinuation_RemOnAContinuedLineIsCode()
    {
        // The continued line does not start a statement, so "Rem" there is an ordinary word.
        var pattern = MacroPattern.Identifier("Shell");

        AssertSingle(Lines("x = _", "Rem + Shell(\"a\")"), pattern, 2, "Shell");
    }

    [TestMethod]
    public void LineEndings_LfCrAndCrLfAreLineBreaks()
    {
        IReadOnlyList<MacroFinding> findings = Find("a\nShell 1\r\nb\rShell 2", MacroPattern.Identifier("Shell"));

        Assert.AreEqual("2,4", string.Join(',', findings.Select(f => f.Line)));
    }

    [TestMethod]
    public void OneRuleReportsOncePerStatement()
    {
        AssertSingle("Shell \"a\": Shell \"b\"", MacroPattern.Identifier("Shell"), 1, "Shell");
        Assert.AreEqual(2, Find(Lines("Shell \"a\"", "Shell \"b\""), MacroPattern.Identifier("Shell")).Count);
    }

    [TestMethod]
    public void RuleWithSeveralPatternsReportsTheEarliestMatch()
    {
        MacroRule rule = Rule("VBAR001", MacroPattern.Identifier("Beta"), MacroPattern.Identifier("Alpha"));

        MacroScanResult result = MacroScanner.ScanSource("M", VbaModuleKind.Standard, "x = Alpha + Beta", Table(rule));

        Assert.AreEqual("Alpha", Assert.ContainsSingle(result.Findings).MatchedText);
    }

    // ---- determinism and ordering (FR-VBA-203)

    [TestMethod]
    [Requirement("FR-VBA-203")]
    public void Scan_SameSourceAndTableGiveTheSameFindings()
    {
        string source = Lines("Sub A()", "  Shell \"x\"", "  y = Beta", "End Sub", "Open f For Output");
        MacroRuleTable table = Table(
            Rule("VBAR001", MacroPattern.Identifier("Shell")),
            Rule("VBAR002", MacroPattern.Identifier("Beta")),
            Rule("VBAR003", MacroPattern.Sequence("Open ... For Output")));

        string first = Describe(MacroScanner.ScanSource("M", VbaModuleKind.Standard, source, table));
        string second = Describe(MacroScanner.ScanSource("M", VbaModuleKind.Standard, source, table));

        Assert.AreEqual("VBAR001@2:Shell|VBAR002@3:Beta|VBAR003@5:Open f For Output", first);
        Assert.AreEqual(first, second);
    }

    [TestMethod]
    [Requirement("FR-VBA-203")]
    public void Scan_OrderDoesNotDependOnTheOrderTheRulesWereDefinedIn()
    {
        MacroRule one = Rule("VBAR001", MacroPattern.Identifier("Alpha"));
        MacroRule two = Rule("VBAR002", MacroPattern.Identifier("Alpha"));
        MacroRule three = Rule("VBAR003", MacroPattern.Identifier("Alpha"));

        MacroScanResult forward = MacroScanner.ScanSource("M", VbaModuleKind.Standard, "Alpha", Table(one, two, three));
        MacroScanResult backward = MacroScanner.ScanSource("M", VbaModuleKind.Standard, "Alpha", Table(three, two, one));

        Assert.AreEqual("VBAR001@1:Alpha|VBAR002@1:Alpha|VBAR003@1:Alpha", Describe(forward));
        Assert.AreEqual(Describe(forward), Describe(backward));
    }

    [TestMethod]
    [Requirement("FR-VBA-203")]
    public void Scan_FindingsOfAStatementComeInOrderOfPositionThenRule()
    {
        MacroRuleTable table = Table(
            Rule("VBAR001", MacroPattern.Identifier("Beta")),
            Rule("VBAR002", MacroPattern.Identifier("Alpha")));

        MacroScanResult sameLine = MacroScanner.ScanSource("M", VbaModuleKind.Standard, "Alpha Beta", table);
        MacroScanResult otherLines = MacroScanner.ScanSource("M", VbaModuleKind.Standard, Lines("Beta", "Alpha"), table);
        MacroScanResult continued = MacroScanner.ScanSource("M", VbaModuleKind.Standard, Lines("Alpha _", "Beta"), table);

        Assert.AreEqual("VBAR002@1:Alpha|VBAR001@1:Beta", Describe(sameLine));
        Assert.AreEqual("VBAR001@1:Beta|VBAR002@2:Alpha", Describe(otherLines));
        Assert.AreEqual("VBAR002@1:Alpha|VBAR001@2:Beta", Describe(continued));
    }

    [TestMethod]
    [Requirement("FR-VBA-203")]
    public void Scan_FindingsOfAContinuedStatementAreOrderedByPositionNotByRule()
    {
        // The rule that comes first in the table matches later in the statement.
        MacroRuleTable table = Table(
            Rule("VBAR001", MacroPattern.Identifier("Alpha")),
            Rule("VBAR002", MacroPattern.Identifier("Beta")));

        MacroScanResult result = MacroScanner.ScanSource("M", VbaModuleKind.Standard, Lines("x = Foo(Beta, _", "    Alpha)"), table);

        Assert.AreEqual("VBAR002@1:Beta|VBAR001@2:Alpha", Describe(result));
    }

    private static string Describe(MacroScanResult result)
    {
        return string.Join('|', result.Findings.Select(f => f.RuleId + "@" + f.Line + ":" + f.MatchedText));
    }

    // ---- the rule table and its versions (FR-VBA-169)

    [TestMethod]
    [Requirement("FR-VBA-169")]
    public void RuleTable_RecordsItsVersionInEveryResult()
    {
        var versionOne = new MacroRuleTable(1, [Rule("VBAR001", MacroPattern.Identifier("Shell"))]);
        var versionSeven = new MacroRuleTable(7, [Rule("VBAR001", MacroPattern.Identifier("Shell"))]);

        Assert.AreEqual(1, versionOne.Version);
        Assert.AreEqual(7, versionSeven.Version);
        Assert.AreEqual(1, MacroScanner.ScanSource("M", VbaModuleKind.Standard, "Shell 1", versionOne).RuleTableVersion);
        Assert.AreEqual(7, MacroScanner.ScanSource("M", VbaModuleKind.Standard, "Shell 1", versionSeven).RuleTableVersion);
        Assert.IsGreaterThanOrEqualTo(1, MacroRuleTable.Default.Version);
    }

    [TestMethod]
    [Requirement("FR-VBA-169")]
    public void RuleTable_RejectsAVersionBelowOne()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MacroRuleTable(0, []));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MacroRuleTable(-3, []));
        Assert.ThrowsExactly<ArgumentNullException>(() => new MacroRuleTable(1, null!));
    }

    [TestMethod]
    [Requirement("FR-VBA-169")]
    public void RuleTable_OrdersRulesByIdentifierNumberAndFindsThemById()
    {
        MacroRule ten = Rule("VBAR010", MacroPattern.Identifier("A"));
        MacroRule thousand = Rule("VBAR1000", MacroPattern.Identifier("B"));
        MacroRule two = Rule("VBAR002", MacroPattern.Identifier("C"));

        MacroRuleTable table = Table(thousand, ten, two);

        Assert.AreEqual("VBAR002,VBAR010,VBAR1000", string.Join(',', table.Rules.Select(r => r.Id)));
        Assert.AreSame(ten, table.Find("VBAR010"));
        Assert.IsNull(table.Find("VBAR011"));
        Assert.IsNull(table.Find("vbar010"));
        Assert.ThrowsExactly<ArgumentNullException>(() => table.Find(null!));
    }

    [TestMethod]
    [Requirement("FR-VBA-169")]
    public void RuleTable_RejectsADuplicateIdentifier()
    {
        Assert.ThrowsExactly<ArgumentException>(
            () => Table(Rule("VBAR001", MacroPattern.Identifier("A")), Rule("VBAR001", MacroPattern.Identifier("B"))));
    }

    [TestMethod]
    [Requirement("FR-VBA-169")]
    public void Rule_RejectsIdentifiersThatAreNotVbarAndAtLeastThreeDigits()
    {
        MacroPattern[] patterns = [MacroPattern.Identifier("A")];

        foreach (string id in new[] { "VBAR1", "VBAR12", "XYZ001", "vbar001", "VBAR0A1", "VBAR000", "VBAR", string.Empty, "VBAR1234567890" })
        {
            Assert.ThrowsExactly<ArgumentException>(
                () => new MacroRule(id, MacroCategory.AutoExec, MacroSeverity.Low, "t", "e", patterns),
                "Identifier " + id);
        }

        Assert.ThrowsExactly<ArgumentNullException>(() => new MacroRule(null!, MacroCategory.AutoExec, MacroSeverity.Low, "t", "e", patterns));
        Assert.AreEqual("VBAR999", new MacroRule("VBAR999", MacroCategory.AutoExec, MacroSeverity.Low, "t", "e", patterns).Id);
    }

    [TestMethod]
    [Requirement("FR-VBA-169")]
    public void Rule_RejectsMissingTextsPatternsAndUndefinedValues()
    {
        MacroPattern[] patterns = [MacroPattern.Identifier("A")];

        Assert.ThrowsExactly<ArgumentException>(() => new MacroRule("VBAR001", MacroCategory.AutoExec, MacroSeverity.Low, " ", "e", patterns));
        Assert.ThrowsExactly<ArgumentException>(() => new MacroRule("VBAR001", MacroCategory.AutoExec, MacroSeverity.Low, "t", string.Empty, patterns));
        Assert.ThrowsExactly<ArgumentException>(() => new MacroRule("VBAR001", MacroCategory.AutoExec, MacroSeverity.Low, "t", "e", []));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MacroRule("VBAR001", (MacroCategory)99, MacroSeverity.Low, "t", "e", patterns));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MacroRule("VBAR001", MacroCategory.AutoExec, (MacroSeverity)99, "t", "e", patterns));
    }

    [TestMethod]
    public void Severity_IsOrderedFromInfoToHigh()
    {
        Assert.AreEqual(0, (int)MacroSeverity.Info);
        Assert.AreEqual(1, (int)MacroSeverity.Low);
        Assert.AreEqual(2, (int)MacroSeverity.Medium);
        Assert.AreEqual(3, (int)MacroSeverity.High);
    }

    [TestMethod]
    public void Rule_AppliesOnlyToItsModuleKinds()
    {
        var rule = new MacroRule(
            "VBAR001",
            MacroCategory.AutoExec,
            MacroSeverity.Medium,
            "Event handler",
            "Runs on an event.",
            [MacroPattern.Procedure("*_Activate")],
            [VbaModuleKind.Document, VbaModuleKind.Class]);
        const string Source = "Private Sub Presentation_Activate()";

        Assert.HasCount(1, MacroScanner.ScanSource("M", VbaModuleKind.Document, Source, Table(rule)).Findings);
        Assert.HasCount(1, MacroScanner.ScanSource("M", VbaModuleKind.Class, Source, Table(rule)).Findings);
        Assert.IsEmpty(MacroScanner.ScanSource("M", VbaModuleKind.Standard, Source, Table(rule)).Findings);
        Assert.IsEmpty(MacroScanner.ScanSource("M", VbaModuleKind.Designer, Source, Table(rule)).Findings);
        Assert.AreEqual(2, rule.ModuleKinds.Count);
        Assert.IsEmpty(Rule("VBAR002", MacroPattern.Identifier("A")).ModuleKinds);
    }

    // ---- identifier patterns

    [TestMethod]
    public void Identifier_MatchesWholeWordsWithoutRegardToCase()
    {
        var pattern = MacroPattern.Identifier("Shell");

        AssertSingle("Shell \"calc\"", pattern, 1, "Shell");
        AssertSingle("x = SHELL(\"calc\")", pattern, 1, "SHELL");
        AssertSingle("x = shell$(\"calc\")", pattern, 1, "shell");
        AssertSingle("x = VBA.Interaction.Shell(\"calc\")", pattern, 1, "Shell");
        AssertNoFinding("ShellExecute 0", pattern);
        AssertNoFinding("MyShell = 1", pattern);
        AssertNoFinding("x = Shell_1", pattern);
        AssertNoFinding("x = Shell2", pattern);
        AssertNoFinding("x = _Shell", pattern);
    }

    [TestMethod]
    public void Identifier_MemberPatternNeedsTheDot()
    {
        var pattern = MacroPattern.Identifier(".Run");

        AssertSingle("Set r = wsh.Run(\"calc\", 0)", pattern, 1, ".Run");
        AssertSingle(Lines("With wsh", "    .Run \"calc\"", "End With"), pattern, 2, ".Run");
        AssertNoFinding("Run \"calc\"", pattern);
        AssertNoFinding("wsh.RunAll", pattern);
        AssertNoFinding("wsh.Runner", pattern);
        AssertNoFinding("x = \"wsh.Run\"", pattern);
    }

    [TestMethod]
    public void Identifier_DottedPathMatches()
    {
        var pattern = MacroPattern.Identifier("Application.Run");

        AssertSingle("Application.Run name", pattern, 1, "Application.Run");
        AssertSingle("app.Application.Run name", pattern, 1, "Application.Run");
        AssertNoFinding("MyApplication.Run name", pattern);
        AssertNoFinding("Application.Running = 1", pattern);
    }

    [TestMethod]
    public void Identifier_ComputedArgumentMatchesOnlyWhenTheFirstArgumentIsNotAPlainLiteral()
    {
        var pattern = MacroPattern.Identifier("Application.Run", argumentMustBeComputed: true);

        AssertSingle("Application.Run procName", pattern, 1, "Application.Run");
        AssertSingle("Application.Run (procName)", pattern, 1, "Application.Run");
        AssertSingle("Application.Run \"Mod.\" & name", pattern, 1, "Application.Run");
        AssertSingle("Application.Run(\"Mod.\" & name, 1)", pattern, 1, "Application.Run");
        AssertNoFinding("Application.Run \"Mod.Proc\"", pattern);
        AssertNoFinding("Application.Run \"Mod.Proc\", 1", pattern);
        AssertNoFinding("Application.Run(\"Mod.Proc\")", pattern);
        AssertNoFinding("Application.Run ( \"Mod.Proc\" )", pattern);
        AssertNoFinding("Application.Run", pattern);
        AssertNoFinding("Application.Run()", pattern);
    }

    // ---- ProgID patterns

    [TestMethod]
    public void ProgId_MatchesTheFirstArgumentOfCreateObjectAndGetObject()
    {
        var pattern = MacroPattern.ProgId("WScript.Shell", "MSXML2.*");

        AssertSingle("Set o = CreateObject(\"WScript.Shell\")", pattern, 1, "CreateObject(\"WScript.Shell\"");
        AssertSingle("Set o = createobject(\"WSCRIPT.SHELL\")", pattern, 1, "createobject(\"WSCRIPT.SHELL\"");
        AssertSingle("Set o = CreateObject ( \"wscript.shell\" )", pattern, 1, "CreateObject ( \"wscript.shell\"");
        AssertSingle("Set o = GetObject(\"WScript.Shell\")", pattern, 1, "GetObject(\"WScript.Shell\"");
        AssertSingle("Set o = CreateObject(\"MSXML2.XMLHTTP.6.0\")", pattern, 1, "CreateObject(\"MSXML2.XMLHTTP.6.0\"");
        AssertNoFinding("Set o = CreateObject(\"WScript.Shell2\")", pattern);
        AssertNoFinding("Set o = CreateObject(\"Scripting.Dictionary\")", pattern);
        AssertNoFinding("x = \"WScript.Shell\"", pattern);
        AssertNoFinding("MsgBox(\"WScript.Shell\")", pattern);
        AssertNoFinding("Set o = MyCreateObject(\"WScript.Shell\")", pattern);
        AssertNoFinding("Set o = CreateObject(name & \"WScript.Shell\")", pattern);
        AssertNoFinding("' Set o = CreateObject(\"WScript.Shell\")", pattern);
    }

    // ---- sequence patterns

    [TestMethod]
    public void Sequence_MatchesWordsInOrderWithGaps()
    {
        var pattern = MacroPattern.Sequence("Open ... For Output|Append");

        AssertSingle("Open \"a.txt\" For Output As #1", pattern, 1, "Open \"a.txt\" For Output");
        AssertSingle("open f for append as #2", pattern, 1, "open f for append");
        AssertNoFinding("Open f For Input As #1", pattern);
        AssertNoFinding("Open f For Outputs As #1", pattern);
        AssertNoFinding("Open \"For Output\" For Input As #1", pattern);
        AssertNoFinding("For Output Open", pattern);
        AssertNoFinding("x = 1: For i = 1 To 3: Output i: Next", pattern);
    }

    [TestMethod]
    public void Sequence_WordsWithoutGapMustFollowEachOther()
    {
        var pattern = MacroPattern.Sequence("On Error Resume");

        AssertSingle("On Error Resume Next", pattern, 1, "On Error Resume");
        AssertSingle("On   Error\tResume Next", pattern, 1, "On   Error\tResume");
        AssertNoFinding("On Error GoTo 0", pattern);
        AssertNoFinding("On Local Error Resume", pattern);
        AssertSingle("On Error GoTo 0: On Error Resume Next", pattern, 1, "On Error Resume");
    }

    // ---- count patterns

    [TestMethod]
    public void Count_NeedsTheThresholdOfCallsOnOneStatement()
    {
        var three = MacroPattern.Count(3, "Chr", "ChrW");
        var four = MacroPattern.Count(4, "Chr", "ChrW");
        const string Source = "x = Chr(65) & Chr(66) & ChrW(67)";

        AssertSingle(Source, three, 1, "Chr(65) & Chr(66) & ChrW");
        AssertNoFinding(Source, four);
        AssertSingle("x = Chr$(65) & chr (66) & CHRW(67)", three, 1, "Chr$(65) & chr (66) & CHRW");
        AssertNoFinding("x = Chr(65) & Chr(66)", three);
        AssertNoFinding("x = Chr(65) & Chr(66) & Chr", three);
        AssertNoFinding("x = Chr(65) & MyChr(66) & Character(67)", three);
        AssertNoFinding("x = \"Chr(1) Chr(2) Chr(3)\"", three);
        AssertNoFinding("x = Chr(65) & Chr(66) ' Chr(67)", three);
        AssertNoFinding(Lines("x = Chr(65) & Chr(66)", "y = Chr(67)"), three);
    }

    [TestMethod]
    public void Count_CallsOnContinuedLinesCountTogether()
    {
        var three = MacroPattern.Count(3, "Chr");

        AssertSingle(Lines("x = Chr(1) & _", "    Chr(2) & _", "    Chr(3)"), three, 1, "Chr(1) &      Chr(2) &      Chr");
    }

    // ---- base64 literals

    [TestMethod]
    public void Base64Literal_MatchesLongBase64TextOnly()
    {
        var pattern = MacroPattern.Base64Literal(16);

        AssertSingle("s = \"SGVsbG8gV29ybGQhIQ==\"", pattern, 1, "\"SGVsbG8gV29ybGQhIQ==\"");
        AssertSingle("s = \"QWxhZGRpbjpvcGVuIHNlc2FtZQ\"", pattern, 1, "\"QWxhZGRpbjpvcGVuIHNlc2FtZQ\"");
        AssertSingle("s = \"ab/cD+9xYz0AbCdEf\"", pattern, 1, "\"ab/cD+9xYz0AbCdEf\"");
        AssertNoFinding("s = \"SGVsbG8gV29ybGQhIQ=\" & \"x\"", MacroPattern.Base64Literal(32));
        AssertNoFinding("s = \"SGVsbG8gV29ybGQh\"", MacroPattern.Base64Literal(17));
        AssertNoFinding("s = \"ThisIsAVeryLongIdentifierName\"", pattern);
        AssertNoFinding("s = \"0123456789abcdef0123456789abcdef\"", pattern);
        AssertNoFinding("s = \"0123456789ABCDEF0123456789ABCDEF\"", pattern);
        AssertNoFinding("s = \"Hello World, this is plain text 123\"", pattern);
        AssertNoFinding("s = \"SGVsbG8gV29ybGQhIQ===\"", pattern);
        AssertNoFinding("s = \"SGVsbG8gV29y=bGQhIQ\"", pattern);
        AssertNoFinding("s = \"SGVsbG8gV29ybGQhIQ==", pattern);
        AssertNoFinding("' s = \"SGVsbG8gV29ybGQhIQ==\"", pattern);
    }

    // ---- procedure definitions

    [TestMethod]
    public void Procedure_MatchesDefinitionsByNameAndWildcard()
    {
        var pattern = MacroPattern.Procedure("Auto_Open", "*_Activate", "App_*");

        AssertSingle("Sub Auto_Open()", pattern, 1, "Sub Auto_Open");
        AssertSingle("    Public Sub AUTO_OPEN()", pattern, 1, "Public Sub AUTO_OPEN");
        AssertSingle("Private Function auto_open() As Boolean", pattern, 1, "Private Function auto_open");
        AssertSingle("Static Sub Auto_Open", pattern, 1, "Static Sub Auto_Open");
        AssertSingle("Private Sub Presentation_Activate()", pattern, 1, "Private Sub Presentation_Activate");
        AssertSingle("Sub App_WindowActivate(ByVal Wn As Window)", pattern, 1, "Sub App_WindowActivate");
        AssertNoFinding("Call Auto_Open", pattern);
        AssertNoFinding("End Sub", pattern);
        AssertNoFinding("Sub Auto_OpenX()", pattern);
        AssertNoFinding("Sub MyAuto_Open()", pattern);
        AssertNoFinding("Dim Auto_Open As Long", pattern);
        AssertNoFinding("Declare Function Auto_Open Lib \"x\" () As Long", pattern);
        AssertNoFinding("Sub _Activate()", pattern);
        AssertNoFinding("Sub Activate()", pattern);
        AssertNoFinding("Sub App_()", pattern);
        AssertNoFinding("Sub Apple_Open()", pattern);
        AssertNoFinding("' Sub Auto_Open()", pattern);
        AssertNoFinding("x = \"Sub Auto_Open()\"", pattern);
        AssertNoFinding("Exit Sub", pattern);
    }

    // ---- declare statements

    [TestMethod]
    public void Declare_ReportsLibraryAndExportedFunction()
    {
        var any = MacroPattern.Declare();

        MacroFinding download = Assert.ContainsSingle(Find(
            "Private Declare PtrSafe Function URLDownloadToFileA Lib \"urlmon\" Alias \"URLDownloadToFileA\" (ByVal a As Long) As Long",
            any));
        Assert.AreEqual("Private Declare PtrSafe Function URLDownloadToFileA Lib \"urlmon\" Alias \"URLDownloadToFileA\"", download.MatchedText);
        Assert.AreEqual("urlmon!URLDownloadToFileA", download.Detail);

        MacroFinding aliased = Assert.ContainsSingle(Find(
            "Declare Function Dl Lib \"C:\\Windows\\System32\\URLMON.DLL\" Alias \"URLDownloadToFileW\" (ByVal a As Long) As Long",
            any));
        Assert.AreEqual("URLMON!URLDownloadToFileW", aliased.Detail);

        MacroFinding unaliased = Assert.ContainsSingle(Find("Public Declare Sub Sleep Lib \"kernel32\" (ByVal ms As Long)", any));
        Assert.AreEqual("Public Declare Sub Sleep Lib \"kernel32\"", unaliased.MatchedText);
        Assert.AreEqual("kernel32!Sleep", unaliased.Detail);

        MacroFinding noLibrary = Assert.ContainsSingle(Find("Declare Function Foo", any));
        Assert.AreEqual("?!Foo", noLibrary.Detail);
    }

    [TestMethod]
    public void Declare_LibraryFilterComparesWithoutDirectoryAndExtension()
    {
        var network = MacroPattern.Declare("urlmon", "wininet", "ws2_32");

        AssertSingle("Declare Function F Lib \"urlmon\" () As Long", network, 1, "Declare Function F Lib \"urlmon\"");
        AssertSingle("Declare Function F Lib \"C:\\Windows\\System32\\WinInet.dll\" () As Long", network, 1, "Declare Function F Lib \"C:\\Windows\\System32\\WinInet.dll\"");
        AssertSingle("Declare PtrSafe Function F Lib \"ws2_32.dll\" () As Long", network, 1, "Declare PtrSafe Function F Lib \"ws2_32.dll\"");
        AssertNoFinding("Declare Function F Lib \"kernel32\" () As Long", network);
        AssertNoFinding("Declare Function F Lib \"urlmon2\" () As Long", network);
        AssertNoFinding("Declare Function F", network);
    }

    [TestMethod]
    public void Declare_OnlyDeclarationsMatch()
    {
        var any = MacroPattern.Declare();

        AssertNoFinding("Declared = 1", any);
        AssertNoFinding("Dim Declare As Long", any);
        AssertNoFinding("Function Declare()", any);
        AssertNoFinding("' Declare Function F Lib \"x\" ()", any);
        AssertNoFinding("x = \"Declare Function F Lib 'x'\"", any);
        AssertNoFinding("Declare Property P", any);
    }

    // ---- text length, truncation, limits, cancellation, non-execution

    [TestMethod]
    public void MatchedText_IsCutAtTheMaximumLength()
    {
        string source = "x = " + string.Join(" & ", Enumerable.Repeat("Chr(1)", 100));

        IReadOnlyList<MacroFinding> findings = Find(source, MacroPattern.Count(50, "Chr"));

        MacroFinding finding = Assert.ContainsSingle(findings);
        Assert.AreEqual(MacroScanner.MaxMatchedTextLength, finding.MatchedText.Length);
        Assert.IsTrue(source.Substring(4).StartsWith(finding.MatchedText, StringComparison.Ordinal));
    }

    [TestMethod]
    public void Scan_StopsAtTheMaximumNumberOfFindingsAndSaysSo()
    {
        var pattern = MacroPattern.Identifier("Shell");
        string exact = RepeatLine("Shell \"x\"", MacroScanner.MaxFindings);
        string more = RepeatLine("Shell \"x\"", MacroScanner.MaxFindings + 1);

        MacroScanResult atLimit = ScanWith(exact, pattern);
        MacroScanResult overLimit = ScanWith(more, pattern);

        Assert.AreEqual(10_000, MacroScanner.MaxFindings);
        Assert.HasCount(MacroScanner.MaxFindings, atLimit.Findings);
        Assert.IsFalse(atLimit.IsTruncated);
        Assert.HasCount(MacroScanner.MaxFindings, overLimit.Findings);
        Assert.IsTrue(overLimit.IsTruncated);
        Assert.AreEqual(MacroScanner.MaxFindings, overLimit.Findings[^1].Line);
    }

    [TestMethod]
    public void Scan_TruncationStopsLaterModules()
    {
        var project = new VbaProject();
        VbaStandardModule first = project.Modules.AddStandardModule("First");
        VbaStandardModule second = project.Modules.AddStandardModule("Second");
        first.SourceCode = RepeatLine("Shell \"x\"", MacroScanner.MaxFindings + 1);
        second.SourceCode = "Shell \"y\"";

        MacroScanResult result = MacroScanner.Scan(project, Table(Rule("VBAR001", MacroPattern.Identifier("Shell"))));

        Assert.IsTrue(result.IsTruncated);
        Assert.AreEqual(1, result.ModulesScanned);
        Assert.IsTrue(result.Findings.All(f => f.ModuleName == "First"));
    }

    [TestMethod]
    [Requirement("FR-VBA-170")]
    public void Scan_RejectsASourceBeyondTheModuleSourceLimit()
    {
        string source = new(' ', (int)VbaLimits.MaxModuleSourceBytes + 1);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => MacroScanner.ScanSource("Big", VbaModuleKind.Standard, source, Table(Rule("VBAR001", MacroPattern.Identifier("Shell")))));

        Assert.AreEqual(VbaLimits.ModuleSourceBytesName, exception.LimitId.Name);
        Assert.AreEqual(VbaLimits.MaxModuleSourceBytes, exception.ConfiguredValue);
        Assert.AreEqual((long)source.Length, exception.ObservedValue);
    }

    [TestMethod]
    [Requirement("FR-VBA-170")]
    public void Scan_AcceptsASourceAtTheModuleSourceLimit()
    {
        string source = new(' ', (int)VbaLimits.MaxModuleSourceBytes);

        MacroScanResult result = MacroScanner.ScanSource("Big", VbaModuleKind.Standard, source, Table(Rule("VBAR001", MacroPattern.Identifier("Shell"))));

        Assert.IsEmpty(result.Findings);
    }

    [TestMethod]
    public void Scan_HonoursCancellation()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var project = new VbaProject();
        project.Modules.AddStandardModule("Module1");
        MacroRuleTable table = Table(Rule("VBAR001", MacroPattern.Identifier("Shell")));
        string manyLines = RepeatLine("x = 1", 2048);

        Assert.ThrowsExactly<OperationCanceledException>(() => MacroScanner.Scan(project, table, cancelled.Token));
        Assert.ThrowsExactly<OperationCanceledException>(
            () => MacroScanner.ScanSource("M", VbaModuleKind.Standard, manyLines, table, cancelled.Token));
        Assert.IsEmpty(MacroScanner.ScanSource("M", VbaModuleKind.Standard, RepeatLine("x = 1", 1000), table, cancelled.Token).Findings);
    }

    [TestMethod]
    public void Scan_VeryLongContinuedStatementIsSplitAndStillScanned()
    {
        // 2,500 lines that all continue: the statement is cut after MaxContinuationLines lines and the rule still sees the end.
        var builder = new StringBuilder();
        for (int i = 0; i < 2500; i++)
        {
            builder.Append("x = x + 1 _\r\n");
        }

        builder.Append("Shell \"calc\"\r\n");

        IReadOnlyList<MacroFinding> findings = Find(builder.ToString(), MacroPattern.Identifier("Shell"));

        Assert.AreEqual(2501, Assert.ContainsSingle(findings).Line);
    }

    // ---- pattern factories

    [TestMethod]
    public void PatternFactories_RejectArgumentsTheScannerCannotApply()
    {
        Assert.ThrowsExactly<ArgumentException>(() => MacroPattern.Identifier(" "));
        Assert.ThrowsExactly<ArgumentException>(() => MacroPattern.Identifier("a b"));
        Assert.ThrowsExactly<ArgumentException>(() => MacroPattern.Identifier("Run."));
        Assert.ThrowsExactly<ArgumentException>(() => MacroPattern.Identifier("a*"));
        Assert.ThrowsExactly<ArgumentException>(() => MacroPattern.ProgId("a b"));
        Assert.ThrowsExactly<ArgumentException>(() => MacroPattern.ProgId("a*b"));
        Assert.ThrowsExactly<ArgumentException>(() => MacroPattern.Sequence("Open"));
        Assert.ThrowsExactly<ArgumentException>(() => MacroPattern.Sequence("Open ..."));
        Assert.ThrowsExactly<ArgumentException>(() => MacroPattern.Sequence("... Open For"));
        Assert.ThrowsExactly<ArgumentException>(() => MacroPattern.Sequence("Open ... ... For"));
        Assert.ThrowsExactly<ArgumentException>(() => MacroPattern.Sequence("Open F.or"));
        Assert.ThrowsExactly<ArgumentException>(() => MacroPattern.Sequence("Open For|"));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MacroPattern.Count(1, "Chr"));
        Assert.ThrowsExactly<ArgumentException>(() => MacroPattern.Count(2, "Chr("));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MacroPattern.Base64Literal(8));
        Assert.ThrowsExactly<ArgumentException>(() => MacroPattern.Procedure("*"));
        Assert.ThrowsExactly<ArgumentException>(() => MacroPattern.Procedure("*_*"));
        Assert.ThrowsExactly<ArgumentException>(() => MacroPattern.Procedure("A*B"));
        Assert.ThrowsExactly<ArgumentException>(() => MacroPattern.Declare("urlmon.dll"));
        Assert.ThrowsExactly<ArgumentException>(() => MacroPattern.Declare("c:\\x"));
    }

    // ---- text helpers

    [TestMethod]
    [Requirement("FR-VBA-167")]
    public void MacroText_FindsTheEndOfCodeAndContinuations()
    {
        Assert.AreEqual(6, MacroText.CodeLength("x = 1 ' c", atStatementStart: true));
        Assert.AreEqual(8, MacroText.CodeLength("x = \"'\" ' c", atStatementStart: true));
        Assert.AreEqual(0, MacroText.CodeLength("Rem c", atStatementStart: true));
        Assert.AreEqual(5, MacroText.CodeLength("Rem c", atStatementStart: false));
        Assert.AreEqual(0, MacroText.CodeLength(string.Empty, atStatementStart: true));

        Assert.IsTrue(MacroText.Continues("a = b _", out int length));
        Assert.AreEqual(6, length);
        Assert.IsTrue(MacroText.Continues("a = b _ \t", out length));
        Assert.AreEqual(6, length);
        Assert.IsTrue(MacroText.Continues("_", out length));
        Assert.AreEqual(0, length);
        Assert.IsFalse(MacroText.Continues("a_", out length));
        Assert.AreEqual(2, length);
        Assert.IsFalse(MacroText.Continues("a = b", out _));
        Assert.IsFalse(MacroText.Continues(string.Empty, out _));
    }

    private static string RepeatLine(string line, int count)
    {
        var builder = new StringBuilder(count * (line.Length + 2));
        for (int i = 0; i < count; i++)
        {
            builder.Append(line).Append("\r\n");
        }

        return builder.ToString();
    }
}
