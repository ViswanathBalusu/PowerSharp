// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>The JSON Pointers (RFC 6901) of request errors (T38.03.03, FR-AIX-134).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-134")]
public sealed class JsonPointerTrackerTests
{
    [TestMethod]
    public void Pointer_FollowsPushAndPop()
    {
        var tracker = new JsonPointerTracker();
        Assert.AreEqual(string.Empty, tracker.ToString());

        tracker.Push("ops");
        tracker.Push(3);
        tracker.Push("bounds");
        Assert.AreEqual("/ops/3/bounds", tracker.ToString());
        Assert.AreEqual("/ops/3/bounds/width", tracker.ToStringWith("width"));
        Assert.AreEqual(3, tracker.Depth);

        tracker.Pop();
        Assert.AreEqual("/ops/3", tracker.ToString());
    }

    [TestMethod]
    [DataRow("a/b", "/a~1b")]
    [DataRow("m~n", "/m~0n")]
    [DataRow("~1", "/~01")]
    [DataRow("", "/")]
    [DataRow(" ", "/ ")]
    public void Pointer_EscapesTildeAndSlash(string name, string expectedPointer)
    {
        var tracker = new JsonPointerTracker();
        tracker.Push(name);

        Assert.AreEqual(expectedPointer, tracker.ToString());
    }

    [TestMethod]
    [DataRow("$", "/ops/0", 0)]
    [DataRow("$.bounds.width", "/ops/0/bounds/width", 2)]
    [DataRow("$.steps[2]", "/ops/0/steps/2", 2)]
    [DataRow("$['a.b'].c", "/ops/0/a.b/c", 2)]
    [DataRow("$.x/y", "/ops/0/x~1y", 1)]
    public void TryAppendJsonPath_TurnsSerializerPathsIntoSegments(string path, string expectedPointer, int count)
    {
        var tracker = new JsonPointerTracker();
        tracker.Push("ops");
        tracker.Push(0);

        int pushed = tracker.TryAppendJsonPath(path);

        Assert.AreEqual(count, pushed);
        Assert.AreEqual(expectedPointer, tracker.ToString());
        tracker.Pop(pushed);
        Assert.AreEqual("/ops/0", tracker.ToString());
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("bounds")]
    [DataRow("$..x")]
    [DataRow("$.a[")]
    [DataRow("$.a[x]")]
    [DataRow("$['a")]
    [DataRow("$x")]
    public void TryAppendJsonPath_OtherForms_PushNothing(string? path)
    {
        var tracker = new JsonPointerTracker();
        tracker.Push("ops");

        Assert.AreEqual(-1, tracker.TryAppendJsonPath(path));
        Assert.AreEqual("/ops", tracker.ToString());
    }
}
