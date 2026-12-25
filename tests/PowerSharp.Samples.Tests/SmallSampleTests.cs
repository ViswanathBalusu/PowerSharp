// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Testing;

namespace PowerSharp.Samples.Tests;

/// <summary>The samples of the guides for deck as code, the operation log and rehearsal run to their end (T40.39.06). <c>powersharp-eng run-samples</c> compares what they print.</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("FR-ENH-020")]
[Requirement("FR-ENH-260")]
[Requirement("FR-ENH-280")]
public sealed class SmallSampleTests
{
    [TestMethod]
    [DataRow("PowerSharp.Samples.DeckAsCode")]
    [DataRow("PowerSharp.Samples.OperationLog")]
    [DataRow("PowerSharp.Samples.Rehearsal")]
    public void Sample_Runs(string sample)
    {
        MethodInfo entry = Assembly.Load(sample).EntryPoint!;
        using var folder = new TestTempDirectory();

        object?[] arguments = entry.GetParameters().Length == 0 ? [] : [new[] { folder.Path }];
        _ = entry.Invoke(null, arguments);
    }
}
