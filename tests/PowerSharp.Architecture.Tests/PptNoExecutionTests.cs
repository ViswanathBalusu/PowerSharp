// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Architecture.Tests.Security;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// The reader and the writer of PowerPoint 97-2003 files never execute anything and never reach outside the document (T22.24.04, FR-PPT-435, spec 00 section 6): their code
/// uses no process, network, COM or OLE API, imports no native library, loads no assembly and opens no file of its own. Macros, OLE objects and linked files of a document are
/// data. The rules are decided on the sources, with comments and string contents masked; <see cref="Check_ForbiddenUse_NamesTheRule"/> proves that every rule finds something.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-435")]
public sealed class PptNoExecutionTests
{
    private static readonly (string Name, Regex Pattern)[] s_rules =
    [
        ("process", Pattern(@"\bnew\s+Process\b|\bProcess\s*\.\s*(?:Start|Get\w+|EnterDebugMode)\b|\bProcessStartInfo\b|\bDiagnostics\s*\.\s*Process\b|\bShellExecute\w*\b|\bCreateProcess\w*\b|\bWinExec\b")),
        ("network", Pattern(@"\bSystem\s*\.\s*Net\b|\b(?:Http(?:Client|MessageHandler|ClientHandler|WebRequest|Listener)|SocketsHttpHandler|WebRequest|WebClient|FtpWebRequest|Tcp(?:Client|Listener)|UdpClient|Socket|NetworkStream|ClientWebSocket|Dns)\b|\bXml(?:Url|Secure)Resolver\b")),
        ("com", Pattern(@"\bCom(?:Import|Visible)(?:Attribute)?\b|\bMarshal\s*\.\s*(?:GetActiveObject|BindToMoniker|\w*(?:IUnknown|ComObject|NativeVariant|ComInterface)\w*)|\bGetTypeFrom(?:ProgID|CLSID)\b|\bInteropServices\s*\.\s*Com\w*|\bComWrappers\b|\bCo(?:CreateInstance|Initialize)\w*\b|\bOle(?:Initialize|Create|Load|Run)\w*\b\s*\(")),
        ("native", Pattern(@"\b(?:DllImport|LibraryImport)(?:Attribute)?\b|\bNativeLibrary\b|\bunsafe\b")),
        ("code", Pattern(@"\bAssembly\s*\.\s*(?:UnsafeLoad|Load)\w*\b|\bAssemblyLoadContext\b|\bActivator\s*\.\s*CreateInstance\w*\b|\bReflection\s*\.\s*Emit\b|\bDynamicMethod\b|\bdynamic\b")),
        ("file", Pattern(@"\b(?:File|Directory|FileInfo|DirectoryInfo)\s*\.\s*\w+\s*\(|\bnew\s+(?:FileStream|FileInfo|DirectoryInfo)\b")),
    ];

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void ReaderAndWriter_UseNoProcessNetworkComNativeOrFileApi()
    {
        string[] files = [.. SourceScans.EnumerateCSharpFiles(RepositoryReader.Root, "src").Where(IsPptCode)];
        foreach (string expected in new[] { "PptFormat.cs", "PptPresentationLoader.cs", "Ole/OleObjectMapper.cs", "Writer/PptPresentationSaver.cs", "Writer/PptPackageWriter.cs", "Writer/OleWriter.cs", "Writer/ActionWriter.cs" })
        {
            CollectionAssert.Contains(files, "src/PowerSharp/Formats/Ppt/" + expected);
        }

        string[] violations = [.. files.SelectMany(static file => Check(file, File.ReadAllText(Path.Combine(RepositoryReader.Root, file))))];

        Assert.IsEmpty(violations, string.Join('\n', violations));
    }

    [TestMethod]
    [DataRow("var p = Process.Start(\"powerpnt\");", "process")]
    [DataRow("using var p = new Process();", "process")]
    [DataRow("using System.Net.Http;", "network")]
    [DataRow("var s = new Socket(a, b, c);", "network")]
    [DataRow("[ComImport] interface IOleObject { }", "com")]
    [DataRow("var t = Type.GetTypeFromProgID(\"PowerPoint.Application\");", "com")]
    [DataRow("OleRun(unknown);", "com")]
    [DataRow("[DllImport(\"ole32\")] static extern int F();", "native")]
    [DataRow("var a = Assembly.LoadFrom(path);", "code")]
    [DataRow("var o = Activator.CreateInstance(type);", "code")]
    [DataRow("var bytes = File.ReadAllBytes(link);", "file")]
    [DataRow("using var s = new FileStream(link, FileMode.Open);", "file")]
    public void Check_ForbiddenUse_NamesTheRule(string code, string rule)
    {
        string[] violations = [.. Check("A.cs", "int a;\n" + code)];

        Assert.IsTrue(violations.Any(message => message.StartsWith("A.cs:2: " + rule + ":", StringComparison.Ordinal)), string.Join('\n', violations));
    }

    [TestMethod]
    [DataRow("// Process.Start and HttpClient are only named here.")]
    [DataRow("string s = \"File.ReadAllBytes(link)\";")]
    [DataRow("file.Root.AddStream(name); CompoundFile.Create(); OleWriter.Write(frame);")]
    [DataRow("void Process(ReadOnlySpan<byte> record) { }")]
    public void Check_OtherCode_Passes(string code)
    {
        Assert.IsEmpty(Check("A.cs", code));
    }

    private static bool IsPptCode(string path)
    {
        return path.Contains("/Formats/Ppt/", StringComparison.Ordinal);
    }

    private static IEnumerable<string> Check(string path, string text)
    {
        string code = CodeMasker.Mask(text);
        return s_rules.SelectMany(rule => rule.Pattern.Matches(code).Select(match => $"{path}:{CodeMasker.LineOf(text, match.Index)}: {rule.Name}: '{match.Value.Trim()}'"));
    }

    private static Regex Pattern(string pattern)
    {
        return new Regex(pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5));
    }
}
