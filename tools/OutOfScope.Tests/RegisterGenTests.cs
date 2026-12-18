namespace PowerSharp.OutOfScope.Tests;

/// <summary>Tests of the generator on the fixture repository (T37.01.01, FR-CMP-001): page snapshot, schema validation, rules and drift.</summary>
[TestClass]
public sealed class RegisterGenTests
{
    private const string FirstItemSummary = "Saving throws `UnsupportedFormatException`; operations return `PSA3701`";

    [TestMethod]
    public void Fixture_Generate_WritesThePageOfTheSnapshot()
    {
        using var repo = TestRepository.Create();

        CliResult result = repo.Run("generate");

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Error);
        Assert.AreEqual("out-of-scope register written: 3 items; 2 files\n", result.Output);
        byte[] expected = File.ReadAllBytes(TestRepository.FixturePath("Snapshots", "out-of-scope.md"));
        byte[] actual = File.ReadAllBytes(repo.FullPath(TestRepository.PagePath));
        CollectionAssert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void Fixture_Generate_WritesTheTableOfTheSnapshot()
    {
        using var repo = TestRepository.Create();

        CliResult result = repo.Run("generate");

        Assert.AreEqual(Cli.Success, result.ExitCode, result.Error);
        byte[] expected = File.ReadAllBytes(TestRepository.FixturePath("Snapshots", "OutOfScopeRegister.g.cs.txt"));
        byte[] actual = File.ReadAllBytes(repo.FullPath(TestRepository.TablePath));
        CollectionAssert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void Fixture_Table_IsAsciiWithoutByteOrderMarkAndLfOnly()
    {
        using var repo = TestRepository.Create();
        repo.Replace(TestRepository.RegisterPath, "\"text\": \"HTML5 export\"", "\"text\": \"HTML5 \u2013 \u00e9xport \\\"quoted\\\"\"");
        Assert.AreEqual(Cli.Success, repo.Run("generate").ExitCode);

        byte[] bytes = File.ReadAllBytes(repo.FullPath(TestRepository.TablePath));

        Assert.IsTrue(bytes.All(b => b is >= 0x20 and <= 0x7e or (byte)'\n'), "ASCII only, LF line endings, no byte order mark");
        Assert.AreEqual((byte)'\n', bytes[^1], "ends with a newline");
        string text = repo.ReadText(TestRepository.TablePath);
        StringAssert.Contains(text, "new(\"html5\", \"HTML5 \\u2013 \\u00e9xport \\\"quoted\\\"\", \"30\"),");
    }

    [TestMethod]
    public void Fixture_Page_IsUtf8WithoutByteOrderMarkAndLfOnly()
    {
        using var repo = TestRepository.Create();
        Assert.AreEqual(Cli.Success, repo.Run("generate").ExitCode);

        byte[] bytes = File.ReadAllBytes(repo.FullPath(TestRepository.PagePath));

        Assert.IsFalse(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "no byte order mark");
        Assert.IsFalse(bytes.Contains((byte)'\r'), "LF line endings only");
        Assert.AreEqual((byte)'\n', bytes[^1], "ends with a newline");
    }

    [TestMethod]
    public void Fixture_GenerateIsByteIdenticalAcrossRunsAndFolders()
    {
        using var first = TestRepository.Create();
        using var second = TestRepository.Create();

        Assert.AreEqual(Cli.Success, first.Run("generate").ExitCode);
        Assert.AreEqual(Cli.Success, first.Run("generate").ExitCode);
        Assert.AreEqual(Cli.Success, second.Run("generate").ExitCode);

        CollectionAssert.AreEqual(
            File.ReadAllBytes(first.FullPath(TestRepository.PagePath)),
            File.ReadAllBytes(second.FullPath(TestRepository.PagePath)));
        CollectionAssert.AreEqual(
            File.ReadAllBytes(first.FullPath(TestRepository.TablePath)),
            File.ReadAllBytes(second.FullPath(TestRepository.TablePath)));
    }

    [TestMethod]
    public void Check_AfterGenerate_Succeeds()
    {
        using var repo = TestRepository.Create();
        Assert.AreEqual(Cli.Success, repo.Run("generate").ExitCode);

        CliResult check = repo.Run("check");

        Assert.AreEqual(Cli.Success, check.ExitCode, check.Error);
        Assert.AreEqual("out-of-scope register up to date: 3 items; 2 files\n", check.Output);
    }

    [TestMethod]
    public void Check_WhenThePageIsMissing_ReportsOs040()
    {
        using var repo = TestRepository.Create();
        Assert.AreEqual(Cli.Success, repo.Run("generate").ExitCode);
        File.Delete(repo.FullPath(TestRepository.PagePath));

        CliResult check = repo.Run("check");

        Assert.AreEqual(Cli.FindingsReported, check.ExitCode);
        Assert.AreEqual("docs/out-of-scope.md: error OS040: the generated file is missing; run 'powersharp-out-of-scope generate'\n1 finding(s).\n", check.Error);
    }

    [TestMethod]
    public void Check_BeforeGenerate_ReportsBothFilesMissing()
    {
        using var repo = TestRepository.Create();

        CliResult check = repo.Run("check");

        Assert.AreEqual(Cli.FindingsReported, check.ExitCode);
        Assert.AreEqual(
            "docs/out-of-scope.md: error OS040: the generated file is missing; run 'powersharp-out-of-scope generate'\n"
            + "src/PowerSharp/OutOfScope/OutOfScopeRegister.g.cs: error OS040: the generated file is missing; run 'powersharp-out-of-scope generate'\n"
            + "2 finding(s).\n",
            check.Error);
    }

    [TestMethod]
    public void Check_WhenTheTableIsMissing_ReportsOs040()
    {
        using var repo = TestRepository.Create();
        Assert.AreEqual(Cli.Success, repo.Run("generate").ExitCode);
        File.Delete(repo.FullPath(TestRepository.TablePath));

        CliResult check = repo.Run("check");

        Assert.AreEqual(Cli.FindingsReported, check.ExitCode);
        Assert.AreEqual("src/PowerSharp/OutOfScope/OutOfScopeRegister.g.cs: error OS040: the generated file is missing; run 'powersharp-out-of-scope generate'\n1 finding(s).\n", check.Error);
    }

    [TestMethod]
    public void Check_WhenTheTableWasEditedByHand_ReportsOs041ForTheTableOnly()
    {
        using var repo = TestRepository.Create();
        Assert.AreEqual(Cli.Success, repo.Run("generate").ExitCode);
        repo.Replace(TestRepository.TablePath, "\"HTML5 export\"", "\"HTML6 export\"");

        CliResult check = repo.Run("check");

        Assert.AreEqual(Cli.FindingsReported, check.ExitCode);
        Assert.AreEqual("src/PowerSharp/OutOfScope/OutOfScopeRegister.g.cs: error OS041: the generated file is out of date; run 'powersharp-out-of-scope generate'\n1 finding(s).\n", check.Error);
    }

    [TestMethod]
    public void Check_WhenAnAlternativeTextChangedAfterGenerate_ReportsOs041ForThePageAndTheTable()
    {
        using var repo = TestRepository.Create();
        Assert.AreEqual(Cli.Success, repo.Run("generate").ExitCode);
        repo.Replace(TestRepository.RegisterPath, "\"text\": \"PDF\"", "\"text\": \"PDF/A\"");

        CliResult check = repo.Run("check");

        Assert.AreEqual(Cli.FindingsReported, check.ExitCode);
        Assert.AreEqual(
            "docs/out-of-scope.md: error OS041: the generated file is out of date; run 'powersharp-out-of-scope generate'\n"
            + "src/PowerSharp/OutOfScope/OutOfScopeRegister.g.cs: error OS041: the generated file is out of date; run 'powersharp-out-of-scope generate'\n"
            + "2 finding(s).\n",
            check.Error);
    }

    [TestMethod]
    public void Check_WhenAFieldOnlyTheTableCarriesChanged_ReportsOs041ForTheTableOnly()
    {
        using var repo = TestRepository.Create();
        Assert.AreEqual(Cli.Success, repo.Run("generate").ExitCode);
        repo.Replace(TestRepository.RegisterPath, "\"requestKeys\": [\"sample\"]", "\"requestKeys\": [\"sample\", \"sample-2\"]");

        CliResult check = repo.Run("check");

        Assert.AreEqual(Cli.FindingsReported, check.ExitCode);
        Assert.AreEqual("src/PowerSharp/OutOfScope/OutOfScopeRegister.g.cs: error OS041: the generated file is out of date; run 'powersharp-out-of-scope generate'\n1 finding(s).\n", check.Error);
    }

    [TestMethod]
    public void Check_WhenTheRegisterChangedAfterGenerate_ReportsOs041()
    {
        using var repo = TestRepository.Create();
        Assert.AreEqual(Cli.Success, repo.Run("generate").ExitCode);
        repo.Replace(TestRepository.RegisterPath, "\"reason\": \"The format reached end of life\"", "\"reason\": \"A different reason\"");

        CliResult check = repo.Run("check");

        Assert.AreEqual(Cli.FindingsReported, check.ExitCode);
        Assert.AreEqual(
            "docs/out-of-scope.md: error OS041: the generated file is out of date; run 'powersharp-out-of-scope generate'\n"
            + "src/PowerSharp/OutOfScope/OutOfScopeRegister.g.cs: error OS041: the generated file is out of date; run 'powersharp-out-of-scope generate'\n"
            + "2 finding(s).\n",
            check.Error);
    }

    [TestMethod]
    public void Check_WhenThePageWasEditedByHand_ReportsOs041()
    {
        using var repo = TestRepository.Create();
        Assert.AreEqual(Cli.Success, repo.Run("generate").ExitCode);
        repo.Replace(TestRepository.PagePath, "# Out-of-scope register", "# Out-of-scope register (edited)");

        CliResult check = repo.Run("check");

        Assert.AreEqual(Cli.FindingsReported, check.ExitCode);
        StringAssert.Contains(check.Error, "docs/out-of-scope.md: error OS041");
        Assert.AreEqual(2, check.Error.TrimEnd('\n').Split('\n').Length, "the page only: one finding and the count line");
    }

    [TestMethod]
    [DataRow("\"schemaVersion\": \"1.0\"", "\"schemaVersion\": \"2.0\"", "/schemaVersion: the value is not the required constant")]
    [DataRow("\"kind\": \"format\"", "\"kind\": \"formats\"", "/items/0/kind: the value is not one of the allowed values")]
    [DataRow("\"id\": \"sample-format\"", "\"id\": \"Sample_Format\"", "/items/0/id: the string does not match the pattern")]
    [DataRow("\"exception\": \"UnsupportedFormatException\"", "\"exception\": \"ArgumentException\"", "/items/0/behaviour/exception: the value is not one of the allowed values")]
    [DataRow("\"operationErrorCode\": \"PSA3701\"", "\"operationErrorCode\": \"PSA9999\"", "/items/0/behaviour/operationErrorCode: the value is not one of the allowed values")]
    [DataRow("\"chapter\": \"30\"", "\"chapter\": \"3\"", "/items/0/alternatives/0/chapter: the string does not match the pattern")]
    [DataRow("\"FR-CMP-002\"", "\"CMP-002\"", "/items/0/requirements/0: the string does not match the pattern")]
    [DataRow("\"requestKeys\": [\"sample\"]", "\"requestKeys\": [\"Sample.\"]", "/items/0/requestKeys/0: the string does not match the pattern")]
    [DataRow("\"reason\": \"Not needed\",", "\"reason\": \"Not needed\", \"extra\": 1,", "/items/2: the property 'extra' is not allowed")]
    [DataRow("\"requirements\": []", "\"requirementz\": []", "/items/2: the required property 'requirements' is missing")]
    [DataRow("\"inventoryEvidence\": [\"`SampleApi`\"]", "\"inventoryEvidence\": []", "/items/2/inventoryEvidence: the array has 0 items; at least 1 are required")]
    [DataRow("\"alternativeNote\": \"None needed\"", "\"alternativeNote\": \"\"", "/items/2/alternativeNote: the string is shorter than 1")]
    [DataRow("\"items\": [", "\"itemz\": [", "/: the required property 'items' is missing")]
    public void SchemaViolation_IsReportedAsOs003WithThePointer(string oldText, string newText, string expectedMessage)
    {
        using var repo = TestRepository.Create();
        repo.Replace(TestRepository.RegisterPath, oldText, newText);

        CliResult result = repo.Run("generate");

        Assert.AreEqual(Cli.FindingsReported, result.ExitCode);
        StringAssert.Contains(result.Error, "docs/out-of-scope/register.json: error OS003: the register violates its schema: " + expectedMessage);
        Assert.IsFalse(File.Exists(repo.FullPath(TestRepository.PagePath)), "a failing run writes nothing");
        Assert.IsFalse(File.Exists(repo.FullPath(TestRepository.TablePath)), "a failing run writes no table either");
        Assert.AreEqual(string.Empty, result.Output);
    }

    [TestMethod]
    public void DuplicateAlternativeEntries_AreRejectedBySchemaUniqueItems()
    {
        using var repo = TestRepository.Create();
        repo.Replace(TestRepository.RegisterPath, "{ \"id\": \"pdf\", \"text\": \"PDF\", \"chapter\": \"27\" }", "{ \"id\": \"html5\", \"text\": \"HTML5 export\", \"chapter\": \"30\" }");

        CliResult result = repo.Run("generate");

        Assert.AreEqual(Cli.FindingsReported, result.ExitCode);
        StringAssert.Contains(result.Error, "error OS003");
        StringAssert.Contains(result.Error, "/items/0/alternatives: items 0 and 1 are equal");
    }

    [TestMethod]
    public void DuplicateItemId_IsReportedAsOs010()
    {
        using var repo = TestRepository.Create();
        repo.Replace(TestRepository.RegisterPath, "\"id\": \"sample-api\"", "\"id\": \"sample-format\"");

        CliResult result = repo.Run("generate");

        Assert.AreEqual(Cli.FindingsReported, result.ExitCode);
        Assert.AreEqual("docs/out-of-scope/register.json: error OS010: the id 'sample-format' is used by more than one item\n1 finding(s).\n", result.Error);
    }

    [TestMethod]
    public void RequestKeyUsedByTwoItems_IsReportedAsOs011()
    {
        using var repo = TestRepository.Create();
        repo.Replace(TestRepository.RegisterPath, "\"requestKeys\": [\"sample\"]", "\"requestKeys\": [\"sample\", \"sample-feature\"]");

        CliResult result = repo.Run("generate");

        Assert.AreEqual(Cli.FindingsReported, result.ExitCode);
        Assert.AreEqual("docs/out-of-scope/register.json: error OS011: the request key 'sample-feature' of 'sample-feature' is already used by 'sample-format'\n1 finding(s).\n", result.Error);
    }

    [TestMethod]
    public void DuplicateAlternativeId_IsReportedAsOs012()
    {
        using var repo = TestRepository.Create();
        repo.Replace(TestRepository.RegisterPath, "{ \"id\": \"pdf\", \"text\": \"PDF\", \"chapter\": \"27\" }", "{ \"id\": \"html5\", \"text\": \"PDF\", \"chapter\": \"27\" }");

        CliResult result = repo.Run("generate");

        Assert.AreEqual(Cli.FindingsReported, result.ExitCode);
        Assert.AreEqual("docs/out-of-scope/register.json: error OS012: item 'sample-format' has more than one alternative with the id 'html5'\n1 finding(s).\n", result.Error);
    }

    [TestMethod]
    public void AlternativeNamingAMissingChapter_IsReportedAsOs013()
    {
        using var repo = TestRepository.Create();
        repo.Replace(TestRepository.RegisterPath, "\"chapter\": \"30\"", "\"chapter\": \"31\"");

        CliResult result = repo.Run("generate");

        Assert.AreEqual(Cli.FindingsReported, result.ExitCode);
        Assert.AreEqual("docs/out-of-scope/register.json: error OS013: the alternative 'html5' of 'sample-format' names chapter 31, which has no file in docs/spec\n1 finding(s).\n", result.Error);
    }

    [TestMethod]
    public void ItemWithoutAlternativesAndWithoutNote_IsReportedAsOs014()
    {
        using var repo = TestRepository.Create();
        repo.Replace(TestRepository.RegisterPath, "      \"alternativeNote\": \"None needed\",\n", string.Empty);

        CliResult result = repo.Run("generate");

        Assert.AreEqual(Cli.FindingsReported, result.ExitCode);
        Assert.AreEqual("docs/out-of-scope/register.json: error OS014: item 'sample-api' has no alternatives and no alternativeNote\n1 finding(s).\n", result.Error);
    }

    [TestMethod]
    public void ItemWithAlternativesAndANote_IsReportedAsOs014()
    {
        using var repo = TestRepository.Create();
        repo.Replace(TestRepository.RegisterPath, "\"reason\": \"The format reached end of life\",", "\"reason\": \"The format reached end of life\", \"alternativeNote\": \"Also this\",");

        CliResult result = repo.Run("generate");

        Assert.AreEqual(Cli.FindingsReported, result.ExitCode);
        StringAssert.Contains(result.Error, "error OS014: item 'sample-format' has both alternatives and an alternativeNote");
    }

    [TestMethod]
    public void SummaryThatDropsTheErrorCode_IsReportedAsOs015()
    {
        using var repo = TestRepository.Create();
        repo.Replace(TestRepository.RegisterPath, FirstItemSummary, "Saving throws `UnsupportedFormatException`");

        CliResult result = repo.Run("generate");

        Assert.AreEqual(Cli.FindingsReported, result.ExitCode);
        Assert.AreEqual("docs/out-of-scope/register.json: error OS015: item 'sample-format': the behaviour summary and the operationErrorCode field disagree about 'PSA3701'\n1 finding(s).\n", result.Error);
    }

    [TestMethod]
    public void SummaryThatNamesAnExceptionTheFieldLacks_IsReportedAsOs015()
    {
        using var repo = TestRepository.Create();
        repo.Replace(TestRepository.RegisterPath, "\"summary\": \"No such types\"", "\"summary\": \"Throws `FeatureNotSupportedException`\"");

        CliResult result = repo.Run("generate");

        Assert.AreEqual(Cli.FindingsReported, result.ExitCode);
        Assert.AreEqual("docs/out-of-scope/register.json: error OS015: item 'sample-api': the behaviour summary and the exception field disagree about 'FeatureNotSupportedException'\n1 finding(s).\n", result.Error);
    }

    [TestMethod]
    public void MissingRegisterFile_IsReportedAsOs002()
    {
        using var repo = TestRepository.Create();
        File.Delete(repo.FullPath(TestRepository.RegisterPath));

        CliResult result = repo.Run("check");

        Assert.AreEqual(Cli.FindingsReported, result.ExitCode);
        StringAssert.StartsWith(result.Error, "docs/out-of-scope/register.json: error OS002: the register cannot be read: ");
    }

    [TestMethod]
    public void MalformedRegisterFile_IsReportedAsOs002()
    {
        using var repo = TestRepository.Create();
        repo.WriteText(TestRepository.RegisterPath, "{ \"schemaVersion\": ");

        CliResult result = repo.Run("check");

        Assert.AreEqual(Cli.FindingsReported, result.ExitCode);
        StringAssert.StartsWith(result.Error, "docs/out-of-scope/register.json: error OS002: the register cannot be read: ");
    }

    [TestMethod]
    public void MissingSchemaFile_IsReportedAsOs001()
    {
        using var repo = TestRepository.Create();
        File.Delete(repo.FullPath("schemas/compat/out-of-scope-register.schema.json"));

        CliResult result = repo.Run("check");

        Assert.AreEqual(Cli.FindingsReported, result.ExitCode);
        StringAssert.StartsWith(result.Error, "schemas/compat/out-of-scope-register.schema.json: error OS001: the schema cannot be read: ");
    }

    [TestMethod]
    public void SchemaWithAKeywordTheValidatorLacks_IsReportedAsOs001()
    {
        using var repo = TestRepository.Create();
        repo.WriteText("schemas/compat/out-of-scope-register.schema.json", "{ \"oneOf\": [] }");

        CliResult result = repo.Run("check");

        Assert.AreEqual(Cli.FindingsReported, result.ExitCode);
        StringAssert.Contains(result.Error, "error OS001: the schema keyword 'oneOf' is not supported by the validator");
    }

    [TestMethod]
    public void Findings_AreSortedAndAllReported()
    {
        using var repo = TestRepository.Create();
        repo.Replace(TestRepository.RegisterPath, "\"id\": \"sample-api\"", "\"id\": \"sample-format\"");
        repo.Replace(TestRepository.RegisterPath, "\"chapter\": \"30\"", "\"chapter\": \"31\"");

        CliResult result = repo.Run("generate");

        Assert.AreEqual(Cli.FindingsReported, result.ExitCode);
        string[] lines = result.Error.TrimEnd('\n').Split('\n');
        Assert.AreEqual(3, lines.Length);
        StringAssert.Contains(lines[0], "error OS010");
        StringAssert.Contains(lines[1], "error OS013");
        Assert.AreEqual("2 finding(s).", lines[2]);
    }

    [TestMethod]
    public void CheckSupported_ReportsAKindOrExceptionTheTableHasNoMemberFor_Os050()
    {
        RegisterItem item = new(
            "odd", "Odd", "gadget", ["x"], "Because", [], "None", new RegisterBehaviour("Throws `ArgumentException`", "ArgumentException", null), [], []);
        List<Finding> findings = [];

        RegisterCodeGen.CheckSupported(new Register("n", [item]), findings);

        Assert.AreEqual(2, findings.Count);
        StringAssert.Contains(findings[0].ToString(), "error OS050: item 'odd': the kind 'gadget' has no member in the runtime table");
        StringAssert.Contains(findings[1].ToString(), "error OS050: item 'odd': the exception 'ArgumentException' has no member in the runtime table");
    }

    [TestMethod]
    [DataRow("plain", "\"plain\"")]
    [DataRow("say \"hi\"", "\"say \\\"hi\\\"\"")]
    [DataRow("a\\b", "\"a\\\\b\"")]
    [DataRow("line\r\nbreak\ttab", "\"line\\r\\nbreak\\ttab\"")]
    [DataRow("PPT 97\u20132003", "\"PPT 97\\u20132003\"")]
    [DataRow("\u00e9\ud83d\ude00", "\"\\u00e9\\ud83d\\ude00\"")]
    [DataRow("", "\"\"")]
    public void Literal_WritesAsciiCSharpStringLiterals(string input, string expected)
    {
        Assert.AreEqual(expected, RegisterCodeGen.Literal(input));
    }

    [TestMethod]
    [DataRow("plain", "plain")]
    [DataRow("a | b", "a \\| b")]
    [DataRow("List<T>", "List&lt;T&gt;")]
    [DataRow("`List<T>` and `a|b`", "`List<T>` and `a\\|b`")]
    [DataRow("line one\r\nline two", "line one line two")]
    public void Cell_EscapesWhatBreaksAPipeTable(string input, string expected)
    {
        Assert.AreEqual(expected, RegisterGen.Cell(input));
    }
}
