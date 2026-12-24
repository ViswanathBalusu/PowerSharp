// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Commands;
using PowerSharp.Eng.Release;

namespace PowerSharp.Eng.Tests.Release;

[TestClass]
public sealed class ReleaseNotesTests
{
    private const string Diff = """
        diff --git a/src/PowerSharp/PublicAPI.Shipped.txt b/src/PowerSharp/PublicAPI.Shipped.txt
        --- a/src/PowerSharp/PublicAPI.Shipped.txt
        +++ b/src/PowerSharp/PublicAPI.Shipped.txt
        @@ -1,2 +1 @@
        -PowerSharp.Gone() -> void
        -PowerSharp.Moved() -> void
        +PowerSharp.Moved() -> void
        diff --git a/src/PowerSharp.Text/PublicAPI.Unshipped.txt b/src/PowerSharp.Text/PublicAPI.Unshipped.txt
        +*REMOVED*PowerSharp.Text.Old() -> int
        +PowerSharp.Text.New() -> int
        diff --git a/src/PowerSharp.Ai/CompatibilitySuppressions.xml b/src/PowerSharp.Ai/CompatibilitySuppressions.xml
        +    <DiagnosticId>CP0002</DiagnosticId>
        +    <Target>M:PowerSharp.Ai.X</Target>
        """;

    [TestMethod]
    public void BreakingChanges_FromBaselinesAndSuppressions()
    {
        string[] expected =
        [
            "PowerSharp.Ai: suppressed package validation CP0002 for `M:PowerSharp.Ai.X`",
            "PowerSharp.Text: removed `PowerSharp.Text.Old() -> int`",
            "PowerSharp: removed `PowerSharp.Gone() -> void`",
        ];

        CollectionAssert.AreEquivalent(expected, ReleaseNotes.BreakingChanges(Diff).ToArray());
    }

    [TestMethod]
    public void Render_GroupsByEpicAndStatesSigning()
    {
        PullRequest[] requests =
        [
            new(7, "T13.01.02: Tables"),
            new(8, "E02, E36: Release"),
            new(9, "Fix a typo, thanks @someone"),
        ];

        string notes = ReleaseNotes.Render(requests, [], signed: false, new Dictionary<string, string> { ["E13"] = "Tables" });

        Assert.Contains("**unsigned**", notes);
        Assert.Contains("None reported", notes);
        Assert.Contains("## E02\n\n- E02, E36: Release (#8)", notes);
        Assert.Contains("## E13: Tables\n\n- T13.01.02: Tables (#7)", notes);
        Assert.Contains("## Other changes\n\n- Fix a typo, thanks `@someone` (#9)", notes);
        Assert.IsFalse(ReleaseNotes.Render(requests, [], signed: true, new Dictionary<string, string>()).Contains("unsigned", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Command_ReadsSubjectsAndDiffFromGit()
    {
        using StringWriter output = new();
        using StringWriter error = new();
        ReleaseNotesCommand command = new((_, arguments) => arguments[0] == "log" ? "T02.08.08: Notes\n" : Diff);

        Assert.AreEqual(0, command.Run(["v1.0.0", "v1.1.0", "--repository", "missing-folder"], output, error));
        Assert.Contains("- T02.08.08: Notes", output.ToString());
        Assert.Contains("PowerSharp.Gone()", output.ToString());
    }

    [TestMethod]
    public void Command_ReadsAPullRequestFile()
    {
        string folder = Directory.CreateTempSubdirectory("powersharp-notes").FullName;
        try
        {
            string requests = Path.Combine(folder, "requests.json");
            string diff = Path.Combine(folder, "api.diff");
            File.WriteAllText(requests, """[{"number":3,"title":"T01.01.01: Start"}]""");
            File.WriteAllText(diff, string.Empty);
            using StringWriter output = new();
            using StringWriter error = new();

            int exit = new ReleaseNotesCommand((_, _) => throw new InvalidOperationException("no git")).Run(
                ["a", "b", "--repository", folder, "--pull-requests", requests, "--api-diff", diff], output, error);

            Assert.AreEqual(0, exit);
            Assert.Contains("- T01.01.01: Start (#3)", output.ToString());
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
