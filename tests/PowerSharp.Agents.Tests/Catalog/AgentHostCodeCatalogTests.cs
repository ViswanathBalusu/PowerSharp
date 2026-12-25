// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Catalog;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-500")]
public sealed partial class AgentHostCodeCatalogTests
{
    private static readonly string[] s_codes = [.. Enumerable.Range(4101, 14).Select(number => "PSA" + number)];

    [TestMethod]
    public void Codes_Section8Table_AreAllRegisteredWithEverythingAClientNeeds()
    {
        FieldInfo[] constants = typeof(AgentHostCodes).GetFields(BindingFlags.NonPublic | BindingFlags.Static);

        CollectionAssert.AreEqual(s_codes, constants.Select(field => (string)field.GetRawConstantValue()!).Order(StringComparer.Ordinal).ToArray());
        foreach (FieldInfo constant in constants)
        {
            CodeInfo info = PsaCodes.Get((string)constant.GetRawConstantValue()!);
            Assert.AreEqual(constant.Name, info.Name);
            Assert.IsFalse(string.IsNullOrWhiteSpace(info.MessageTemplate), info.Name);
            Assert.IsGreaterThanOrEqualTo(40, info.Remediation?.Length ?? 0, info.Name);
        }
    }

    [TestMethod]
    public void Sources_ThreePackages_UseOnlyCodesOfTheBlock()
    {
        string root = FindRoot();
        int found = 0;
        foreach (string package in (string[])["PowerSharp.Agents", "PowerSharp.Agents.AgUi", "PowerSharp.Agents.A2A"])
        {
            foreach (string file in Directory.EnumerateFiles(Path.Combine(root, "src", package), "*.cs", SearchOption.AllDirectories)
                .Where(file => !file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal)))
            {
                foreach (Match match in CodePattern().Matches(File.ReadAllText(file)))
                {
                    found++;
                    CollectionAssert.Contains(s_codes, match.Value, file);
                }
            }
        }

        Assert.IsGreaterThanOrEqualTo(14, found);
    }

    [TestMethod]
    public void Exception_WithACause_ShowsNothingOfItInTheMessage()
    {
        var cause = new IOException("/srv/data/secret-key.txt");

        AgentHostException exception = HostErrors.Store("The template cannot be loaded.", cause);

        Assert.AreEqual("PSA4114", exception.Code.ToString());
        Assert.AreEqual(PsaCodes.Get("PSA4114").Remediation, exception.Hint);
        Assert.AreSame(cause, exception.InnerException);
        Assert.DoesNotContain("secret", exception.Message + exception.Hint);
        Assert.IsNull(exception.RequestPointer);
        Assert.AreEqual("/title", HostErrors.Rejected("Detail.", "/title").RequestPointer);
        Assert.AreEqual("Do this.", new AgentHostException(AgentHostCodes.RunInProgress, hint: "Do this.").Hint);
    }

    [TestMethod]
    public void Exception_CodeThatIsNotRegistered_IsRefused()
    {
        _ = Assert.Throws<ArgumentException>(() => new AgentHostException("PSA4199"));
        _ = Assert.Throws<ArgumentNullException>(() => new AgentHostException(null!));
    }

    // Not from the path of this file, which is /_/tests/... in a build of GitHub.
    private static string FindRoot()
    {
        string? directory = AppContext.BaseDirectory;
        while (directory is not null && !File.Exists(Path.Combine(directory, "global.json")))
        {
            directory = Path.GetDirectoryName(directory);
        }

        return directory ?? throw new AssertInconclusiveException("The repository is not there.");
    }

    [GeneratedRegex(@"\bPS[AL]?41\d\d\b")]
    private static partial Regex CodePattern();
}
