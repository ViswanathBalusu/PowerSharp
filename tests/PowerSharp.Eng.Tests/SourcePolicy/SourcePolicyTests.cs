// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.SourcePolicy;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.SourcePolicy;

/// <summary>
/// T02.01.07 and TR-PLT-005: the source-policy check reports <c>unsafe</c> code without a <c>// SAFETY:</c> comment
/// (FR-PLT-027) and OS-branch APIs outside the allowed files (FR-PLT-013). Each rule has fixture sources for the
/// violation, the accepted form and the places where the lexer must not look (comments and string literals).
/// </summary>
[TestClass]
public sealed class SourcePolicyTests
{
    private const string AllowedFile = "src/PowerSharp.Text/Fonts/Discovery/SystemFontFolders.cs";
    private const string OtherFile = "src/PowerSharp/Other.cs";

    private static List<SourceFinding> Check(string source, string path = OtherFile)
    {
        SourcePolicySettings policy = new(Path.GetTempPath(), [AllowedFile]);
        return [.. new SourcePolicyChecker(policy).CheckText(path, source)];
    }

    private static void AssertFindings(IReadOnlyList<SourceFinding> findings, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, findings.Select(static finding => finding.ToString()).ToArray(), string.Join(Environment.NewLine, findings));
    }

    private static string UnsafeAt(int line)
    {
        return $"{OtherFile}:{line}: unsafe block without // SAFETY: comment";
    }

    private static string OsAt(int line)
    {
        return $"{OtherFile}:{line}: OS branch outside allowed files";
    }

    // ----- unsafe: with and without the SAFETY comment -----

    [TestMethod]
    public void UnsafeBlock_WithSafetyCommentOnThePrecedingLine_IsAccepted()
    {
        const string Source = """
            class C
            {
                void M(byte[] data)
                {
                    // SAFETY: index is checked against data.Length above.
                    unsafe
                    {
                        fixed (byte* p = data) { }
                    }
                }
            }
            """;

        AssertFindings(Check(Source));
    }

    [TestMethod]
    public void UnsafeBlock_WithoutSafetyComment_IsReportedWithFileAndLine()
    {
        const string Source = """
            class C
            {
                void M(byte[] data)
                {
                    unsafe
                    {
                        fixed (byte* p = data) { }
                    }
                }
            }
            """;

        AssertFindings(Check(Source), UnsafeAt(5));
    }

    [TestMethod]
    public void UnsafeMember_WithoutSafetyComment_IsReported()
    {
        const string Source = """
            public static class C
            {
                public static unsafe int First(int* p) => *p;
            }
            """;

        AssertFindings(Check(Source), UnsafeAt(3));
    }

    [TestMethod]
    public void UnsafeMember_WithSafetyCommentAboveTheModifiers_IsAccepted()
    {
        const string Source = """
            public static class C
            {
                // SAFETY: p points to at least one element; callers pass a pinned span.
                public static unsafe int First(int* p) => *p;
            }
            """;

        AssertFindings(Check(Source));
    }

    [TestMethod]
    public void UnsafeType_NeedsTheCommentToo()
    {
        const string Source = """
            // SAFETY: the buffer is owned by this struct and freed in Dispose.
            internal unsafe struct Buffer
            {
                public byte* Data;
            }

            internal unsafe class Other
            {
            }
            """;

        AssertFindings(Check(Source), UnsafeAt(7));
    }

    [TestMethod]
    public void SafetyComment_MayBeAMultiLineBlockOfLineComments()
    {
        const string Source = """
            class C
            {
                // SAFETY: the loop bound is length - 1 and the pointer is advanced
                // at most length - 1 times, so every dereference stays inside the
                // pinned array.
                unsafe void M() { }
            }
            """;

        AssertFindings(Check(Source));
    }

    [TestMethod]
    public void SafetyComment_MayPrecedeOrFollowTheAttributesOfTheMember()
    {
        const string Source = """
            class C
            {
                // SAFETY: argument is validated by the caller.
                [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
                [System.Diagnostics.CodeAnalysis.SuppressMessage("a", "b")]
                public unsafe void Before() { }

                [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
                // SAFETY: argument is validated by the caller.
                public unsafe void Between() { }

                [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
                public unsafe void Missing() { }
            }
            """;

        AssertFindings(Check(Source), UnsafeAt(13));
    }

    [TestMethod]
    public void SafetyComment_MustBeImmediatelyBeforeTheUnsafeCode()
    {
        const string Source = """
            class C
            {
                // SAFETY: stated too far away.

                unsafe void BlankLineBetween() { }

                // SAFETY: stated for a different member.
                void Other() { }
                unsafe void CommentBelongsToOtherMember() { }

                unsafe void TrailingComment() { } // SAFETY: after the code does not count.

                // Just a comment about the code.
                unsafe void WrongComment() { }

                /* SAFETY: a block comment does not count. */
                unsafe void BlockComment() { }

                /// SAFETY: a documentation comment does not count.
                unsafe void DocComment() { }
            }
            """;

        AssertFindings(Check(Source), UnsafeAt(5), UnsafeAt(9), UnsafeAt(11), UnsafeAt(14), UnsafeAt(17), UnsafeAt(20));
    }

    [TestMethod]
    public void SafetyComment_IsMatchedCaseSensitivelyAfterTheSlashes()
    {
        const string Source = """
            class C
            {
                //SAFETY: no space after the slashes is fine.
                unsafe void A() { }

                //   SAFETY: extra spaces are fine.
                unsafe void B() { }

                // safety: lower case is not the required marker.
                unsafe void C() { }

                // SAFETY without a colon is not the marker.
                unsafe void D() { }
            }
            """;

        AssertFindings(Check(Source), UnsafeAt(10), UnsafeAt(13));
    }

    [TestMethod]
    public void UnsafeModifiersOnSeveralLines_AreTreatedAsOneDeclaration()
    {
        const string Source = """
            class C
            {
                // SAFETY: bounds checked by the caller.
                public static
                    unsafe
                    void M() { }
            }
            """;

        AssertFindings(Check(Source));
    }

    [TestMethod]
    public void UnsafeInsideLocalFunctionAndLambda_NeedItsOwnComment()
    {
        const string Source = """
            class C
            {
                void M()
                {
                    // SAFETY: the local function only reads inside the span.
                    unsafe void Local() { }

                    unsafe void Bad() { }
                }
            }
            """;

        AssertFindings(Check(Source), UnsafeAt(8));
    }

    // ----- places where the lexer must not look -----

    [TestMethod]
    public void UnsafeInsideRegularStringLiteral_IsNotAFinding()
    {
        const string Source = """
            class C
            {
                const string A = "unsafe { }";
                const string B = "an \"unsafe\" word and OperatingSystem.IsWindows()";
                const char Quote = '"';
                const string C = "after a quote char unsafe";
            }
            """;

        AssertFindings(Check(Source));
    }

    [TestMethod]
    public void UnsafeInsideVerbatimStringLiteral_IsNotAFinding()
    {
        string source = "class C\n{\n    const string A = @\"a \"\"quoted\"\" unsafe\nacross lines OperatingSystem.IsLinux()\";\n}\n";

        AssertFindings(Check(source));
    }

    [TestMethod]
    public void UnsafeInsideRawStringLiteral_IsNotAFinding()
    {
        string source = "class C\n{\n    const string A = \"\"\"\n        unsafe { \"quoted\" \"\" }\n        OperatingSystem.IsMacOS()\n        \"\"\";\n    const string B = \"\"\"\"\n        \"\"\" unsafe inside four-quote raw string\n        \"\"\"\";\n}\n";

        AssertFindings(Check(source));
    }

    [TestMethod]
    public void UnsafeInsideTheTextOfInterpolatedStrings_IsNotAFinding()
    {
        string source = "class C\n{\n    string M(int x) => $\"unsafe {x} OperatingSystem.IsWindows() {{unsafe}} {x:D3} unsafe\";\n    string N(int x) => $@\"unsafe {x}\nunsafe\";\n    string O(int x) => $$\"\"\"\n        unsafe {x} {{x}} {{{x}}}\n        \"\"\";\n}\n";

        AssertFindings(Check(source));
    }

    [TestMethod]
    public void CodeInsideInterpolationHoles_IsStillChecked()
    {
        string source = "class C\n{\n    string M() => $\"os: {OperatingSystem.IsWindows()} {(true ? \"a\" : \"b\")}\";\n    string N() => $\"{(System.Runtime.InteropServices.RuntimeInformation.OSDescription)}\";\n    string O() => $\"{\"OperatingSystem.IsLinux()\"}\";\n}\n";

        AssertFindings(Check(source), OsAt(3), OsAt(4));
    }

    [TestMethod]
    public void UnsafeInsideComments_IsNotAFinding()
    {
        const string Source = """
            // unsafe in a line comment
            /* unsafe in a block comment
               OperatingSystem.IsWindows()
               unsafe */
            /// <summary>unsafe in documentation OperatingSystem.IsLinux()</summary>
            class C
            {
                int x; // trailing unsafe comment
            }
            """;

        AssertFindings(Check(Source));
    }

    [TestMethod]
    public void UnsafeInsidePreprocessorLines_IsNotAFinding()
    {
        const string Source = """
            #region unsafe helpers
            #pragma warning disable CS0618 // unsafe
            class C
            {
            }
            #endregion
            """;

        AssertFindings(Check(Source));
    }

    [TestMethod]
    public void IdentifiersThatContainUnsafe_AreNotTheKeyword()
    {
        const string Source = """
            class C
            {
                bool IsUnsafe;
                int unsafeCount;
                int @unsafe;
                void unsafe_() { }
                string M() => nameof(IsUnsafe);
            }
            """;

        AssertFindings(Check(Source));
    }

    [TestMethod]
    public void CodeAfterAStringWithEscapedQuotes_IsStillChecked()
    {
        const string Source = """
            class C
            {
                string s = "a \" b \\"; unsafe void M() { }
            }
            """;

        AssertFindings(Check(Source), UnsafeAt(3));
    }

    // ----- OS branches -----

    [TestMethod]
    [DataRow("OperatingSystem.IsWindows()")]
    [DataRow("OperatingSystem.IsLinux()")]
    [DataRow("OperatingSystem.IsMacOS()")]
    [DataRow("OperatingSystem.IsBrowser()")]
    [DataRow("OperatingSystem.IsOSPlatform(\"linux\")")]
    [DataRow("OperatingSystem.IsWindowsVersionAtLeast(10)")]
    [DataRow("System.OperatingSystem.IsAndroid()")]
    [DataRow("global::System.OperatingSystem.IsFreeBSD()")]
    [DataRow("System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(OSPlatform.Windows)")]
    [DataRow("RuntimeInformation.IsOSPlatform(OSPlatform.Linux)")]
    [DataRow("RuntimeInformation.OSDescription.Length > 0")]
    public void OsBranchApi_OutsideTheAllowedFiles_IsReported(string expression)
    {
        string source = "class C\n{\n    bool M() => " + expression + ";\n}\n";

        AssertFindings(Check(source), OsAt(3));
    }

    [TestMethod]
    [DataRow("OperatingSystem.IsWindows()")]
    [DataRow("RuntimeInformation.IsOSPlatform(OSPlatform.Windows)")]
    [DataRow("RuntimeInformation.OSDescription.Length > 0")]
    public void OsBranchApi_InAnAllowedFile_IsAccepted(string expression)
    {
        string source = "class C\n{\n    bool M() => " + expression + ";\n}\n";

        AssertFindings(Check(source, AllowedFile));
    }

    [TestMethod]
    public void OsBranchApi_AllowanceIsPerFile()
    {
        const string Source = "class C\n{\n    bool M() => OperatingSystem.IsWindows();\n}\n";

        AssertFindings(Check(Source, AllowedFile));
        AssertFindings(Check(Source, "src/PowerSharp.Text/Fonts/Discovery/SystemFontFolders.cs.bak"), "src/PowerSharp.Text/Fonts/Discovery/SystemFontFolders.cs.bak:3: OS branch outside allowed files");
        AssertFindings(Check(Source, "src/PowerSharp.Text/Fonts/Other.cs"), "src/PowerSharp.Text/Fonts/Other.cs:3: OS branch outside allowed files");
    }

    [TestMethod]
    public void UnsafeRule_AppliesInAnAllowedFileToo()
    {
        const string Source = "class C\n{\n    unsafe void M() { }\n    bool B() => OperatingSystem.IsLinux();\n}\n";

        AssertFindings(Check(Source, AllowedFile), $"{AllowedFile}:3: unsafe block without // SAFETY: comment");
    }

    [TestMethod]
    [DataRow("RuntimeInformation.ProcessArchitecture")]
    [DataRow("RuntimeInformation.FrameworkDescription")]
    [DataRow("RuntimeInformation.OSArchitecture")]
    [DataRow("Environment.OSVersion")]
    [DataRow("OperatingSystem.Version")]
    [DataRow("MyOperatingSystem.IsWindows()")]
    [DataRow("Other.OperatingSystemIsWindows()")]
    [DataRow("\"OperatingSystem.IsWindows()\"")]
    public void OtherApis_AreNotOsBranches(string expression)
    {
        string source = "class C\n{\n    object M() => " + expression + ";\n}\n";

        AssertFindings(Check(source));
    }

    [TestMethod]
    public void UsingStaticOfTheOsTypes_IsReportedBecauseItHidesTheCalls()
    {
        const string Source = """
            using static System.OperatingSystem;
            using static System.Math;
            using System.Runtime.InteropServices;

            class C
            {
                bool M() => IsWindows();
            }
            """;

        AssertFindings(Check(Source), OsAt(1));
    }

    [TestMethod]
    public void FindingsAreReportedInLineOrder()
    {
        const string Source = """
            class C
            {
                bool A() => OperatingSystem.IsWindows();
                unsafe void B() { }
                bool C() => RuntimeInformation.OSDescription != null;
            }
            """;

        AssertFindings(Check(Source), OsAt(3), UnsafeAt(4), OsAt(5));
    }

    [TestMethod]
    public void CarriageReturnLineEndings_GiveTheSameLines()
    {
        const string Source = "class C\r\n{\r\n    // SAFETY: ok\r\n    unsafe void A() { }\r\n    unsafe void B() { }\r\n}\r\n";

        AssertFindings(Check(Source), UnsafeAt(5));
    }

    [TestMethod]
    public void EmptyAndMalformedSources_DoNotThrow()
    {
        AssertFindings(Check(string.Empty));
        AssertFindings(Check("\"unterminated string unsafe"));
        AssertFindings(Check("/* unterminated comment unsafe"));
        AssertFindings(Check("$\"{ unterminated hole"));
        AssertFindings(Check("\"\"\"unterminated raw unsafe"));
        AssertFindings(Check("'"));
    }

    // ----- policy file and tree walking -----

    [TestMethod]
    public void RealPolicyFile_ListsTheAllowedAreasOfFrPlt013()
    {
        var policy = SourcePolicySettings.Load(RepoPaths.Combine("eng", "source-policy.json"));

        Assert.AreEqual(Path.GetFullPath(RepoPaths.Root), policy.RootDirectory);
        Assert.HasCount(7, policy.OsBranchAllowedFiles);
        Assert.IsTrue(policy.OsBranchAllowedFiles.Contains("src/PowerSharp.Mcp/Sandbox/OpenedFile.cs"), "final path of an opened file in the sandbox");
        Assert.IsTrue(policy.OsBranchAllowedFiles.Contains("src/PowerSharp.Rendering.Native/Loading/ProbePlan.cs"), "native library probing");
        Assert.IsTrue(policy.OsBranchAllowedFiles.Contains("src/PowerSharp/Loading/SourceFileStream.cs"), "path of the open source file");
        Assert.IsTrue(policy.OsBranchAllowedFiles.Contains("src/PowerSharp.Rendering/Export/DirectoryExportOutput.cs"), "export directory path comparison");
        Assert.IsTrue(policy.OsBranchAllowedFiles.Any(static path => path.Contains("Fonts/Discovery", StringComparison.Ordinal)), "font-discovery defaults");
        Assert.IsTrue(policy.OsBranchAllowedFiles.Any(static path => path.Contains("TemporaryDirectory", StringComparison.Ordinal)), "temporary-directory defaults");
        Assert.IsTrue(policy.OsBranchAllowedFiles.Contains("src/PowerSharp.Primitives/Threading/ParallelismPolicy.cs"), "parallelism policy");
        foreach (string path in policy.OsBranchAllowedFiles)
        {
            Assert.IsTrue(path.StartsWith("src/", StringComparison.Ordinal) && path.EndsWith(".cs", StringComparison.Ordinal), path + " must be a library source file");
        }
    }

    [TestMethod]
    [DataRow("{ \"version\": 2 }")]
    [DataRow("{ }")]
    [DataRow("[ ]")]
    [DataRow("{ \"version\": 1, \"osBranchAllowedFiles\": {} }")]
    [DataRow("{ \"version\": 1, \"osBranchAllowedFiles\": [ { \"reason\": \"no path\" } ] }")]
    [DataRow("{ \"version\": 1, \"osBranchAllowedFiles\": [ { \"path\": \"src\\\\A.cs\" } ] }")]
    [DataRow("{ \"version\": 1, \"osBranchAllowedFiles\": [ { \"path\": \"/src/A.cs\" } ] }")]
    [DataRow("{ \"version\": 1, \"osBranchAllowedFiles\": [ { \"path\": \"../A.cs\" } ] }")]
    [DataRow("not json")]
    public void InvalidPolicyFile_IsRejected(string json)
    {
        using TempTree tree = new();
        string policy = tree.Write("eng/source-policy.json", json);

        Assert.ThrowsExactly<SourcePolicyException>(() => SourcePolicySettings.Load(policy));
    }

    [TestMethod]
    public void CheckPaths_WalksDirectoriesSkipsBuildOutputAndReportsRelativePaths()
    {
        using var tree = TempTree.WithPolicy();
        tree.Write("src/A/Good.cs", "class G { }\n");
        tree.Write("src/A/Bad.cs", "class B\n{\n    unsafe void M() { }\n}\n");
        tree.Write("src/A/obj/Generated.cs", "unsafe class Generated { }\n");
        tree.Write("src/A/bin/Debug/Skipped.cs", "unsafe class Skipped { }\n");
        tree.Write("src/B/Os.cs", "class O { bool M() => OperatingSystem.IsWindows(); }\n");
        tree.Write("src/A/readme.txt", "unsafe\n");

        SourcePolicyReport report = new SourcePolicyChecker(SourcePolicySettings.Load(tree.Path("eng/source-policy.json"))).CheckPaths([tree.Path("src")]);

        Assert.AreEqual(3, report.FilesChecked);
        AssertFindingsRaw(report.Findings, "src/A/Bad.cs:3: unsafe block without // SAFETY: comment", "src/B/Os.cs:1: OS branch outside allowed files");
    }

    [TestMethod]
    public void CheckPaths_AllowsTheFilesOfThePolicy()
    {
        using var tree = TempTree.WithPolicy("src/B/Os.cs");
        tree.Write("src/B/Os.cs", "class O { bool M() => OperatingSystem.IsWindows(); }\n");

        SourcePolicyReport report = new SourcePolicyChecker(SourcePolicySettings.Load(tree.Path("eng/source-policy.json"))).CheckPaths([tree.Path("src")]);

        Assert.AreEqual(1, report.FilesChecked);
        Assert.IsEmpty(report.Findings);
    }

    [TestMethod]
    public void CheckPaths_AcceptsFilesAndIgnoresMissingPaths()
    {
        using var tree = TempTree.WithPolicy();
        tree.Write("src/A/Bad.cs", "unsafe class B { }\n");

        SourcePolicyReport report = new SourcePolicyChecker(SourcePolicySettings.Load(tree.Path("eng/source-policy.json")))
            .CheckPaths([tree.Path("src/A/Bad.cs"), tree.Path("src/A/Bad.cs"), tree.Path("src/Missing")]);

        Assert.AreEqual(1, report.FilesChecked, "a file named twice is checked once");
        Assert.HasCount(1, report.Findings);
    }

    // ----- the command -----

    [TestMethod]
    public void Command_ExitsWithOneAndPrintsFileLineMessageWhenThereAreFindings()
    {
        using var tree = TempTree.WithPolicy();
        tree.Write("src/A/Bad.cs", "class B\n{\n    unsafe void M() { }\n    bool N() => OperatingSystem.IsLinux();\n}\n");

        (int exitCode, string output, string error) = RunInProcess("check-sources", tree.Path("src"), "--policy", tree.Path("eng/source-policy.json"));

        Assert.AreEqual(1, exitCode, error);
        StringAssert.Contains(output, "src/A/Bad.cs:3: unsafe block without // SAFETY: comment", StringComparison.Ordinal);
        StringAssert.Contains(output, "src/A/Bad.cs:4: OS branch outside allowed files", StringComparison.Ordinal);
        StringAssert.Contains(output, "1 files checked, 2 findings", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Command_ExitsWithZeroOnACleanTree()
    {
        using var tree = TempTree.WithPolicy();
        tree.Write("src/A/Good.cs", "class G\n{\n    // SAFETY: nothing to check.\n    unsafe void M() { }\n}\n");

        (int exitCode, string output, string error) = RunInProcess("check-sources", tree.Path("src"), "--policy", tree.Path("eng/source-policy.json"));

        Assert.AreEqual(0, exitCode, output + error);
        StringAssert.Contains(output, "1 files checked, 0 findings", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Command_WorksOnAMissingOrEmptySrcTree()
    {
        using var tree = TempTree.WithPolicy();

        (int missingExit, string missingOutput, string missingError) = RunInProcess("check-sources", tree.Path("src"), "--policy", tree.Path("eng/source-policy.json"));
        Assert.AreEqual(0, missingExit, missingOutput + missingError);
        StringAssert.Contains(missingOutput, "0 files checked, 0 findings", StringComparison.Ordinal);

        Directory.CreateDirectory(tree.Path("src"));
        File.WriteAllText(tree.Path("src/Directory.Build.props"), "<Project />");
        (int emptyExit, string emptyOutput, string emptyError) = RunInProcess("check-sources", tree.Path("src"), "--policy", tree.Path("eng/source-policy.json"));
        Assert.AreEqual(0, emptyExit, emptyOutput + emptyError);
        StringAssert.Contains(emptyOutput, "0 files checked, 0 findings", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Command_ChecksSrcByDefaultFromTheCurrentDirectory()
    {
        using var tree = TempTree.WithPolicy();
        tree.Write("src/A/Bad.cs", "unsafe class B { }\n");

        ProcessResult result = RunTool(tree.Root, "check-sources");

        Assert.AreEqual(1, result.ExitCode, result.AllOutput);
        StringAssert.Contains(result.StandardOutput, "src/A/Bad.cs:1: unsafe block without // SAFETY: comment", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Command_RunAsAProcess_ReturnsZeroForAMissingSrcAndOneForFindings()
    {
        using var tree = TempTree.WithPolicy();

        ProcessResult missing = RunTool(tree.Root, "check-sources", "src");
        Assert.AreEqual(0, missing.ExitCode, missing.AllOutput);

        tree.Write("src/A/Bad.cs", "class B\n{\n    unsafe void M() { }\n}\n");
        ProcessResult findings = RunTool(tree.Root, "check-sources", "src");
        Assert.AreEqual(1, findings.ExitCode, findings.AllOutput);
        StringAssert.Contains(findings.StandardOutput, "src/A/Bad.cs:3: unsafe block without // SAFETY: comment", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Command_FailsWithUsageErrorWhenThePolicyIsMissingOrBroken()
    {
        using TempTree tree = new();

        (int noPolicyExit, _, string noPolicyError) = RunInProcess("check-sources", tree.Path("src"), "--policy", tree.Path("eng/source-policy.json"));
        Assert.AreEqual(2, noPolicyExit);
        StringAssert.Contains(noPolicyError, "not found", StringComparison.Ordinal);

        tree.Write("eng/source-policy.json", "{ \"version\": 7 }");
        (int brokenExit, _, string brokenError) = RunInProcess("check-sources", tree.Path("src"), "--policy", tree.Path("eng/source-policy.json"));
        Assert.AreEqual(2, brokenExit);
        StringAssert.Contains(brokenError, "version", StringComparison.Ordinal);

        (int optionExit, _, string optionError) = RunInProcess("check-sources", "--bogus");
        Assert.AreEqual(2, optionExit);
        StringAssert.Contains(optionError, "unknown option", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Command_PassesOnTheRealSrcTree()
    {
        (int exitCode, string output, string error) = RunInProcess("check-sources", RepoPaths.Combine("src"), "--policy", RepoPaths.Combine("eng", "source-policy.json"));

        Assert.AreEqual(0, exitCode, "the library sources of the repository violate the source policy:" + Environment.NewLine + output + error);
    }

    private static void AssertFindingsRaw(IReadOnlyList<SourceFinding> findings, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, findings.Select(static finding => finding.ToString()).ToArray(), string.Join(Environment.NewLine, findings));
    }

    private static (int ExitCode, string Output, string Error) RunInProcess(params string[] arguments)
    {
        using StringWriter output = new();
        using StringWriter error = new();
        int exitCode = CommandDispatcher.CreateDefault().Run(arguments, output, error);
        return (exitCode, output.ToString(), error.ToString());
    }

    private static ProcessResult RunTool(string workingDirectory, params string[] arguments)
    {
        string tool = Path.Combine(AppContext.BaseDirectory, "powersharp-eng.dll");
        Assert.IsTrue(File.Exists(tool), "powersharp-eng.dll is copied next to the tests by the project reference: " + tool);
        return ProcessRunner.Dotnet([tool, .. arguments], workingDirectory);
    }

    /// <summary>A temporary folder tree that looks like a repository root.</summary>
    private sealed class TempTree : IDisposable
    {
        public TempTree()
        {
            Root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "psharp-src-" + Guid.NewGuid().ToString("N")[..12]);
            Directory.CreateDirectory(Root);
        }

        public string Root { get; }

        public static TempTree WithPolicy(params string[] allowedFiles)
        {
            TempTree tree = new();
            string entries = string.Join(", ", allowedFiles.Select(static file => "{ \"path\": \"" + file + "\", \"reason\": \"test\" }"));
            tree.Write("eng/source-policy.json", "{ \"version\": 1, \"osBranchAllowedFiles\": [ " + entries + " ] }");
            return tree;
        }

        public string Path(string relative)
        {
            return System.IO.Path.Combine(Root, relative.Replace('/', System.IO.Path.DirectorySeparatorChar));
        }

        public string Write(string relative, string content)
        {
            string path = Path(relative);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
            return path;
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (IOException)
            {
                // A leftover temporary folder does not fail a test.
            }
            catch (UnauthorizedAccessException)
            {
                // Same.
            }
        }
    }
}
