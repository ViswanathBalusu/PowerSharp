// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Architecture.Tests.Security;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// The code of media and objects starts no process, opens no network connection, loads no code and activates no COM or OLE object (T15.20.03,
/// spec 15 section 8, spec 00 section 6). The rules are decided on the sources, with comments and string contents masked. That extraction
/// streams a payload without reading it whole is proved by blob read counters in PowerSharp.Tests (MediaExtractionStreamTests).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-301")]
public sealed class MediaObjectSafetyTests
{
    private static readonly string[] s_folders =
    [
        "src/PowerSharp/Media", "src/PowerSharp/Objects", "src/PowerSharp/Formats/InkML", "src/PowerSharp/Formats/Ole",
        "src/PowerSharp/Formats/Pptx/Media", "src/PowerSharp/Formats/Pptx/Objects", "src/PowerSharp/Agent/Operations/Media",
        "src/PowerSharp/Agent/Operations/Objects", "src/PowerSharp/Agent/Lint/Media", "src/PowerSharp.Rendering/Scene/Objects",
    ];

    private static readonly (string Name, Regex Pattern)[] s_rules =
    [
        ("process", Pattern(@"\bnew\s+Process\b|\bProcess\s*\.\s*(?:Start|GetCurrentProcess|GetProcesses|GetProcessById|GetProcessesByName)\b|\bProcessStartInfo\b|\bShellExecute\w*\b|\bCreateProcess\w*\b")),
        ("network", Pattern(@"\bSystem\s*\.\s*Net\s*\.\s*(?:Http|Sockets|Mail|NetworkInformation|WebSockets)\b|\b(?:HttpClient|HttpWebRequest|WebRequest|WebClient|TcpClient|UdpClient|Socket|NetworkStream|ClientWebSocket|Dns)\b|\bXmlUrlResolver\b")),
        ("com-or-ole", Pattern(@"\bComImport(?:Attribute)?\b|\bMarshal\s*\.\s*(?:GetActiveObject|BindToMoniker|GetObjectForIUnknown|ReleaseComObject)\b|\bType\s*\.\s*GetTypeFrom(?:ProgID|CLSID)\b|\bComWrappers\b|\bCoCreateInstance\w*\b|\bOleCreate\w*\b|\bMicrosoft\s*\.\s*Office\b")),
        ("dynamic-loading", Pattern(@"\bDllImport(?:Attribute)?\b|\bLibraryImport(?:Attribute)?\b|\bNativeLibrary\b|\bAssembly\s*\.\s*(?:Load|LoadFrom|LoadFile|UnsafeLoadFrom)\w*\b|\bAssemblyLoadContext\b|\bActivator\s*\.\s*CreateInstance(?:From)?\b|\bSystem\s*\.\s*Reflection\s*\.\s*Emit\b")),
    ];

    private static Regex Pattern(string pattern)
    {
        return new Regex(pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5));
    }

    private static List<string> Check(string path, string text)
    {
        string code = CodeMasker.Mask(text);
        return [.. s_rules.SelectMany(rule => rule.Pattern.Matches(code).Select(match => $"{path}:{CodeMasker.LineOf(text, match.Index)}: '{match.Value.Trim()}' breaks the {rule.Name} rule."))];
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void MediaAndObjectSources_StartNoProcessUseNoNetworkComOrDynamicLoading()
    {
        List<string> violations = [];
        foreach (string folder in s_folders)
        {
            string[] files = [.. SourceScans.EnumerateCSharpFiles(RepositoryReader.Root, folder)];
            Assert.IsNotEmpty(files, "No file in " + folder + "; the scan would pass without checking it.");
            foreach (string file in files)
            {
                violations.AddRange(Check(file, File.ReadAllText(Path.Combine(RepositoryReader.Root, file))));
            }
        }

        Assert.IsEmpty(violations, Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    [DataRow("var p = Process.Start(path);", "process")]
    [DataRow("var c = new HttpClient();", "network")]
    [DataRow("var t = Type.GetTypeFromProgID(progId);", "com-or-ole")]
    [DataRow("var a = Assembly.LoadFrom(path);", "dynamic-loading")]
    public void Check_AForbiddenUse_NamesTheRule(string code, string rule)
    {
        List<string> violations = Check("x.cs", code);

        Assert.IsTrue(violations.Any(message => message.Contains("breaks the " + rule + " rule", StringComparison.Ordinal)), code);
    }

    [TestMethod]
    public void Check_CommentsAndStrings_Pass()
    {
        Assert.IsEmpty(Check("x.cs", "// Never Process.Start.\nstring s = \"HttpClient\";"));
    }
}
