// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Primitives.Limits;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.SmartArt;
using PowerSharp.Tests.SmartArt.Editing;

namespace PowerSharp.Tests.SmartArt;

/// <summary>The point filters and the positional selection of an iteration (T18.10.02), with the attributes written as in a definition.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-134")]
[Requirement("FR-SMA-135")]
public sealed class SelectionTests
{
    // The document point 0, A with B (with its child E) and the assistant C, and D. A transition of X is Xp or Xs.
    private const string Outline = "A{B{E} C} D";

    [TestMethod]
    [DataRow("0", "des", "all", "0", "Ap A Bp B Ep E Es Bs Cp C Cs As Dp D Ds")]
    [DataRow("0", "desOrSelf", "doc", "0", "0")]
    [DataRow("0", "desOrSelf", "node", "0", "A B E C D")]
    [DataRow("0", "desOrSelf", "norm", "0", "A B E D")]
    [DataRow("0", "desOrSelf", "nonNorm", "0", "C")]
    [DataRow("0", "desOrSelf", "asst", "0", "C")]
    [DataRow("0", "desOrSelf", "nonAsst", "0", "A B E D")]
    [DataRow("0", "des", "parTrans", "0", "Ap Bp Ep Cp Dp")]
    [DataRow("0", "des", "sibTrans", "0", "Es Bs Cs As Ds")]
    [DataRow("0", "des", "pres", "0", "")]
    [DataRow("0", "des", "sibTrans", "1", "Bs As")]
    [DataRow("A", "ch", "sibTrans", null, "Bs")]
    [DataRow("Ds", "self", "sibTrans", null, "Ds")]
    [DataRow("B", "followSib", "sibTrans", null, "Bs")]
    [DataRow("C", "followSib", "sibTrans", null, "")]
    [DataRow("E", "none", "all", null, "")]
    [DataRow("E", "self", "all", null, "E")]
    [DataRow("E", "ancstOrSelf", "all", null, "0 A B E")]
    public void Filters_KeepTheirPoints(string context, string axis, string pointType, string? hide, string expected)
    {
        Assert.AreEqual(expected, Select(Outline, context, axis, pointType, hide));
    }

    [TestMethod]
    [DataRow(null, null, null, "1 2 3 4 5")]
    [DataRow("2", null, null, "2 3 4 5")]
    [DataRow("0", null, null, "1 2 3 4 5")]
    [DataRow("-1", null, null, "5")]
    [DataRow("-2", "5", null, "4 5")]
    [DataRow("6", null, null, "")]
    [DataRow("-6", null, null, "")]
    [DataRow(null, "2", null, "1 2")]
    [DataRow(null, null, "2", "1 3 5")]
    [DataRow("2", "1", "2", "2")]
    [DataRow("2", "2", "2", "2")]
    [DataRow(null, "3", "2", "1 3")]
    [DataRow("-1", "2", "-1", "5 4 3 2 1")]
    [DataRow("-1", null, "-2", "5 3 1")]
    [DataRow("3", null, "-1", "3 2 1")]
    [DataRow(null, null, "-1", "1")]
    [DataRow(null, null, "0", "1 2 3 4 5")]
    [DataRow("2147483647", null, "2147483647", "")]
    [DataRow(null, "4294967295", "2147483647", "1")]
    [DataRow("-2147483648", null, "-2147483648", "")]
    public void StartCountAndStep_PickPositions(string? start, string? count, string? step, string expected)
    {
        Assert.AreEqual(expected, Select("1 2 3 4 5", "0", "ch", "node", null, start, count, step));
    }

    [TestMethod]
    [DataRow("0", "ch ch", "node node", null, null, "B C E F")]
    [DataRow("0", "ch ch", "node", null, null, "Bp B Bs Cp C Ep E Es Fp F")]
    [DataRow("0", "ch ch", "node node", "1 2", null, "C F")]
    [DataRow("0", "ch ch", "node node", null, "1 0", "B C")]
    [DataRow("0", "ch", "node parTrans", null, null, "A D")]
    [DataRow("0", "ch par", "node node", null, null, "")]
    [DataRow("0", "ch par", "node", null, null, "0 0")]
    [DataRow("B", "par precedSib", "all node", null, "0 1", "")]
    [DataRow("E", "par precedSib", "all node", null, "0 1", "A")]
    public void Lists_GiveOneStepEach(string context, string axis, string pointType, string? start, string? count, string expected)
    {
        Assert.AreEqual(expected, Select("A{B C} D{E F}", context, axis, pointType, null, start, count));
    }

    [TestMethod]
    [DataRow(3_400, "ch", "all", 10_000, DisplayName = "too many points in one step")]
    [DataRow(3_000, "ch followSib", "all pres", 10_000_000, DisplayName = "too much work in all steps")]
    public void HostileIterations_EndInTheLimit(int nodes, string axis, string pointType, int value)
    {
        // Each node has three entries in the child sequence of the document point; the following siblings of all of them are some 40 million.
        SmartArtDiagram diagram = EditingDeck.Load(string.Join(' ', Enumerable.Range(1, nodes)), out Presentation presentation);
        using (presentation)
        {
            var selector = new IterationSelector(new DataNavigator(diagram.Data), ResourceLimits.Server);
            var raw = new Dictionary<string, string>();

            Assert.IsNull(selector.Select(diagram.Data.FindPoint("0")!, Iteration.Parse(axis, pointType, null, null, null, null, raw)));
            Assert.AreEqual(("SmartArtMaxIterationResults", (long)value), (selector.Limit!.Name, selector.Limit.Value));
        }
    }

    private static string Select(
        string outline, string context, string axis, string pointType, string? hide, string? start = null, string? count = null, string? step = null)
    {
        string data = EditingDeck.Data(outline).Replace("<dgm:pt modelId=\"C\"/>", "<dgm:pt modelId=\"C\" type=\"asst\"/>", StringComparison.Ordinal);
        SmartArtDiagram diagram = new SmartArtDeck { Data = data }.LoadDiagram(out Presentation presentation);
        using (presentation)
        {
            var selector = new IterationSelector(new DataNavigator(diagram.Data), ResourceLimits.Server);
            var raw = new Dictionary<string, string>();
            var iteration = Iteration.Parse(axis, pointType, hide, start, count, step, raw);

            // A count beyond Int32 is capped and its text kept for the save.
            _ = raw.Remove("cnt", out string? kept);
            Assert.IsTrue(kept is null || kept == "4294967295");
            Assert.IsEmpty(raw);

            return string.Join(' ', selector.Select(diagram.Data.FindPoint(context)!, iteration)!.Select(static point => point.ModelId));
        }
    }
}
