using System.Text;

namespace PowerSharp.OutOfScope.Tests;

/// <summary>The captured result of one run of the command-line tool.</summary>
internal sealed record CliResult(int ExitCode, string Output, string Error);

/// <summary>
/// A temporary mini repository built from Fixtures/Valid, with the real register schema copied in, so a test can
/// change the files it needs and run the generator on the result.
/// </summary>
internal sealed class TestRepository : IDisposable
{
    public const string RegisterPath = "docs/out-of-scope/register.json";
    public const string PagePath = "docs/out-of-scope.md";
    public const string TablePath = "src/PowerSharp/OutOfScope/OutOfScopeRegister.g.cs";

    private TestRepository(string root)
    {
        Root = root;
        Options = RegisterGenOptions.ForRoot(root);
    }

    public string Root { get; }

    public RegisterGenOptions Options { get; }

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
        string root = Path.Combine(Path.GetTempPath(), "powersharp-out-of-scope-tests", Guid.NewGuid().ToString("N"));
        CopyDirectory(FixturePath("Valid"), root);
        string schema = Path.Combine("schemas", "compat", "out-of-scope-register.schema.json");
        Directory.CreateDirectory(Path.Combine(root, "schemas", "compat"));
        File.Copy(Path.Combine(RealRoot(), schema), Path.Combine(root, schema));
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

    public void WriteText(string relativePath, string text)
    {
        string path = FullPath(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    /// <summary>Replaces text in a file and fails the test when the text is not there, so a fixture change cannot silently void a test.</summary>
    public void Replace(string relativePath, string oldText, string newText)
    {
        string text = ReadText(relativePath);
        Assert.IsTrue(text.Contains(oldText, StringComparison.Ordinal), "the fixture does not contain: " + oldText);
        WriteText(relativePath, text.Replace(oldText, newText, StringComparison.Ordinal));
    }

    public CliResult Run(params string[] args)
    {
        StringWriter output = new() { NewLine = "\n" };
        StringWriter error = new() { NewLine = "\n" };
        int code = Cli.Run(args, output, error, Root);
        return new CliResult(code, output.ToString(), error.ToString());
    }

    public void Dispose()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (string file in Directory.GetFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
        }

        foreach (string directory in Directory.GetDirectories(source))
        {
            CopyDirectory(directory, Path.Combine(target, Path.GetFileName(directory)));
        }
    }
}
