// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Commands;
using PowerSharp.Eng.Release;

namespace PowerSharp.Eng.Tests.Release;

[TestClass]
public sealed class ReleaseVersionTests
{
    [TestMethod]
    [DataRow("v1.2.3", "1.2.3", "stable", false)]
    [DataRow("v0.0.1-preview.1", "0.0.1-preview.1", "preview", true)]
    [DataRow("v1.2.3-rc.10", "1.2.3-rc.10", "rc", true)]
    public void Parse_ReleaseTag(string tag, string version, string channel, bool prerelease)
    {
        ReleaseVersion parsed = ReleaseVersion.Parse(tag)!;

        Assert.AreEqual(version, parsed.Version);
        Assert.AreEqual(channel, parsed.Channel);
        Assert.AreEqual(prerelease, parsed.Prerelease);
    }

    [TestMethod]
    [DataRow("1.2.3")]
    [DataRow("v1.2")]
    [DataRow("v01.2.3")]
    [DataRow("v1.2.3+build.1")]
    [DataRow("v1.2.3-preview")]
    [DataRow("v1.2.3-preview.01")]
    [DataRow("v1.2.3-beta.1")]
    [DataRow("v1.2.3\n")]
    public void Parse_OtherText_IsNotATag(string tag)
    {
        Assert.IsNull(ReleaseVersion.Parse(tag));
    }

    [TestMethod]
    [DataRow("refs/remotes/origin/main", true)]
    [DataRow("refs/heads/release/1.2", true)]
    [DataRow("refs/remotes/origin/work/main", false)]
    [DataRow("refs/heads/mainline", false)]
    [DataRow("", false)]
    public void Command_ChecksTheBranch(string reference, bool accepted)
    {
        using StringWriter output = new();
        using StringWriter error = new();
        ReleaseVersionCommand command = new((_, _) => reference + "\n");

        int exit = command.Run(["v1.2.3"], output, error);

        Assert.AreEqual(accepted ? 0 : 1, exit);
        Assert.AreEqual(accepted, output.ToString().Contains("version=1.2.3", StringComparison.Ordinal));
    }

    [TestMethod]
    public void SetBaseline_ReplacesTheProperty_ForStableOnly()
    {
        const string Props = "<Project><PropertyGroup><PowerSharpReleaseBaselineVersion></PowerSharpReleaseBaselineVersion></PropertyGroup></Project>";

        Assert.Contains("<PowerSharpReleaseBaselineVersion>1.2.3</PowerSharpReleaseBaselineVersion>", ReleaseVersion.Parse("v1.2.3")!.SetBaseline(Props));
        Assert.ThrowsExactly<InvalidOperationException>(() => ReleaseVersion.Parse("v1.2.3-rc.1")!.SetBaseline(Props));
        Assert.ThrowsExactly<InvalidOperationException>(() => ReleaseVersion.Parse("v1.2.3")!.SetBaseline("<Project />"));
    }
}
