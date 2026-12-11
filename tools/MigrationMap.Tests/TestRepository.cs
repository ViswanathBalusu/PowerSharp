using System.Text;

namespace PowerSharp.MigrationMap.Tests;

/// <summary>
/// A temporary mini repository built from Fixtures/Valid, with the real schemas of schemas/compat copied in, so a
/// test can change the files it needs and run the generator on the result.
/// </summary>
internal sealed class TestRepository : IDisposable
{
    private TestRepository(string root)
    {
        Root = root;
        Options = GeneratorOptions.ForRoot(root);
    }

    public string Root { get; }

    public GeneratorOptions Options { get; }

    /// <summary>Finds the real repository root (the folder with global.json) above the test binaries.</summary>
    public static string RealRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "global.json")) && Directory.Exists(Path.Combine(directory.FullName, "docs", "spec")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("the repository root was not found above " + AppContext.BaseDirectory);
    }

    public static string FixturePath(params string[] parts)
    {
        return Path.Combine([AppContext.BaseDirectory, "Fixtures", .. parts]);
    }

    public static TestRepository Create()
    {
        string root = Path.Combine(Path.GetTempPath(), "powersharp-migration-map-tests", Guid.NewGuid().ToString("N"));
        CopyDirectory(FixturePath("Valid"), root);
        CopyDirectory(Path.Combine(RealRoot(), "schemas", "compat"), Path.Combine(root, "schemas", "compat"));
        return new TestRepository(root);
    }

    public string FullPath(string relativePath)
    {
        return Path.Combine(Root, relativePath.Replace('/', Path.DirectorySeparatorChar));
    }

    public string ReadText(string relativePath)
    {
        return File.ReadAllText(FullPath(relativePath));
    }

    public void WriteText(string relativePath, string content)
    {
        string path = FullPath(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    public void Replace(string relativePath, string oldText, string newText)
    {
        string text = ReadText(relativePath);
        Assert.Contains(oldText, text, "the fixture text to replace was not found");
        WriteText(relativePath, text.Replace(oldText, newText, StringComparison.Ordinal));
    }

    public CliResult Run(params string[] args)
    {
        using StringWriter output = new() { NewLine = "\n" };
        using StringWriter error = new() { NewLine = "\n" };
        int exitCode = Cli.Run([.. args, "--root", Root], output, error, Root);
        return new CliResult(exitCode, output.ToString(), error.ToString());
    }

    public IReadOnlyList<string> GeneratedFiles()
    {
        string directory = Options.OutputDirectory;
        return Directory.Exists(directory)
            ? [.. Directory.GetFiles(directory).Select(Path.GetFileName).Order(StringComparer.Ordinal).Select(n => n!)]
            : [];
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

internal sealed record CliResult(int ExitCode, string Output, string Error);
