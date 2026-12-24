// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Ai.Tests.Skills;

/// <summary>The skill folder of the repository is in the package, whole and unchanged (T40.32.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-300")]
public sealed class SkillResourceTests
{
    private static readonly string s_folder = RepositoryFiles.Path("agents/skills/powersharp");

    [TestMethod]
    public void Files_AreThoseOfTheRepository()
    {
        string[] expected = [.. Directory.EnumerateFiles(s_folder, "*", SearchOption.AllDirectories).Select(static file => Path.GetRelativePath(s_folder, file).Replace('\\', '/')).Order(StringComparer.Ordinal)];

        CollectionAssert.AreEqual(expected, AgentSkill.Files.ToArray());
        foreach (string file in expected)
        {
            Assert.AreEqual(File.ReadAllText(Path.Combine(s_folder, file)), AgentSkill.Read(file), file);
        }
    }

    [TestMethod]
    public void MainFile_HasANameAndSaysWhenToUseIt()
    {
        string text = AgentSkill.Read(AgentSkill.MainFile).ReplaceLineEndings("\n");

        // The front matter that skill folders have: an agent chooses a skill by these two lines.
        Match front = Regex.Match(text, "\\A---\nname: powersharp\ndescription: (.+)\n---\n", RegexOptions.None, TimeSpan.FromSeconds(1));
        Assert.IsTrue(front.Success, text[..200]);
        Assert.IsInRange(50, 1024, front.Groups[1].Length);
    }

    [TestMethod]
    public void EveryLink_LeadsToAFileOfTheSkill_AndNoFileIsLeftOut()
    {
        var linked = new HashSet<string>(StringComparer.Ordinal) { AgentSkill.MainFile };
        foreach (string file in AgentSkill.Files)
        {
            foreach (Match link in Regex.Matches(AgentSkill.Read(file), @"\]\(([^)#:]+\.md)\)", RegexOptions.None, TimeSpan.FromSeconds(1)))
            {
                string target = Path.GetRelativePath(s_folder, Path.GetFullPath(Path.Combine(s_folder, Path.GetDirectoryName(file)!, link.Groups[1].Value))).Replace('\\', '/');
                Assert.Contains(target, AgentSkill.Files, file);
                _ = linked.Add(target);
            }
        }

        CollectionAssert.AreEquivalent(AgentSkill.Files.ToArray(), linked.ToArray());
    }

    [TestMethod]
    [DataRow("skill.md")]
    [DataRow("../README.md")]
    [DataRow("")]
    public void Read_AnotherFile_IsRefused(string path)
    {
        _ = Assert.ThrowsExactly<ArgumentException>(() => AgentSkill.Read(path));
    }
}
