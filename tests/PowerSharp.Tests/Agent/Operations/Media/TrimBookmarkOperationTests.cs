// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Media;
using static PowerSharp.Tests.Agent.Operations.Media.MediaOps;

namespace PowerSharp.Tests.Agent.Operations.Media;

/// <summary>setMediaTrim and setMediaBookmarks against the probed duration (T15.17.04, FR-MED-412).</summary>
[TestClass]
public sealed class TrimBookmarkOperationTests
{
    [TestMethod]
    public void TrimAndBookmarks_AreSet()
    {
        using Presentation presentation = Deck();
        string target = Ref(Sound(presentation));

        _ = Kit.Apply(presentation, new SetMediaTrimOperation { Target = target, Start = 100, End = 200, FadeOut = 50 }).Applied();
        _ = Kit.Apply(presentation, new SetMediaTrimOperation { Target = target, End = 300 }).Applied();
        _ = Kit.Apply(presentation, new SetMediaBookmarksOperation { Target = target, Bookmarks = [Mark("b", 500), Mark("a", 100)] }).Applied();

        Assert.AreEqual((100d, 300d), (Sound(presentation).Trim.Start.TotalMilliseconds, Sound(presentation).Trim.End.TotalMilliseconds));
        Assert.AreEqual(50, Sound(presentation).Fade.Out.TotalMilliseconds);
        Assert.AreEqual("a b", string.Join(' ', Sound(presentation).Bookmarks.Select(static bookmark => bookmark.Name)));
    }

    [TestMethod]
    public void TimesOutsideTheMedia_AreRefused()
    {
        using Presentation presentation = Deck();
        string target = Ref(Sound(presentation));

        Assert.AreEqual("PSA1503", Error(presentation, new SetMediaTrimOperation { Target = target, Start = 1001 }).Code);
        Assert.AreEqual("PSA1503", Error(presentation, new SetMediaTrimOperation { Target = target, Start = 600, End = 600 }).Code);
        OpError error = Error(presentation, new SetMediaBookmarksOperation { Target = target, Bookmarks = [Mark("late", 2000)] });

        Assert.AreEqual("PSA1503", error.Code);
        StringAssert.Contains(error.Message, "1000 ms");
    }

    [TestMethod]
    public void DryRunAndRollback()
    {
        using Presentation dry = Deck();
        using Presentation real = Deck();
        _ = Kit.DryRunEqualsRealRun(dry, real, ApplyOptions.Default, new SetMediaTrimOperation { Target = Ref(Sound(real)), Start = 100 });

        using Presentation rejected = Deck();
        _ = Kit.RollsBack(rejected, new SetMediaBookmarksOperation { Target = Ref(Sound(rejected)), Bookmarks = [Mark("a", 1)] }, new SetMediaTrimOperation { Target = "slide:999/shape:1" });
    }

    private static MediaBookmarkJson Mark(string name, long time)
    {
        return new MediaBookmarkJson { Name = name, Time = time };
    }
}
