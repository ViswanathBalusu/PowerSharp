using PowerSharp.SpecTool;

namespace PowerSharp.Tools.Tests;

/// <summary>
/// A temporary repository built from Fixtures/Valid with an optional overlay folder copied on top, so each rule
/// fixture only holds the files it changes.
/// </summary>
internal sealed class FixtureRepository : IDisposable
{
    private FixtureRepository(string root)
    {
        Root = root;
    }

    public string Root { get; }

    public string BacklogDirectory => Path.Combine(Root, "docs", "backlog");

    public static FixtureRepository Create(string? overlay = null)
    {
        string fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        string root = Path.Combine(Path.GetTempPath(), "powersharp-spectool-tests", Guid.NewGuid().ToString("N"));
        CopyDirectory(Path.Combine(fixtures, "Valid"), root);
        if (overlay is not null)
        {
            CopyDirectory(Path.Combine(fixtures, overlay), root);
        }

        return new FixtureRepository(root);
    }

    public CliResult Run(params string[] args)
    {
        using StringWriter output = new() { NewLine = "\n" };
        using StringWriter error = new() { NewLine = "\n" };
        int exitCode = Cli.Run(["--root", Root, .. args], output, error, Root);
        return new CliResult(exitCode, output.ToString(), error.ToString());
    }

    public string ReadText(string relativePath)
    {
        return File.ReadAllText(Path.Combine(Root, relativePath));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // Best effort: a locked temp folder must not fail the test.
        }
    }

    private static void CopyDirectory(string source, string target)
    {
        foreach (string directory in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(Path.Combine(target, Path.GetRelativePath(source, directory)));
        }

        Directory.CreateDirectory(target);
        foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            File.Copy(file, Path.Combine(target, Path.GetRelativePath(source, file)), overwrite: true);
        }
    }
}

/// <summary>Exit code and captured output of one tool run.</summary>
internal sealed record CliResult(int ExitCode, string Output, string Error)
{
    public IReadOnlyList<string> Lines => Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
}
