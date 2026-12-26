// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Eng.Tests.Support;

/// <summary>A finished <c>dotnet pack</c> of a solution whose projects have an output folder each.</summary>
internal sealed class SharedPack
{
    public SharedPack(PackableRepository repository, ProcessResult result)
    {
        Repository = repository;
        Result = result;
    }

    public PackableRepository Repository { get; }

    public ProcessResult Result { get; }

    /// <summary>The output folder of a project, whether the pack passed or not.</summary>
    public string Folder(string name)
    {
        return Repository.OutputFolder(name);
    }

    /// <summary>The output folder of a project of a pack that has to pass.</summary>
    public string PackedFolder(string name)
    {
        Assert.AreEqual(0, Result.ExitCode, Result.AllOutput);
        return Folder(name);
    }
}

/// <summary>
/// The packs that the packaging tests look at, each one made once for the assembly by the first test that needs it. A <c>dotnet pack</c> of its own
/// for each test is a cold SDK, a restore and a compiler for one small project: thirty of them took most of the time of this assembly, and on the
/// runners with Windows the last in the line ran into the limit of a test while they waited. The fixtures are therefore the projects of a few
/// solutions. A test only reads what is packed here; one that changes something makes a <see cref="PackableRepository"/> of its own.
/// </summary>
internal static class SharedPacks
{
    /// <summary>The real project file of PowerSharp.Generators.</summary>
    public const string Generators = "generators";

    /// <summary>The real project file of PowerSharp.Migration.Analyzers.</summary>
    public const string MigrationAnalyzers = "migration-analyzers";

    /// <summary>A library and a meta-package that depends on it.</summary>
    public const string Library = "library";

    /// <summary>A project with the name of an analyzer package that lacks the pack shape of one.</summary>
    public const string ShapelessAnalyzer = "shapeless-analyzer";

    /// <summary>A .NET tool with the command <c>powersharp</c>.</summary>
    public const string Tool = "tool";

    /// <summary>The same tool with the command <c>ps</c>.</summary>
    public const string MisnamedTool = "misnamed-tool";

    /// <summary>The default fixture of <see cref="PackableRepository.AddPackage"/>.</summary>
    public const string Default = "default";

    /// <summary>A library with the public API of its baseline, packed against it.</summary>
    public const string SameApi = "same-api";

    /// <summary>A library with one more public method than its baseline.</summary>
    public const string AddedMethod = "added-method";

    /// <summary>A package without a description.</summary>
    public const string NoDescription = "no-description";

    /// <summary>A package of a repository without a LICENSE file.</summary>
    public const string NoLicense = "no-license";

    /// <summary>A library with one public method less than its baseline.</summary>
    public const string RemovedMethod = "removed-method";

    /// <summary>The library that has the same source in both runs of <see cref="Repeated"/>.</summary>
    public const string Unchanged = "unchanged";

    /// <summary>The library whose source changes between the two runs of <see cref="Repeated"/>.</summary>
    public const string Changed = "changed";

    public const string LibraryName = "PowerSharp.Primitives";
    public const string ToolName = "PowerSharp.Cli";

    private const string AnalyzersName = "PowerSharp.Migration.Analyzers";
    private const string ReleaseTag = "PowerSharpReleaseTag";
    private const string BaselinePath = "PackageValidationBaselinePath";
    private const string Marker = "namespace Fixture { internal static class Marker { internal static int Value => 1; } }";
    private const string ToolProgram = "internal static class Program { private static int Main(string[] args) { System.Console.WriteLine(args.Length > 0 && args[0] == \"--version\" ? \"fixture-tool 1.2.3\" : \"hello\"); return 0; } }";

    private static readonly List<PackableRepository> s_repositories = [];
    private static readonly Lazy<string> s_baseline = new(PackBaseline);
    private static readonly Lazy<(SharedPack Pack, string Commit)> s_good = new(PackGood);
    private static readonly Lazy<SharedPack> s_rejected = new(PackRejected);
    private static readonly Lazy<(SharedPack First, SharedPack Second)> s_repeated = new(PackTwice);

    /// <summary>The packages that have to be made: a git repository with one commit and a remote.</summary>
    public static SharedPack Good => s_good.Value.Pack;

    /// <summary>The commit that <see cref="Good"/> was packed from.</summary>
    public static string GoodCommit => s_good.Value.Commit;

    /// <summary>The projects that must not be packed, each one for a reason of its own.</summary>
    public static SharedPack Rejected => s_rejected.Value;

    /// <summary>Two packs of the same commit from a clean build, as two CI jobs make them; <see cref="Changed"/> has another source in the second.</summary>
    public static (SharedPack First, SharedPack Second) Repeated => s_repeated.Value;

    /// <summary>Deletes the temporary repositories.</summary>
    public static void Delete()
    {
        lock (s_repositories)
        {
            s_repositories.ForEach(static repository => repository.Dispose());
            s_repositories.Clear();
        }
    }

    private static (SharedPack Pack, string Commit) PackGood()
    {
        PackableRepository repository = NewRepository();
        string library = repository.AddPackage(name: LibraryName, folder: "src/library");
        string meta = repository.AddPackage(
            name: "PowerSharp.All",
            folder: "src/library",
            extraProperties: "<IncludeBuildOutput>false</IncludeBuildOutput><IncludeSymbols>false</IncludeSymbols><EnablePackageValidation>false</EnablePackageValidation><NoWarn>$(NoWarn);NU5128</NoWarn>",
            extraBody: "<ItemGroup><ProjectReference Include=\"..\\PowerSharp.Primitives\\PowerSharp.Primitives.csproj\" /></ItemGroup>");
        List<string> projects =
        [
            repository.SetOutput(AddMarker(repository.AddRealProject(RepoPaths.Combine("src", PackableRepository.DefaultPackageName, PackableRepository.DefaultPackageName + ".csproj"))), Generators),
            repository.SetOutput(AddMarker(repository.AddRealProject(RepoPaths.Combine("src", AnalyzersName, AnalyzersName + ".csproj"))), MigrationAnalyzers),
            repository.SetOutput(AddMarker(library), Library),
            repository.SetOutput(meta, Library),
            repository.SetOutput(AddMarker(repository.AddPackage(name: AnalyzersName)), ShapelessAnalyzer),
            repository.SetOutput(AddTool(repository, "powersharp"), Tool),
            repository.SetOutput(AddTool(repository, "ps"), MisnamedTool),
            repository.SetOutput(repository.AddPackage(), Default),
            repository.SetOutput(GreeterLibrary.Add(repository, GreeterLibrary.Two), SameApi, (ReleaseTag, "v1.0.1"), (BaselinePath, s_baseline.Value)),
            repository.SetOutput(GreeterLibrary.Add(repository, GreeterLibrary.Three), AddedMethod, (ReleaseTag, "v1.1.0"), (BaselinePath, s_baseline.Value)),
        ];
        string commit = GitRepository.Initialize(repository.Root);
        return (Pack(repository, projects), commit);
    }

    private static SharedPack PackRejected()
    {
        PackableRepository repository = NewRepository();
        PackableRepository withoutLicense = NewRepository(license: false);
        List<string> projects =
        [
            repository.SetOutput(repository.AddPackage(description: null), NoDescription),
            repository.SetOutput(withoutLicense.AddPackage(), NoLicense),
            repository.SetOutput(GreeterLibrary.Add(repository, GreeterLibrary.One), RemovedMethod, (ReleaseTag, "v1.1.0"), (BaselinePath, s_baseline.Value)),
        ];
        return Pack(repository, projects);
    }

    private static (SharedPack First, SharedPack Second) PackTwice()
    {
        PackableRepository repository = NewRepository();
        string changed = AddMarker(repository.AddPackage(name: LibraryName));
        List<string> projects =
        [
            repository.SetOutput(AddMarker(repository.AddPackage(name: LibraryName)), "$(PackRun)/" + Unchanged),
            repository.SetOutput(changed, "$(PackRun)/" + Changed),
        ];
        _ = GitRepository.Initialize(repository.Root);

        // The CI build switch, as in the job that packs twice.
        SharedPack first = Pack(repository, projects, ["-p:ContinuousIntegrationBuild=true", "-p:PackRun=1"]);
        Thread.Sleep(2100); // another zip time stamp (two-second resolution) and another file time, as on a second CI run
        foreach (string directory in projects.Select(static project => Path.GetDirectoryName(project)!))
        {
            DeleteFolder(Path.Combine(directory, "bin"));
            DeleteFolder(Path.Combine(directory, "obj"));
        }

        File.WriteAllText(MarkerFile(changed), Marker.Replace("=> 1;", "=> 2;", StringComparison.Ordinal));
        return (first, Pack(repository, projects, ["-p:ContinuousIntegrationBuild=true", "-p:PackRun=2"]));
    }

    private static void DeleteFolder(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }

    // Version 1.0.0 of the library whose public API the other versions are compared with.
    private static string PackBaseline()
    {
        PackableRepository repository = NewRepository();
        string folder = repository.OutputFolder("baseline");
        ProcessResult result = PackableRepository.Pack(GreeterLibrary.Add(repository, GreeterLibrary.Two), folder, ["-p:" + ReleaseTag + "=v1.0.0"]);
        Assert.AreEqual(0, result.ExitCode, result.AllOutput);
        return Path.Combine(folder, LibraryName + ".1.0.0.nupkg");
    }

    private static SharedPack Pack(PackableRepository repository, IEnumerable<string> projects, IEnumerable<string>? arguments = null)
    {
        return new SharedPack(repository, PackableRepository.Pack(PackableRepository.WriteSolution(repository.Root, projects), outputFolder: null, arguments));
    }

    private static PackableRepository NewRepository(bool license = true)
    {
        var repository = new PackableRepository(license: license);
        lock (s_repositories)
        {
            s_repositories.Add(repository);
        }

        return repository;
    }

    private static string AddTool(PackableRepository repository, string command)
    {
        string project = repository.AddPackage(
            name: ToolName,
            extraProperties: "<ToolCommandName>" + command + "</ToolCommandName>",
            extraBody: "<Import Project=\"$(PowerSharpEngDir)ToolPackage.props\" />");
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(project)!, "Program.cs"), ToolProgram);
        return project;
    }

    private static string AddMarker(string project)
    {
        File.WriteAllText(MarkerFile(project), Marker);
        return project;
    }

    private static string MarkerFile(string project)
    {
        return Path.Combine(Path.GetDirectoryName(project)!, "Marker.cs");
    }
}

/// <summary>Deletes the shared packs when the last test has run.</summary>
[TestClass]
public static class SharedPacksCleanup
{
    [AssemblyCleanup]
    public static void Delete()
    {
        SharedPacks.Delete();
    }
}
