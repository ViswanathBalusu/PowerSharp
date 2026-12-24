// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Architecture.Tests.Security;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// The security scan is static (T40.26.01, FR-ENH-201): the code of <c>PowerSharp.SecurityScanning</c> and the risk classifiers that it uses start no process, use no
/// network, load no assembly, generate no code, activate no COM or OLE object, import no native code and open no file. Comments and string contents are masked, so a name
/// in a message is no use.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-201")]
public sealed class SecurityScannerIsolationTests
{
    private static readonly string[] s_folders = ["src/PowerSharp/SecurityScanning/", "src/PowerSharp/Security/Risk/", "src/PowerSharp/Vba/Risk/"];

    private static readonly (string Name, Regex Pattern)[] s_rules =
    [
        ("process", Pattern(@"\bProcess\s*\.\s*\w|\bnew\s+Process\b|\bProcessStartInfo\b|\bShellExecute\w*|\bCreateProcess\w*")),
        ("network", Pattern(@"\bSystem\s*\.\s*Net\b|\b(?:HttpClient|HttpMessageHandler|SocketsHttpHandler|WebRequest|WebClient|TcpClient|UdpClient|Socket|ClientWebSocket|Dns|IPEndPoint|XmlUrlResolver|IResourceResolver|ResourceResolutionService)\b")),
        ("reflection", Pattern(@"\bSystem\s*\.\s*Reflection\b|\bAssembly\s*\.\s*\w*Load\w*|\bAssemblyLoadContext\b|\bActivator\b|\bType\s*\.\s*GetType\w*|\bDynamicMethod\b|\bdynamic\b")),
        ("com", Pattern(@"\bSystem\s*\.\s*Runtime\s*\.\s*InteropServices\b|\bMarshal\s*\.|\bComImport\w*|\bComWrappers\b|\bCoCreateInstance\w*|\bOle(?:Create|Load|Run|Initialize)\w*\s*\(")),
        ("native", Pattern(@"\bDllImport\w*|\bLibraryImport\w*|\bNativeLibrary\b|\bunsafe\b")),
        ("file", Pattern(@"\b(?:File|Directory)\s*\.\s*\w+|\bnew\s+(?:FileStream|FileInfo|DirectoryInfo)\b")),
    ];

    private static Regex Pattern(string pattern)
    {
        return new Regex(pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5));
    }

    private static IEnumerable<string> Check(string path, string text)
    {
        string code = CodeMasker.Mask(text);
        return s_rules.SelectMany(rule => rule.Pattern.Matches(code).Select(match => $"{path}:{CodeMasker.LineOf(text, match.Index)}: '{match.Value.Trim()}' breaks the {rule.Name} rule of FR-ENH-201."));
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void TheScanner_RunsNothingAndReachesNothing()
    {
        string[] files = [.. SourceScans.EnumerateCSharpFiles(RepositoryReader.Root, "src").Where(static file => s_folders.Any(folder => file.StartsWith(folder, StringComparison.Ordinal)))];
        foreach (string folder in s_folders)
        {
            Assert.IsTrue(files.Any(file => file.StartsWith(folder, StringComparison.Ordinal)), "No file was found in " + folder);
        }

        string[] violations = [.. files.SelectMany(static file => Check(file, File.ReadAllText(Path.Combine(RepositoryReader.Root, file))))];

        Assert.IsEmpty(violations, Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    [DataRow("Process.Start(link);", "process")]
    [DataRow("using System.Net.Http;", "network")]
    [DataRow("var assembly = Assembly.LoadFrom(path);", "reflection")]
    [DataRow("object o = Activator.CreateInstance(type);", "reflection")]
    [DataRow("var t = Type.GetTypeFromProgID(id);", "reflection")]
    [DataRow("Marshal.BindToMoniker(name);", "com")]
    [DataRow("[LibraryImport(library)]", "native")]
    [DataRow("File.ReadAllBytes(path);", "file")]
    public void ABannedApi_IsFound(string code, string rule)
    {
        Assert.Contains("breaks the " + rule + " rule", string.Join('\n', Check("a.cs", code)));
    }

    [TestMethod]
    [DataRow("// Process.Start is never called")]
    [DataRow("const string Message = \"Assembly.Load\";")]
    [DataRow("OleRiskFlags flags = OleRiskClassifier.Classify(data, scope, out _);")]
    public void ANameInACommentOrAString_IsNoUse(string code)
    {
        Assert.IsEmpty(Check("a.cs", code));
    }
}
