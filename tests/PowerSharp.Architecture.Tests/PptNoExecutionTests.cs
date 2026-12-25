// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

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

        string[] violations = [.. files.SelectMany(static file => NoExecutionRules.Check(file, File.ReadAllText(Path.Combine(RepositoryReader.Root, file))))];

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
        string[] violations = [.. NoExecutionRules.Check("A.cs", "int a;\n" + code)];

        Assert.IsTrue(violations.Any(message => message.StartsWith("A.cs:2: " + rule + ":", StringComparison.Ordinal)), string.Join('\n', violations));
    }

    [TestMethod]
    [DataRow("// Process.Start and HttpClient are only named here.")]
    [DataRow("string s = \"File.ReadAllBytes(link)\";")]
    [DataRow("file.Root.AddStream(name); CompoundFile.Create(); OleWriter.Write(frame);")]
    [DataRow("void Process(ReadOnlySpan<byte> record) { }")]
    public void Check_OtherCode_Passes(string code)
    {
        Assert.IsEmpty(NoExecutionRules.Check("A.cs", code));
    }

    private static bool IsPptCode(string path)
    {
        return path.Contains("/Formats/Ppt/", StringComparison.Ordinal);
    }
}
