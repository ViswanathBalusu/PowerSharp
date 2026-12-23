// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;

namespace PowerSharp.Tests.Animation.Timeline;

/// <summary>What happens when a node is started again (T20.17.03, FR-ANI-410).</summary>
[TestClass]
public sealed class RestartPolicyTests
{
    // A move of one second that a click on the button starts; the clicks come at 100, 500 and 2000 ms.
    private static double At(string restart, double time)
    {
        string node = "<p:par><p:cTn id=\"50\" fill=\"hold\" " + restart + "><p:stCondLst><p:cond evt=\"onClick\" delay=\"0\"><p:tgtEl><p:spTgt spid=\"3\"/></p:tgtEl></p:cond></p:stCondLst><p:childTnLst>" + TimelineDeck.Move(1000, "1") + "</p:childTnLst></p:cTn></p:par>";
        var input = new TimelineInput { Triggers = [Click(100), Click(500), Click(2000)] };
        return TimelineDeck.Compile(TimelineDeck.Root(node)).At(0, time, input: input).Offset.X;

        static SimulatedTrigger Click(double at)
        {
            return new SimulatedTrigger(0, TimeSpan.FromMilliseconds(at), TimelineDeck.Button);
        }
    }

    [TestMethod]
    [DataRow("restart=\"always\"", 0.1, 0.1, DisplayName = "always starts again at once")]
    [DataRow("", 0.1, 0.1, DisplayName = "always is the default")]
    [DataRow("restart=\"whenNotActive\"", 0.5, 0.1, DisplayName = "whenNotActive starts again after the end only")]
    [DataRow("restart=\"never\"", 0.5, 1.0, DisplayName = "never starts once")]
    public void Restart_ByRepeatedClicks(string restart, double afterTheSecond, double afterTheThird)
    {
        Assert.AreEqual(0, At(restart, 99));
        Assert.AreEqual(0.3, At(restart, 400), 1e-12);
        Assert.AreEqual(afterTheSecond, At(restart, 600), 1e-12);
        Assert.AreEqual(1, At(restart, 1900), 1e-12);
        Assert.AreEqual(afterTheThird, At(restart, 2100), 1e-12);
    }
}
