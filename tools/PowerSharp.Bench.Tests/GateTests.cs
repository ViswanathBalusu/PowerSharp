// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Bench.Tests;

[TestClass]
public sealed class GateTests
{
    private static readonly string[] s_accepted = [Gate.AcceptedLabel];

    [TestMethod]
    public void Judge_SameRun_Passes()
    {
        BenchmarkRun run = Run(1000);

        Assert.IsTrue(Gate.Judge(run, run, [], null).Passed);
    }

    [TestMethod]
    public void Judge_MoreAllocation_Fails()
    {
        GateOutcome outcome = Gate.Judge(Run(1000), Run(1100), [], null);

        Assert.IsFalse(outcome.Passed);
        Assert.AreEqual("1 regression", outcome.Summary);
    }

    [TestMethod]
    public void Judge_AcceptedLabelWithoutJustification_Fails()
    {
        Assert.IsFalse(Gate.Judge(Run(1000), Run(1100), s_accepted, "Some text\n" + Gate.JustificationPrefix).Passed);
    }

    [TestMethod]
    public void Judge_AcceptedLabelWithJustification_Passes()
    {
        GateOutcome outcome = Gate.Judge(Run(1000), Run(1100), s_accepted, "Text\r\nPerf justification: a new check on load.\r\n");

        Assert.IsTrue(outcome.Passed);
        Assert.EndsWith("a new check on load.", outcome.Summary);
    }

    [TestMethod]
    public void Judge_JustificationWithoutLabel_Fails()
    {
        Assert.IsFalse(Gate.Judge(Run(1000), Run(1100), [], "Perf justification: because.").Passed);
    }

    private static BenchmarkRun Run(long allocated)
    {
        return Fake.Run(Fake.Result("x", [.. Enumerable.Repeat(1.0, 15)], allocated));
    }
}
