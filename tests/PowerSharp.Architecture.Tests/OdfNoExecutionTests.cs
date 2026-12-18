// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Architecture.Tests.Security;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// Reading and writing ODF never executes anything and never reaches outside the document (T23.23.03, FR-ODP-452, NFR-NFR-175, spec 00
/// section 6): the C# code of the ODP, OTP and FODP formats starts no process, uses no network API, no COM or OLE activation, no native import,
/// loads no assembly and generates no code, opens no file or directory of its own and builds no XML reader but through the safe factories (so
/// no external entity or DTD is ever resolved). Basic and other scripts are never run because no code path could run them; OLE objects are only
/// copied as binary parts; external images, media, fonts and linked objects are fetched only through the <c>IResourceResolver</c> that the
/// caller supplies, which is not ODF code. The rules are decided on the sources, with comments and string contents masked, so a name in a message
/// or a comment is not a use. Each rule is a pure function that the tests below also run on synthetic input, so a rule that matched nothing
/// could not go unseen.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-452")]
[Requirement("NFR-NFR-175")]
public sealed class OdfNoExecutionTests
{
    private const string Folder = "src";

    private static readonly TimeSpan s_matchTimeout = TimeSpan.FromSeconds(5);

    /// <summary>A rule: what it forbids, the reason that the message gives, and the pattern that finds it in masked code.</summary>
    private sealed record Rule(string Name, string Reason, Regex Pattern);

    private static readonly Rule[] s_rules =
    [
        new(
            "process",
            "ODF code never starts a process or a shell: scripts, macros and linked objects are not run (FR-ODP-452, spec 00 section 6).",
            Pattern(@"\bnew\s+Process\b|\bProcess\s*\.\s*(?:Start|GetCurrentProcess|GetProcesses|GetProcessById|GetProcessesByName|EnterDebugMode)\b|\bProcessStartInfo\b|\bSystem\s*\.\s*Diagnostics\s*\.\s*Process\b|\bShellExecute\w*\b|\bCreateProcess\w*\b|\bWinExec\b")),
        new(
            "network",
            "ODF code never opens a network connection: external images, media, fonts and linked objects reach the library only through a resolver that the caller supplies (FR-ODP-452, NFR-NFR-175).",
            Pattern(@"\bSystem\s*\.\s*Net\b|\b(?:HttpClient|HttpClientHandler|HttpMessageHandler|SocketsHttpHandler|HttpWebRequest|HttpListener|WebRequest|WebResponse|WebClient|FtpWebRequest|TcpClient|TcpListener|UdpClient|Socket|NetworkStream|ClientWebSocket|WebSocket|Dns|IPAddress|IPEndPoint)\b|\bXmlUrlResolver\b|\bXmlSecureResolver\b")),
        new(
            "com-or-ole",
            "ODF code never creates a COM object or activates an OLE object: an embedded object is copied as binary data and never run (FR-ODP-452).",
            Pattern(@"\bComImport(?:Attribute)?\b|\bComVisible(?:Attribute)?\b|\bMarshal\s*\.\s*(?:GetActiveObject|BindToMoniker|GetObjectForIUnknown|GetTypedObjectForIUnknown|CreateWrapperOfType|GetComInterfaceForObject|GetIUnknownForObject|ReleaseComObject|FinalReleaseComObject|GetNativeVariantForObject|GetObjectForNativeVariant|IsComObject)\b|\bType\s*\.\s*GetTypeFrom(?:ProgID|CLSID)\b|\bSystem\s*\.\s*Runtime\s*\.\s*InteropServices\s*\.\s*(?:ComTypes|ComWrappers|ComActivator)\b|\bComWrappers\b|\bCoCreateInstance\w*\b|\bCoInitialize\w*\b|\bOleInitialize\b|\bOleCreate\w*\b|\bMicrosoft\s*\.\s*Office\b")),
        new(
            "native-code",
            "ODF code imports no native library: nothing outside the .NET shared framework runs while a file is read or written (spec 00 section 6).",
            Pattern(@"\bDllImport(?:Attribute)?\b|\bLibraryImport(?:Attribute)?\b|\bNativeLibrary\b|\bDllImportResolver\b|\bUnmanagedCallersOnly\b|\bUnmanagedFunctionPointer\b|\bunsafe\b")),
        new(
            "dynamic-code",
            "ODF code loads no assembly and generates no code: a script or a macro in a document is never turned into something that runs (FR-ODP-452).",
            Pattern(@"\bAssembly\s*\.\s*(?:Load|LoadFrom|LoadFile|UnsafeLoadFrom|LoadWithPartialName)\w*\b|\bAssemblyLoadContext\b|\bActivator\s*\.\s*CreateInstance(?:From)?\b|\bSystem\s*\.\s*Reflection\s*\.\s*Emit\b|\bDynamicMethod\b|\bILGenerator\b|\bMicrosoft\s*\.\s*CodeAnalysis\b|\bCSharpScript\b|\bScriptEngine\b|\bdynamic\b")),
        new(
            "file-system",
            "ODF code reads only the stream that the caller gives it and opens no file or directory of its own: a link in a document is never followed (FR-ODP-452).",
            Pattern(@"\b(?:File|Directory|FileInfo|DirectoryInfo)\s*\.\s*\w+|\bnew\s+(?:FileStream|FileInfo|DirectoryInfo|StreamReader\s*\(\s*(?:path|file|name|uri)\w*\s*[,)])")),
        new(
            "xml-reader",
            "ODF code builds its XML readers only through SafeXml and the ODF reader factory, so that no DTD, entity or schema is ever resolved and no document location is ever read (NFR-NFR-171, FR-ODP-452).",
            Pattern(@"\bXmlReader\s*\.\s*Create\b|\bXmlTextReader\b|\bXmlDocument\b|\bXPathDocument\b|\bXmlResolver\b|\bXmlReaderSettings\b|\bXmlSchemaSet\b|\bXslCompiledTransform\b")),
    ];

    /// <summary>The names of C# files outside a folder named <c>Odf</c> that are still ODF code: <c>OdfLength.cs</c>, <c>OdpLimits.cs</c>, <c>FlatOdfReader.cs</c>.</summary>
    private static readonly Regex s_odfFileName = new(
        @"^(?:Flat)?(?:Odf|Odp|Fodp|Otp)(?=[A-Z.])",
        RegexOptions.CultureInvariant,
        s_matchTimeout);

    private static readonly string[] s_ruleNames = ["process", "network", "com-or-ole", "native-code", "dynamic-code", "file-system", "xml-reader"];

    private static Regex Pattern(string pattern)
    {
        return new Regex(pattern, RegexOptions.CultureInvariant, s_matchTimeout);
    }

    /// <summary>Tells whether a file of the repository is ODF code: it lies in a folder named <c>Odf</c>, or its name is that of an ODF type.</summary>
    /// <param name="relativePath">The repository-relative path with forward slashes.</param>
    /// <returns><see langword="true"/> for a file of the ODF formats.</returns>
    private static bool IsOdfCode(string relativePath)
    {
        string[] segments = relativePath.Split('/');
        if (segments.Length < 2 || segments[0] != Folder)
        {
            return false;
        }

        for (int i = 0; i < segments.Length - 1; i++)
        {
            if (string.Equals(segments[i], "Odf", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return s_odfFileName.IsMatch(segments[^1]);
    }

    /// <summary>Checks the text of one file against every rule.</summary>
    /// <param name="path">The path that the messages name.</param>
    /// <param name="text">The file text.</param>
    /// <returns>One message per violation, with the file, the line and the rule.</returns>
    private static List<string> Check(string path, string text)
    {
        string code = CodeMasker.Mask(text);
        List<string> violations = [];
        foreach (Rule rule in s_rules)
        {
            foreach (Match match in rule.Pattern.Matches(code))
            {
                violations.Add($"{path}:{CodeMasker.LineOf(text, match.Index)}: '{match.Value.Trim()}' breaks the {rule.Name} rule. {rule.Reason}");
            }
        }

        return violations;
    }

    private static void AssertNone(IReadOnlyList<string> violations)
    {
        Assert.IsEmpty(violations, Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    private static string[] OdfFiles()
    {
        return [.. SourceScans.EnumerateCSharpFiles(RepositoryReader.Root, Folder).Where(IsOdfCode)];
    }

    // ------------------------------------------------------------------ The repository

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void OdfSources_StartNoProcessUseNoNetworkComOrNativeCodeAndOpenNoFile()
    {
        string[] files = OdfFiles();
        Assert.IsGreaterThan(30, files.Length, "Too few ODF files were found under src/; the scan would pass without checking what it should.");

        List<string> violations = [];
        foreach (string file in files)
        {
            violations.AddRange(Check(file, File.ReadAllText(Path.Combine(RepositoryReader.Root, file))));
        }

        AssertNone(violations);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void OdfSources_ScanFindsTheFilesOfEveryFolderOfTheFormat()
    {
        // A scan that reads nothing passes everything: the files must include the readers, the flat reader, the crypto, the styles and the values.
        string[] files = OdfFiles();

        string[] expected =
        [
            "src/PowerSharp/Formats/Odf/OdfPackage.cs",
            "src/PowerSharp/Formats/Odf/OdpReader.cs",
            "src/PowerSharp/Formats/Odf/OdpLimits.cs",
            "src/PowerSharp/Formats/Odf/Flat/FlatOdfReader.cs",
            "src/PowerSharp/Formats/Odf/Manifest/ManifestReader.cs",
            "src/PowerSharp/Formats/Odf/Crypto/OdfEntryDecryptor.cs",
            "src/PowerSharp/Formats/Odf/Styles/OdfStyleIndex.cs",
            "src/PowerSharp/Formats/Odf/Xml/OdfXmlReaderFactory.cs",
            "src/PowerSharp/Formats/Odf/Values/OdfScalars.cs",
        ];
        foreach (string path in expected)
        {
            CollectionAssert.Contains(files, path);
        }

        // The type of the primitives layer that has an ODF name is ODF code too, even though no folder says so.
        CollectionAssert.Contains(files, "src/PowerSharp.Primitives/Values/OdfLength.cs");
    }

    [TestMethod]
    public void OdfReaders_BuildTheirXmlOnlyThroughTheSafeFactories()
    {
        // The positive side of the xml-reader rule: the readers do use the safe factories (a reader that used none could not break the rule).
        string factory = File.ReadAllText(Path.Combine(RepositoryReader.Root, "src/PowerSharp/Formats/Odf/Xml/OdfXmlReaderFactory.cs"));
        string flat = File.ReadAllText(Path.Combine(RepositoryReader.Root, "src/PowerSharp/Formats/Odf/Flat/FlatOdfReader.cs"));

        Assert.IsTrue(SourceScans.UsesIdentifier(factory, "SafeXml"));
        Assert.IsTrue(SourceScans.UsesIdentifier(flat, "SafeXml"));
    }

    // ------------------------------------------------------------------ Which files are ODF code

    [TestMethod]
    [DataRow("src/PowerSharp/Formats/Odf/OdfPackage.cs", true)]
    [DataRow("src/PowerSharp/Formats/Odf/Flat/FlatOdfReader.Copy.cs", true)]
    [DataRow("src/PowerSharp/Formats/Odf/Manifest/ManifestReader.cs", true)]
    [DataRow("src/PowerSharp.Primitives/Values/OdfLength.cs", true)]
    [DataRow("src/PowerSharp/Formats/FormatTable.cs", false)]
    [DataRow("src/PowerSharp/Formats/Pptx/PptxXmlWriter.cs", false)]
    [DataRow("src/PowerSharp.Rendering/Raster/Odfish.cs", false)]
    [DataRow("src/PowerSharp.Export/OdpRelay/Other.cs", false)]
    [DataRow("tests/PowerSharp.Tests/Formats/Odf/OdfPackageTests.cs", false)]
    [DataRow("Odf/OdfPackage.cs", false)]
    public void IsOdfCode_RecognisesTheFilesOfTheFormats(string path, bool expected)
    {
        Assert.AreEqual(expected, IsOdfCode(path), path);
    }

    // ------------------------------------------------------------------ The rules catch violations

    [TestMethod]
    [DataRow("var p = Process.Start(\"soffice\");", "process")]
    [DataRow("var info = new ProcessStartInfo(\"cmd\");", "process")]
    [DataRow("using var p = new Process();", "process")]
    [DataRow("System.Diagnostics.Process.GetCurrentProcess();", "process")]
    [DataRow("using System.Net;", "network")]
    [DataRow("var c = new System.Net.Sockets.TcpClient();", "network")]
    [DataRow("HttpClient client;", "network")]
    [DataRow("var s = new Socket(a, b, c);", "network")]
    [DataRow("var w = new WebClient();", "network")]
    [DataRow("settings.XmlResolver = new XmlUrlResolver();", "network")]
    [DataRow("[ComImport] interface IOle { }", "com-or-ole")]
    [DataRow("var o = Marshal.GetActiveObject(\"Word.Application\");", "com-or-ole")]
    [DataRow("var t = Type.GetTypeFromProgID(\"Excel.Application\");", "com-or-ole")]
    [DataRow("using System.Runtime.InteropServices.ComTypes;", "com-or-ole")]
    [DataRow("[DllImport(\"ole32\")] static extern int OleInitialize(IntPtr p);", "native-code")]
    [DataRow("[LibraryImport(\"libfoo\")] static partial int Foo();", "native-code")]
    [DataRow("var h = NativeLibrary.Load(path);", "native-code")]
    [DataRow("unsafe { int* p = null; }", "native-code")]
    [DataRow("var a = Assembly.LoadFrom(path);", "dynamic-code")]
    [DataRow("var o = Activator.CreateInstance(type);", "dynamic-code")]
    [DataRow("var m = new DynamicMethod(\"f\", typeof(void), Type.EmptyTypes);", "dynamic-code")]
    [DataRow("using System.Reflection.Emit;", "dynamic-code")]
    [DataRow("dynamic d = shape;", "dynamic-code")]
    [DataRow("var bytes = File.ReadAllBytes(href);", "file-system")]
    [DataRow("using var s = new FileStream(path, FileMode.Open);", "file-system")]
    [DataRow("foreach (var f in Directory.EnumerateFiles(folder)) { }", "file-system")]
    [DataRow("var r = XmlReader.Create(uri);", "xml-reader")]
    [DataRow("var r = new XmlTextReader(stream);", "xml-reader")]
    [DataRow("var d = new XmlDocument();", "xml-reader")]
    [DataRow("var s = new XmlReaderSettings();", "xml-reader")]
    public void Check_ForbiddenUse_NamesTheRule(string code, string rule)
    {
        List<string> violations = Check("src/PowerSharp/Formats/Odf/X.cs", code);

        Assert.IsTrue(
            violations.Any(message => message.Contains("breaks the " + rule + " rule", StringComparison.Ordinal)),
            $"'{code}' was not flagged as {rule}: {string.Join(" | ", violations)}");
    }

    [TestMethod]
    [DataRow("// A linked object is never run: no Process.Start, no HttpClient, no DllImport.")]
    [DataRow("/* System.Net.Sockets and Marshal.GetActiveObject are named here only */ int x;")]
    [DataRow("string s = \"Process.Start and File.ReadAllBytes\";")]
    [DataRow("const string Message = \"The document uses a dynamic link to http://example.org\";")]
    [DataRow("int processCount = 0; int fileCount = 0; string fileName = Path.GetFileName(entry);")]
    [DataRow("var path = Path.Combine(directory, name);")]
    [DataRow("using XmlReader reader = SafeXml.CreateReader(input, options, scope, name);")]
    [DataRow("using var stream = zip.OpenEntry(entry);")]
    [DataRow("public ProcessingMode Mode { get; }")]
    [DataRow("void Process(ReadOnlySpan<byte> span) { }")]
    [DataRow("var ok = new Uri(\"urn:x\").IsAbsoluteUri;")]
    [DataRow("MemoryStream stream; BinaryReader reader; StreamWriter writer;")]
    public void Check_CommentsStringsAndOtherNames_Pass(string code)
    {
        AssertNone(Check("src/PowerSharp/Formats/Odf/X.cs", code));
    }

    [TestMethod]
    public void Check_ReportsTheFileAndTheLine()
    {
        List<string> violations = Check("src/PowerSharp/Formats/Odf/A.cs", "int a;\nint b;\nvar p = Process.Start(\"x\");\n");

        Assert.HasCount(1, violations);
        Assert.StartsWith("src/PowerSharp/Formats/Odf/A.cs:3:", violations[0], StringComparison.Ordinal);
    }

    [TestMethod]
    public void Rules_AreTheSevenAreasTheStoryNames()
    {
        // The story asks for process, network and COM; the others close the ways around them. Dropping a rule has to change this test.
        string[] names = [.. s_rules.Select(static rule => rule.Name)];

        CollectionAssert.AreEqual(s_ruleNames, names);
    }
}
