using System.Globalization;
using System.Text;
using PowerSharp.Coverage;

namespace PowerSharp.Tools.Tests.Coverage;

/// <summary>One assembly of a generated Cobertura report: <paramref name="Lines"/> lines of which the first <paramref name="Covered"/> are hit.</summary>
/// <param name="Name">The package name.</param>
/// <param name="Lines">Lines that can be hit.</param>
/// <param name="Covered">Lines that are hit.</param>
/// <param name="BranchLines">Lines with two branches each (taken from line 1 on); the lines are among <paramref name="Lines"/>.</param>
/// <param name="BranchesCovered">Branches taken, spread over the branch lines (two per line first).</param>
internal sealed record FakeAssembly(string Name, int Lines, int Covered, int BranchLines = 0, int BranchesCovered = 0);

/// <summary>Writes Cobertura XML in the shape of Microsoft code coverage for the gate tests.</summary>
internal static class CoberturaBuilder
{
    public static string Report(params FakeAssembly[] assemblies)
    {
        StringBuilder xml = new();
        xml.Append("<?xml version=\"1.0\" encoding=\"utf-8\" standalone=\"yes\"?>\n<coverage line-rate=\"0\" branch-rate=\"0\" version=\"1.9\">\n  <packages>\n");
        foreach (FakeAssembly assembly in assemblies)
        {
            xml.Append("    <package line-rate=\"0\" branch-rate=\"0\" name=\"").Append(assembly.Name).Append("\">\n      <classes>\n");
            xml.Append("        <class name=\"").Append(assembly.Name).Append(".Impl\" filename=\"C:\\src\\").Append(assembly.Name).Append("\\Impl.cs\">\n          <methods />\n          <lines>\n");
            int branchesLeft = assembly.BranchesCovered;
            for (int number = 1; number <= assembly.Lines; number++)
            {
                int hits = number <= assembly.Covered ? 1 : 0;
                if (number <= assembly.BranchLines)
                {
                    int covered = Math.Min(2, branchesLeft);
                    branchesLeft -= covered;
                    xml.Append("            <line number=\"").Append(number.ToString(CultureInfo.InvariantCulture)).Append("\" hits=\"").Append(hits.ToString(CultureInfo.InvariantCulture))
                        .Append("\" branch=\"True\" condition-coverage=\"").Append((covered * 50).ToString(CultureInfo.InvariantCulture)).Append("% (")
                        .Append(covered.ToString(CultureInfo.InvariantCulture)).Append("/2)\" />\n");
                }
                else
                {
                    xml.Append("            <line number=\"").Append(number.ToString(CultureInfo.InvariantCulture)).Append("\" hits=\"").Append(hits.ToString(CultureInfo.InvariantCulture))
                        .Append("\" branch=\"False\" />\n");
                }
            }

            xml.Append("          </lines>\n        </class>\n      </classes>\n    </package>\n");
        }

        xml.Append("  </packages>\n</coverage>\n");
        return xml.ToString();
    }

    public static IReadOnlyList<AssemblyCoverage> Read(params FakeAssembly[] assemblies)
    {
        using MemoryStream stream = new(Encoding.UTF8.GetBytes(Report(assemblies)));
        return CoberturaReport.Read(stream);
    }
}
