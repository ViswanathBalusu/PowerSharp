using PowerSharp.Coverage;
using PowerSharp.SpecTool;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests.RequirementCoverage;

/// <summary>A temporary repository with the fixture spec (Fixtures/RequirementCoverage) and the fixture test assembly.</summary>
internal sealed class RequirementFixture : IDisposable
{
    private readonly TestTempDirectory _temp = new();

    public RequirementFixture()
    {
        string source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "RequirementCoverage", "docs", "spec");
        string target = _temp.GetPath("docs", "spec");
        Directory.CreateDirectory(target);
        foreach (string file in Directory.GetFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
        }

        Directory.CreateDirectory(_temp.GetPath("docs", "backlog"));
        AssemblyPath = FixtureAssembly.Write(_temp.GetPath("tests", "Fixture.Tests", "bin", "Release"));
    }

    public string Root => _temp.Path;

    public string TestsDirectory => _temp.GetPath("tests");

    public string AssemblyPath { get; }

    public string GetPath(params string[] segments)
    {
        return _temp.GetPath(segments);
    }

    public SpecDocument LoadSpec()
    {
        return SpecParser.Load(new RepositoryLayout(Root));
    }

    public RequirementCoverageReport Build()
    {
        AssemblyScan scan = RequirementScanner.Scan(AssemblyPath);
        return PowerSharp.Coverage.RequirementCoverage.Build(LoadSpec().Requirements, scan.Tests, assembliesScanned: 1, testsScanned: scan.TestCount);
    }

    public void Dispose()
    {
        _temp.Dispose();
    }
}
