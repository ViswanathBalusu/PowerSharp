// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Architecture.Tests.Security;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// Reading, editing, writing and analysing a VBA project never runs anything (T33.10.02, FR-VBA-182, TR-VBA-008): the code uses no process, automation, COM, network or
/// native API, generates, compiles or loads no code and opens no file of its own. The names of such APIs do occur in it, as text that the risk rules look for; the rules here
/// are decided with comments and string contents masked, so those are not uses. <see cref="Check_ABadSample_NamesTheRule"/> proves that every rule finds something.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-VBA-182")]
[Requirement("TR-VBA-008")]
public sealed class VbaNoExecutionTests
{
    // What handles a project outside the folder of chapter 33: its part and storage in both formats, the policy of a save, the signatures and the checks.
    private static readonly string[] s_otherFiles =
    [
        "src/PowerSharp/Formats/Ppt/Ole/VbaStorageLocator.cs",
        "src/PowerSharp/Formats/Ppt/Writer/VbaStorageWriter.cs",
        "src/PowerSharp/Formats/Pptx/MacroPolicyApplier.cs",
        "src/PowerSharp/Formats/Pptx/Writer/VbaPartWriter.cs",
        "src/PowerSharp/Security/Signatures/VbaSignatureAdapter.cs",
        "src/PowerSharp/SecurityScanning/Checks/VbaChecks.cs",
    ];

    // One file of each part of the chapter, so that a moved folder does not leave the test with nothing to look at.
    private static readonly string[] s_expected =
        ["VbaProject.cs", "VbaProjectLoader.cs", "Compression/VbaDecompressor.cs", "Dir/DirStreamReader.cs", "Modules/ModuleReader.cs", "Risk/MacroScanner.cs", "Signatures/VbaSignatureVerifier.cs", "Writer/VbaProjectWriter.cs"];

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void VbaCode_UsesNoProcessAutomationNetworkNativeOrCodeGenerationApi()
    {
        string[] files = [.. SourceScans.EnumerateCSharpFiles(RepositoryReader.Root, "src").Where(IsVbaCode)];
        foreach (string expected in s_expected.Select(static file => "src/PowerSharp/Vba/" + file).Concat(s_otherFiles))
        {
            CollectionAssert.Contains(files, expected);
        }

        string[] violations = [.. files.SelectMany(static file => NoExecutionRules.Check(file, File.ReadAllText(Path.Combine(RepositoryReader.Root, file))))];

        Assert.IsEmpty(violations, string.Join('\n', violations));
    }

    [TestMethod]
    [DataRow("Process.Start(module.SourceCode);", "process")]
    [DataRow("var start = new System.Diagnostics.ProcessStartInfo(\"wscript\");", "process")]
    [DataRow("var app = Type.GetTypeFromProgID(\"PowerPoint.Application\");", "com")]
    [DataRow("[ComImport] interface IVBProject { }", "com")]
    [DataRow("object host = Marshal.BindToMoniker(name);", "com")]
    [DataRow("[LibraryImport(\"vbe7\")] static partial int Run();", "native")]
    [DataRow("var assembly = AssemblyBuilder.DefineDynamicAssembly(name, access);", "code")]
    [DataRow("ILGenerator il = method.GetILGenerator();", "code")]
    [DataRow("using System.Reflection.Emit;", "code")]
    [DataRow("var run = Expression.Lambda(body);", "code")]
    [DataRow("dynamic host = project;", "code")]
    [DataRow("using var client = new HttpClient();", "network")]
    [DataRow("File.WriteAllText(path, module.SourceCode);", "file")]
    public void Check_ABadSample_NamesTheRule(string code, string rule)
    {
        string[] violations = [.. NoExecutionRules.Check("src/PowerSharp/Vba/A.cs", "int a;\n" + code)];

        Assert.IsTrue(violations.Any(message => message.StartsWith("src/PowerSharp/Vba/A.cs:2: " + rule + ":", StringComparison.Ordinal)), string.Join('\n', violations));
    }

    [TestMethod]
    [DataRow("new MacroRule(\"Shell\", \"WScript.Shell\", \"Process.Start(\");")]
    [DataRow("// CreateObject(\"MSXML2.XMLHTTP\") downloads; HttpClient is not used.")]
    [DataRow("storage.File.Root.GetStorage(name);")]
    public void Check_TextThatNamesAnApi_Passes(string code)
    {
        Assert.IsEmpty(NoExecutionRules.Check("A.cs", code));
    }

    private static bool IsVbaCode(string path)
    {
        return path.StartsWith("src/PowerSharp/Vba/", StringComparison.Ordinal) || s_otherFiles.Contains(path, StringComparer.Ordinal);
    }
}
