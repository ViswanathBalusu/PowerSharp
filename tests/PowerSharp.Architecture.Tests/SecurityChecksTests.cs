// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Net.Sockets;
using System.Reflection;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Architecture.Tests.Security;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// Proves that every check of the security architecture tests (<see cref="SecurityArchitectureTests"/>) fails on a violation and passes on the
/// compliant form, using synthetic source text and small assemblies that are emitted in memory (T35.11.08). A check that passes on
/// a clean repository could otherwise be one that checks nothing.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-NFR-170")]
[Requirement("NFR-NFR-171")]
[Requirement("NFR-NFR-172")]
[Requirement("NFR-NFR-174")]
[Requirement("NFR-NFR-175")]
public sealed class SecurityChecksTests
{
    private const string SafeSettings = """
        XmlReaderSettings settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        """;

    private static MethodInfo Method(Type type, string name, params Type[] parameters)
    {
        return type.GetMethod(name, parameters) ?? throw new InvalidOperationException($"{type.Name}.{name} was not found.");
    }

    private static ConstructorInfo Constructor(Type type, params Type[] parameters)
    {
        return type.GetConstructor(parameters) ?? throw new InvalidOperationException($"{type.Name} constructor was not found.");
    }

    // ------------------------------------------------------------------ XmlReaderSettings in source

    [TestMethod]
    public void CheckXmlReaderSettings_ProhibitAndNullResolver_Passes()
    {
        IReadOnlyList<string> violations = SourceScans.CheckXmlReaderSettings("src/A/Reader.cs", SafeSettings);

        Assert.IsEmpty(violations);
    }

    [TestMethod]
    public void CheckXmlReaderSettings_NoDtdSettingAtAll_NamesFileAndLine()
    {
        string text = "class C\n{\n    void M()\n    {\n        var s = new XmlReaderSettings();\n    }\n}\n";

        IReadOnlyList<string> violations = SourceScans.CheckXmlReaderSettings("src/A/Reader.cs", text);

        Assert.HasCount(2, violations);
        Assert.Contains("src/A/Reader.cs:5:", violations[0]);
        Assert.Contains("DtdProcessing.Prohibit", violations[0]);
        Assert.Contains("XmlResolver = null", violations[1]);
    }

    [TestMethod]
    public void CheckXmlReaderSettings_ProhibitButNoResolver_ReportsTheResolver()
    {
        IReadOnlyList<string> violations = SourceScans.CheckXmlReaderSettings("p.cs", "var s = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit };");

        Assert.HasCount(1, violations);
        Assert.Contains("XmlResolver = null", violations[0]);
    }

    [TestMethod]
    public void CheckXmlReaderSettings_ResolverButDtdParse_Fails()
    {
        IReadOnlyList<string> violations = SourceScans.CheckXmlReaderSettings("p.cs", "var s = new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = null };");

        Assert.IsNotEmpty(violations);
        Assert.IsTrue(violations.Any(static message => message.Contains("DtdProcessing.Parse enables DTD processing", StringComparison.Ordinal)));
        Assert.IsTrue(violations.Any(static message => message.Contains("without DtdProcessing = DtdProcessing.Prohibit", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void CheckXmlReaderSettings_AssignmentsAfterTheConstructor_Pass()
    {
        string text = "var s = new XmlReaderSettings();\ns.DtdProcessing = DtdProcessing.Prohibit;\ns.XmlResolver = null;\n";

        Assert.IsEmpty(SourceScans.CheckXmlReaderSettings("p.cs", text));
    }

    [TestMethod]
    public void CheckXmlReaderSettings_TargetTypedNew_IsChecked()
    {
        IReadOnlyList<string> violations = SourceScans.CheckXmlReaderSettings("p.cs", "XmlReaderSettings s = new() { IgnoreComments = true };");

        Assert.HasCount(2, violations);
    }

    [TestMethod]
    public void CheckXmlReaderSettings_SecondSettingsDoesNotBorrowTheFirstOnesAssignments()
    {
        string text = SafeSettings + "\nXmlReaderSettings other = new XmlReaderSettings();\n";

        IReadOnlyList<string> violations = SourceScans.CheckXmlReaderSettings("p.cs", text);

        Assert.HasCount(2, violations);
        Assert.IsTrue(violations.All(static message => message.StartsWith("p.cs:2:", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void CheckXmlReaderSettings_AssignmentTooFarAway_IsNotAccepted()
    {
        string text = "var s = new XmlReaderSettings();\n" + string.Concat(Enumerable.Repeat("int x;\n", 40)) + "s.DtdProcessing = DtdProcessing.Prohibit;\ns.XmlResolver = null;\n";

        Assert.HasCount(2, SourceScans.CheckXmlReaderSettings("p.cs", text));
    }

    [TestMethod]
    public void CheckXmlReaderSettings_Comments_AreIgnoredAndCannotSatisfyTheRule()
    {
        string commentedOut = "// var s = new XmlReaderSettings();\n/* DtdProcessing.Parse */\nstring text = \"new XmlReaderSettings DtdProcessing.Parse\";\n";
        string commentedSafeSettings = "var s = new XmlReaderSettings();\n// s.DtdProcessing = DtdProcessing.Prohibit; s.XmlResolver = null;\n";

        Assert.IsEmpty(SourceScans.CheckXmlReaderSettings("p.cs", commentedOut));
        Assert.HasCount(2, SourceScans.CheckXmlReaderSettings("p.cs", commentedSafeSettings));
    }

    [TestMethod]
    public void CheckXmlReaderSettings_DtdIgnoreNeedsTheMarker()
    {
        string withoutMarker = "var s = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };";
        string withMarker = "// PS-XML-DTD-IGNORE: ODF 1.3 documents carry a DOCTYPE (spec 06 FR-PKG-440)\n" + withoutMarker;

        IReadOnlyList<string> rejected = SourceScans.CheckXmlReaderSettings("p.cs", withoutMarker);
        IReadOnlyList<string> accepted = SourceScans.CheckXmlReaderSettings("p.cs", withMarker);

        Assert.HasCount(1, rejected);
        Assert.Contains("PS-XML-DTD-IGNORE:", rejected[0]);
        Assert.IsEmpty(accepted);
    }

    [TestMethod]
    public void CheckXmlReaderSettings_DtdParseNeedsTheMarker()
    {
        string withoutMarker = "var s = new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = null, MaxCharactersFromEntities = 1000 };";
        string withMarker = "// PS-XML-DTD-PARSE: SVG files carry internal entities (spec 14 FR-IMG-500)\n" + withoutMarker;

        IReadOnlyList<string> rejected = SourceScans.CheckXmlReaderSettings("p.cs", withoutMarker);
        IReadOnlyList<string> accepted = SourceScans.CheckXmlReaderSettings("p.cs", withMarker);

        Assert.HasCount(2, rejected);
        Assert.IsTrue(rejected.Any(static message => message.Contains("PS-XML-DTD-PARSE:", StringComparison.Ordinal)));
        Assert.IsEmpty(accepted);
    }

    [TestMethod]
    public void CheckXmlReaderSettings_DtdParseWithMarkerStillNeedsTheNullResolver()
    {
        string text = "// PS-XML-DTD-PARSE: SVG\nvar s = new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse };";

        IReadOnlyList<string> violations = SourceScans.CheckXmlReaderSettings("p.cs", text);

        Assert.HasCount(1, violations);
        Assert.Contains("XmlResolver = null", violations[0]);
    }

    [TestMethod]
    public void CheckXmlReaderSettings_DtdParseMarkerCoversOnlyItsOwnSettings()
    {
        string marked = "// PS-XML-DTD-PARSE: SVG\nvar s = new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = null };\n";
        string unmarked = "var other = new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = null };\n";

        IReadOnlyList<string> violations = SourceScans.CheckXmlReaderSettings("p.cs", marked + "int a;\nint b;\nint c;\n" + unmarked);

        Assert.HasCount(2, violations);
        Assert.IsTrue(violations.All(static message => message.StartsWith("p.cs:6:", StringComparison.Ordinal)));
    }

    // ------------------------------------------------------------------ ZIP in source

    [TestMethod]
    [DataRow("var a = new ZipArchive(stream, ZipArchiveMode.Read);")]
    [DataRow("using var a = ZipFile.OpenRead(path);")]
    [DataRow("ZipFile.ExtractToDirectory(a, b);")]
    [DataRow("ZipFileExtensions.ExtractToFile(entry, path);")]
    [DataRow("void Read(ZipArchive archive) { }")]
    [DataRow("var a = new System.IO.Compression.ZipArchive(stream);")]
    [DataRow("foreach (ZipArchiveEntry entry in archive.Entries) { }")]
    public void CheckZipUse_OutsideTheFactory_Fails(string text)
    {
        IReadOnlyList<string> violations = SourceScans.CheckZipUse("src/PowerSharp.Conversion/Loader.cs", text);

        Assert.IsNotEmpty(violations);
        Assert.Contains("src/PowerSharp.Conversion/Loader.cs:1:", violations[0]);
        Assert.Contains("limited factory", violations[0]);
    }

    [TestMethod]
    [DataRow("src/PowerSharp.Packaging/Zip/ZipReader.cs")]
    [DataRow("src/PowerSharp.Packaging/Zip/ZipReader.Entries.cs")]
    public void CheckZipUse_InsideTheFactory_Passes(string path)
    {
        Assert.IsEmpty(SourceScans.CheckZipUse(path, "var a = new ZipArchive(stream, ZipArchiveMode.Read);"));
    }

    [TestMethod]
    public void CheckZipUse_TheTemplateReaderOfTheGenerator_IsTheOneException()
    {
        const string Text = "var a = new ZipArchive(stream, ZipArchiveMode.Read);";

        Assert.IsFalse(SourceScans.IsZipFactory(SourceScans.GeneratorTemplateReader));
        Assert.IsEmpty(SourceScans.CheckZipUse(SourceScans.GeneratorTemplateReader, Text));
        Assert.IsNotEmpty(SourceScans.CheckZipUse("src/PowerSharp.Generators/Reading/LayoutInfo.cs", Text));
        Assert.IsNotEmpty(SourceScans.CheckZipUse("src/PowerSharp.Generators/Reading/TemplateReader.Entries.cs", Text));
        Assert.IsNotEmpty(SourceScans.CheckZipUse("src/PowerSharp.Conversion/Reading/TemplateReader.cs", Text));
    }

    [TestMethod]
    [DataRow("src/PowerSharp.Packaging/Zip/ZipRecovery.cs")]
    [DataRow("src/PowerSharp.Packaging/Zip/ZipReaderOptions.cs")]
    [DataRow("src/PowerSharp.Conversion/ZipReader.cs")]
    public void CheckZipUse_OtherFilesNextToTheFactory_AreNotTheFactory(string path)
    {
        Assert.IsNotEmpty(SourceScans.CheckZipUse(path, "var a = new ZipArchive(stream);"));
    }

    [TestMethod]
    public void CheckZipUse_NamesInCommentsStringsAndOtherIdentifiers_Pass()
    {
        string text = "// uses ZipArchive\n/// <see cref=\"ZipArchive\"/>\nstring s = \"ZipFile.Open\";\nvar x = new ZipArchiveInfoRecord();\nint zipFile = 1;\nusing System.IO.Compression;\n";

        Assert.IsEmpty(SourceScans.CheckZipUse("src/A/B.cs", text));
    }

    // ------------------------------------------------------------------ ZIP, network, process and XML in compiled assemblies

    [TestMethod]
    public void CheckZipArchiveOnlyInTheFactoryAssembly_OtherAssembly_Fails()
    {
        MetadataFacts facts = EmittedAssembly.Calling("PowerSharp.Conversion", Constructor(typeof(ZipArchive), typeof(Stream)));

        IReadOnlyList<string> violations = MetadataScans.CheckZipArchiveOnlyInTheFactoryAssembly(facts);

        Assert.HasCount(1, violations);
        Assert.Contains("System.IO.Compression.ZipArchive", violations[0]);
        Assert.Contains("PowerSharp.Packaging", violations[0]);
    }

    [TestMethod]
    public void CheckZipArchiveOnlyInTheFactoryAssembly_FileHelper_Fails()
    {
        MetadataFacts facts = EmittedAssembly.Calling("PowerSharp.Import.Html", Method(typeof(ZipFile), nameof(ZipFile.OpenRead), typeof(string)));

        Assert.IsNotEmpty(MetadataScans.CheckZipArchiveOnlyInTheFactoryAssembly(facts));
    }

    [TestMethod]
    public void CheckZipArchiveOnlyInTheFactoryAssembly_PackagingAssembly_Passes()
    {
        MetadataFacts facts = EmittedAssembly.Calling("PowerSharp.Packaging", Constructor(typeof(ZipArchive), typeof(Stream)));

        Assert.IsEmpty(MetadataScans.CheckZipArchiveOnlyInTheFactoryAssembly(facts));
    }

    [TestMethod]
    public void CheckZipArchiveOnlyInTheFactoryAssembly_NoZipUse_PassesVacuously()
    {
        MetadataFacts facts = EmittedAssembly.Calling("PowerSharp.Text", Method(typeof(string), nameof(string.IsNullOrEmpty), typeof(string)));

        Assert.IsEmpty(MetadataScans.CheckZipArchiveOnlyInTheFactoryAssembly(facts));
    }

    [TestMethod]
    public void CheckXmlReadersHaveSettings_CreateWithoutSettings_Fails()
    {
        MetadataFacts facts = EmittedAssembly.Calling("PowerSharp.Import.Html", Method(typeof(XmlReader), nameof(XmlReader.Create), typeof(string)));

        IReadOnlyList<string> violations = MetadataScans.CheckXmlReadersHaveSettings(facts);

        Assert.HasCount(1, violations);
        Assert.Contains("XmlReader.Create(System.String)", violations[0]);
        Assert.Contains("SafeXml.CreateReader", violations[0]);
    }

    [TestMethod]
    public void CheckXmlReadersHaveSettings_CreateWithSettings_Passes()
    {
        MetadataFacts facts = EmittedAssembly.Calling("PowerSharp.Packaging", Method(typeof(XmlReader), nameof(XmlReader.Create), typeof(Stream), typeof(XmlReaderSettings)));

        Assert.IsEmpty(MetadataScans.CheckXmlReadersHaveSettings(facts));
    }

    [TestMethod]
    public void CheckXmlReadersHaveSettings_ImplicitLoaders_Fail()
    {
        MetadataFacts facts = EmittedAssembly.Calling(
            "PowerSharp.Conversion",
            Method(typeof(XDocument), nameof(XDocument.Load), typeof(string)),
            Method(typeof(XDocument), nameof(XDocument.Parse), typeof(string)),
            Method(typeof(XElement), nameof(XElement.Load), typeof(Stream)),
            Method(typeof(XmlDocument), nameof(XmlDocument.LoadXml), typeof(string)),
            Method(typeof(XmlDocument), nameof(XmlDocument.Load), typeof(string)));

        IReadOnlyList<string> violations = MetadataScans.CheckXmlReadersHaveSettings(facts);

        Assert.HasCount(5, violations);
    }

    [TestMethod]
    public void CheckXmlReadersHaveSettings_LoadersThatTakeAnXmlReader_Pass()
    {
        MetadataFacts facts = EmittedAssembly.Calling(
            "PowerSharp.Conversion",
            Method(typeof(XDocument), nameof(XDocument.Load), typeof(XmlReader)),
            Method(typeof(XElement), nameof(XElement.Load), typeof(XmlReader)),
            Method(typeof(XmlDocument), nameof(XmlDocument.Load), typeof(XmlReader)));

        Assert.IsEmpty(MetadataScans.CheckXmlReadersHaveSettings(facts));
    }

    [TestMethod]
    public void CheckNoNetworkProcessOrScriptApis_HttpClient_Fails()
    {
        MetadataFacts facts = EmittedAssembly.Calling("PowerSharp.Import.Html", Constructor(typeof(HttpClient)));

        IReadOnlyList<string> violations = MetadataScans.CheckNoNetworkProcessOrScriptApis(facts);

        Assert.IsTrue(violations.Any(static message => message.Contains("System.Net.Http.HttpClient", StringComparison.Ordinal)));
        Assert.IsTrue(violations.All(static message => message.StartsWith("PowerSharp.Import.Html ", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void CheckNoNetworkProcessOrScriptApis_Sockets_Fail()
    {
        MetadataFacts facts = EmittedAssembly.Calling("PowerSharp.Rendering", Constructor(typeof(TcpClient)));

        Assert.IsTrue(MetadataScans.CheckNoNetworkProcessOrScriptApis(facts).Any(static message => message.Contains("System.Net.Sockets.TcpClient", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void CheckNoNetworkProcessOrScriptApis_ProcessStart_Fails()
    {
        MetadataFacts facts = EmittedAssembly.Calling("PowerSharp.Cli", Method(typeof(Process), nameof(Process.Start), typeof(string)), Constructor(typeof(ProcessStartInfo)));

        IReadOnlyList<string> violations = MetadataScans.CheckNoNetworkProcessOrScriptApis(facts);

        Assert.IsTrue(violations.Any(static message => message.Contains("calls System.Diagnostics.Process.Start", StringComparison.Ordinal)));
        Assert.IsTrue(violations.Any(static message => message.Contains("System.Diagnostics.ProcessStartInfo", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void CheckNoNetworkProcessOrScriptApis_ReadingTheCurrentProcess_Passes()
    {
        // Process.GetCurrentProcess is how a library may read its own memory use; only starting a process is banned (eng/BannedSymbols.txt).
        MetadataFacts facts = EmittedAssembly.Calling("PowerSharp.Primitives", Method(typeof(Process), nameof(Process.GetCurrentProcess)));

        Assert.IsEmpty(MetadataScans.CheckNoNetworkProcessOrScriptApis(facts));
    }

    [TestMethod]
    public void CheckNoNetworkProcessOrScriptApis_XmlTextReaderAndUrlResolver_Fail()
    {
        MetadataFacts facts = EmittedAssembly.Calling("PowerSharp.Conversion", Constructor(typeof(XmlTextReader), typeof(Stream)), Constructor(typeof(XmlUrlResolver)));

        IReadOnlyList<string> violations = MetadataScans.CheckNoNetworkProcessOrScriptApis(facts);

        Assert.IsTrue(violations.Any(static message => message.Contains("System.Xml.XmlTextReader", StringComparison.Ordinal)));
        Assert.IsTrue(violations.Any(static message => message.Contains("System.Xml.XmlUrlResolver", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void CheckNoNetworkProcessOrScriptApis_ScriptHostAssemblyAndTypes_Fail()
    {
        // No script host is available to a test project, so the facts are built by hand as the metadata reader would report them.
        var facts = new MetadataFacts(
            "PowerSharp.Import.Pdf",
            "PowerSharp.Import.Pdf.dll",
            ["System.Runtime", "Jint"],
            [new TypeReferenceFact("Jint.Engine", "Jint"), new TypeReferenceFact("Microsoft.ClearScript.V8.V8ScriptEngine", "Microsoft.ClearScript.V8")],
            [],
            []);

        IReadOnlyList<string> violations = MetadataScans.CheckNoNetworkProcessOrScriptApis(facts);

        Assert.IsTrue(violations.Any(static message => message.Contains("references the assembly Jint", StringComparison.Ordinal)));
        Assert.IsTrue(violations.Any(static message => message.Contains("Jint.Engine", StringComparison.Ordinal)));
        Assert.IsTrue(violations.Any(static message => message.Contains("Microsoft.ClearScript.V8.V8ScriptEngine", StringComparison.Ordinal)));
        Assert.IsTrue(violations.All(static message => message.Contains("NFR-NFR-174", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void CheckNoNetworkProcessOrScriptApis_ReflectionEmit_Fails()
    {
        MetadataFacts facts = EmittedAssembly.Calling("PowerSharp.Text", Method(typeof(System.Reflection.Emit.ILGenerator), "Emit", typeof(System.Reflection.Emit.OpCode)));

        Assert.IsTrue(MetadataScans.CheckNoNetworkProcessOrScriptApis(facts).Any(static message => message.Contains("System.Reflection.Emit.ILGenerator", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void CheckNoNetworkProcessOrScriptApis_OrdinaryFrameworkTypes_Pass()
    {
        MetadataFacts facts = EmittedAssembly.Calling(
            "PowerSharp.Text",
            Method(typeof(string), nameof(string.Concat), typeof(string), typeof(string)),
            Constructor(typeof(MemoryStream)),
            Method(typeof(Path), nameof(Path.Combine), typeof(string), typeof(string)));

        Assert.IsEmpty(MetadataScans.CheckNoNetworkProcessOrScriptApis(facts));
    }

    // ------------------------------------------------------------------ parser discovery and fuzz coverage

    [TestMethod]
    public void FindParserTypes_ParserAndImporterNames_AreFound()
    {
        MetadataFacts facts = EmittedAssembly.Calling("PowerSharp.Test", Method(typeof(string), nameof(string.IsNullOrEmpty), typeof(string)));
        MetadataFacts withTypes = facts with
        {
            DefinedTypes =
            [
                new TypeDefinitionFact("PowerSharp.Import.Markdown.BlockParser", IsNested: false, []),
                new TypeDefinitionFact("PowerSharp.Import.Html.HtmlImporter", IsNested: false, []),
                new TypeDefinitionFact("PowerSharp.Import.Markdown.BlockParser+State", IsNested: true, []),
                new TypeDefinitionFact("PowerSharp.Import.Markdown.MarkdownParserLimits", IsNested: false, []),
                new TypeDefinitionFact("PowerSharp.X.<>c", IsNested: false, []),
                new TypeDefinitionFact("PowerSharp.X.Parser", IsNested: false, []),
            ],
        };

        IReadOnlyList<string> parsers = MetadataScans.FindParserTypes(withTypes);

        Assert.AreEqual("BlockParser,HtmlImporter,Parser", string.Join(",", parsers));
    }

    [TestMethod]
    public void FuzzCoverage_ParserWithoutTarget_Fails()
    {
        ParserType[] parsers = [new ParserType("PowerSharp.Import.Markdown", "BlockParser")];
        var sources = new Dictionary<string, string> { ["fuzz/PowerSharp.Fuzz/Other.cs"] = "public sealed class OtherTarget : IFuzzTarget { void Run() { new Unrelated(); } }" };

        IReadOnlyList<string> violations = FuzzCoverage.Check(parsers, sources, new Dictionary<string, string>());

        Assert.HasCount(1, violations);
        Assert.Contains("PowerSharp.Import.Markdown.BlockParser has no registered fuzz target", violations[0]);
        Assert.Contains("TargetRegistry.cs", violations[0]);
    }

    [TestMethod]
    public void FuzzCoverage_TargetThatUsesTheParser_Passes()
    {
        ParserType[] parsers = [new ParserType("PowerSharp.Import.Markdown", "BlockParser")];
        var sources = new Dictionary<string, string>
        {
            ["fuzz/Markdown/BlockFuzzTarget.cs"] = "public sealed class BlockFuzzTarget : IFuzzTarget { public void Run(ReadOnlySpan<byte> input) { BlockParser.Parse(input); } }",
        };

        Assert.IsEmpty(FuzzCoverage.Check(parsers, sources, new Dictionary<string, string>()));
    }

    [TestMethod]
    public void FuzzCoverage_FileThatMentionsTheParserButIsNoTarget_DoesNotCount()
    {
        ParserType[] parsers = [new ParserType("A", "BlockParser")];
        var sources = new Dictionary<string, string>
        {
            ["fuzz/Markdown/Helper.cs"] = "internal static class Helper { static void Use() { BlockParser.Parse(default); } }",
            ["fuzz/Markdown/Commented.cs"] = "public sealed class Commented : IFuzzTarget { /* BlockParser */ }",
        };

        Assert.HasCount(1, FuzzCoverage.Check(parsers, sources, new Dictionary<string, string>()));
    }

    [TestMethod]
    public void FuzzCoverage_PendingParser_IsAcceptedUntilItsTargetExists()
    {
        ParserType[] parsers = [new ParserType("A", "BlockParser")];
        var pending = new Dictionary<string, string> { ["BlockParser"] = "T32.05.03" };

        Assert.IsEmpty(FuzzCoverage.Check(parsers, new Dictionary<string, string>(), pending));

        var sources = new Dictionary<string, string> { ["fuzz/M/T.cs"] = "class T : IFuzzTarget { void R() { BlockParser.Parse(default); } }" };
        IReadOnlyList<string> stale = FuzzCoverage.Check(parsers, sources, pending);
        Assert.HasCount(1, stale);
        Assert.Contains("remove it from the list", stale[0]);
    }

    [TestMethod]
    public void FuzzCoverage_PendingEntryForAMissingParser_IsReported()
    {
        IReadOnlyList<string> violations = FuzzCoverage.Check([], new Dictionary<string, string>(), new Dictionary<string, string> { ["GoneParser"] = "T1.1.1" });

        Assert.HasCount(1, violations);
        Assert.Contains("GoneParser", violations[0]);
    }

    [TestMethod]
    public void Evaluate_ParsersButNoRegistry_IsInconclusiveAndNamesTheRegistryAndTheParsers()
    {
        using var root = new TestTempDirectory();
        ParserType[] parsers = [new ParserType("PowerSharp.Import.Markdown", "BlockParser")];

        FuzzGateResult result = FuzzCoverage.Evaluate(root.Path, parsers, new Dictionary<string, string>());

        Assert.IsNotNull(result.InconclusiveReason);
        Assert.Contains("fuzz/PowerSharp.Fuzz/TargetRegistry.cs", result.InconclusiveReason);
        Assert.Contains("BlockParser", result.InconclusiveReason);
        Assert.IsEmpty(result.Violations);
    }

    [TestMethod]
    public void Evaluate_NoParsersAndNoRegistry_Holds()
    {
        using var root = new TestTempDirectory();

        FuzzGateResult result = FuzzCoverage.Evaluate(root.Path, [], new Dictionary<string, string>());

        Assert.IsNull(result.InconclusiveReason);
        Assert.IsEmpty(result.Violations);
    }

    [TestMethod]
    public void Evaluate_RegistryButNoTargetForTheParser_ReportsTheParser()
    {
        using var root = new TestTempDirectory();
        root.WriteAllText("fuzz/PowerSharp.Fuzz/TargetRegistry.cs", "public static class TargetRegistry { }");
        ParserType[] parsers = [new ParserType("PowerSharp.Import.Markdown", "BlockParser")];

        FuzzGateResult result = FuzzCoverage.Evaluate(root.Path, parsers, new Dictionary<string, string>());

        Assert.IsNull(result.InconclusiveReason);
        Assert.HasCount(1, result.Violations);
        Assert.Contains("BlockParser", result.Violations[0]);
    }

    [TestMethod]
    public void Evaluate_RegistryAndTargetForTheParser_Holds()
    {
        using var root = new TestTempDirectory();
        root.WriteAllText("fuzz/PowerSharp.Fuzz/TargetRegistry.cs", "public static class TargetRegistry { }");
        root.WriteAllText("fuzz/Markdown/BlockFuzzTarget.cs", "public sealed class BlockFuzzTarget : IFuzzTarget { void Run() { BlockParser.Parse(default); } }");
        ParserType[] parsers = [new ParserType("PowerSharp.Import.Markdown", "BlockParser")];

        FuzzGateResult result = FuzzCoverage.Evaluate(root.Path, parsers, new Dictionary<string, string>());

        Assert.IsNull(result.InconclusiveReason);
        Assert.IsEmpty(result.Violations);
    }

    [TestMethod]
    public void FindFuzzTargetTypes_Declarations_AreFound()
    {
        string text = "public sealed class A : IFuzzTarget { }\ninternal class B<T> : Base, IFuzzTarget where T : class { }\nrecord C(int X) : IFuzzTarget;\nclass NotATarget : IDisposable { }\n// class D : IFuzzTarget\n";

        IReadOnlyList<string> types = SourceScans.FindFuzzTargetTypes(text);

        Assert.AreEqual("A,B,C", string.Join(",", types));
    }

    // ------------------------------------------------------------------ BannedSymbols.txt reader

    [TestMethod]
    public void Section_TitledSection_ReturnsItsIds()
    {
        string[] lines =
        [
            "// header",
            "// ---------------------------------------------------------------------------",
            "// First section",
            "// ---------------------------------------------------------------------------",
            "T:System.A;reason a",
            "",
            "// ---------------------------------------------------------------------------",
            "// Process launching, network, registry",
            "// ---------------------------------------------------------------------------",
            "M:System.Diagnostics.Process.Start(System.String);Library code must not launch processes (C3).",
            "N:System.Drawing;no",
            "// ---------------------------------------------------------------------------",
            "// Third",
            "// ---------------------------------------------------------------------------",
            "T:System.C;c",
        ];

        string[] ids = BannedSymbolsFile.Section(lines, "Process launching, network");

        Assert.AreEqual("M:System.Diagnostics.Process.Start(System.String),N:System.Drawing", string.Join(",", ids));
    }
}
