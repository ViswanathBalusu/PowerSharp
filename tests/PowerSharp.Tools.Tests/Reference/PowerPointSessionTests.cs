// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Nodes;
using PowerSharp.ReferenceRenderTool;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests.Reference;

/// <summary>Tests of the two sessions without PowerPoint: what they send, and how they read the answers (T36.15.01; FR-TST-170, FR-TST-176).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-170")]
[Requirement("FR-TST-176")]
public sealed class PowerPointSessionTests
{
    private static readonly TimeSpan s_minute = TimeSpan.FromSeconds(60);

    [TestMethod]
    public void Mac_GoesThroughAFile()
    {
        Scripts scripts = new("false\t16.118.1\t26121929\n", "3\t96000\ttrue\n", string.Empty, string.Empty, string.Empty);
        using (MacPowerPointSession session = new(scripts.Run))
        {
            PowerPointInfo info = session.Start(s_minute);
            OpenedFile file = session.Open("/work/deck-1.pptx", s_minute);
            session.Export("slide", "/work/pages", 1920, s_minute);
            session.Close(s_minute);

            Assert.AreEqual(("16.118.1", "26121929"), (info.Version, info.Build));
            Assert.AreEqual(new OpenedFile(3, 960, true), file);
        }

        CollectionAssert.AreEqual((string[])["60", "60 /work/deck-1.pptx deck-1", "60 /work/pages deck-1", "60 deck-1", "30"], scripts.Arguments);
    }

    // PowerPoint was open before: the session leaves it open.
    [TestMethod]
    public void Mac_QuitsOnlyThePowerPointThatItStarted()
    {
        Scripts scripts = new("true\t16.118.1\t26121929\n");
        using (MacPowerPointSession session = new(scripts.Run))
        {
            _ = session.Start(s_minute);
        }

        Assert.HasCount(1, scripts.Arguments);
    }

    [TestMethod]
    [DataRow("execution error: Not authorized to send Apple events to Microsoft PowerPoint. (-1743)", PowerPointFailure.NotPermitted)]
    [DataRow("execution error: Microsoft PowerPoint got an error: AppleEvent timed out. (-1712)", PowerPointFailure.NoAnswer)]
    [DataRow("execution error: a presentation is open (9001)", PowerPointFailure.ForeignPresentation)]
    [DataRow("execution error: PowerPoint opened nothing (9002)", PowerPointFailure.Refused)]
    [DataRow("execution error: Microsoft PowerPoint got an error: The file is damaged. (-50)", PowerPointFailure.Refused)]
    [DataRow(null, PowerPointFailure.NoAnswer)]
    public void Mac_ErrorsOfOpen_AreToldApart(string? message, object failure)
    {
        using MacPowerPointSession session = new((_, _, _) => new ScriptResult(message is null ? null : 1, string.Empty, message + "\n"));

        PowerPointException exception = Assert.ThrowsExactly<PowerPointException>(() => session.Open("/work/deck-1.pptx", s_minute));

        Assert.AreEqual(failure, exception.Failure);
    }

    // An event for a PowerPoint that shows a dialog would wait and run after a person answered.
    [TestMethod]
    public void Mac_SendsNothingAfterAHang()
    {
        int calls = 0;
        MacPowerPointSession session = new((_, _, _) =>
        {
            calls++;
            return calls == 1 ? new ScriptResult(0, "false\t1\t2\n", string.Empty) : new ScriptResult(null, string.Empty, string.Empty);
        });
        _ = session.Start(s_minute);
        _ = Assert.ThrowsExactly<PowerPointException>(() => session.Open("/work/deck-1.pptx", s_minute));

        Assert.IsFalse(session.Restart(s_minute));
        _ = Assert.ThrowsExactly<PowerPointException>(() => session.Close(s_minute));
        session.Dispose();

        Assert.AreEqual(2, calls);
    }

    // No script controls the interface of an application, which is how a dialog would be answered, and none writes a setting or saves a presentation.
    [TestMethod]
    public void Scripts_TouchNoDialogAndNoSetting()
    {
        string windows = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "WindowsSession.ps1"));
        foreach (string script in MacPowerPointSession.Scripts.Append(windows))
        {
            foreach (string word in (string[])["System Events", "keystroke", "click", "do shell script", "tccutil", "defaults ", "DisplayAlerts", "SendKeys", "HKCU", "HKLM", "SaveAs"])
            {
                Assert.DoesNotContain(word, script, StringComparison.OrdinalIgnoreCase);
            }
        }

        Assert.HasCount(1, MacPowerPointSession.Scripts.Where(static script => script.Contains("save p in theFolder as save as PNG", StringComparison.Ordinal)));
        Assert.HasCount(1, MacPowerPointSession.Scripts.Where(static script => script.Contains("saving no", StringComparison.Ordinal)));
    }

    // The arguments are data: a path cannot become a part of the script. It runs osascript, and no application.
    [TestMethod]
    [OSCondition(OperatingSystems.OSX)]
    public void AppleScript_GetsArgumentsAsText()
    {
        const string Path = "/a \"b\" & (do shell script \"x\")/ü.pptx";

        ScriptResult result = Processes.RunAppleScript("on run argv\nreturn item 1 of argv\nend run", [Path], s_minute);

        Assert.AreEqual((0, Path + "\n"), (result.ExitCode, result.Output), result.Error);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.OSX)]
    public void Process_IsStoppedAfterItsTime()
    {
        Assert.IsNull(Processes.Run("/bin/sleep", ["600"], TimeSpan.FromMilliseconds(200)).ExitCode);
    }

    [TestMethod]
    public void Windows_GoesThroughAFile()
    {
        Host host = new(
            """{"processId":7,"version":"16.0","build":"20625","osVersion":"10.0.26100.0"}""",
            """{"slides":3,"slideWidth":960.0,"readOnly":true}""",
            "{}",
            "{}",
            "{}");
        using (WindowsPowerPointSession session = new(() => host, static _ => Assert.Fail("PowerPoint was stopped.")))
        {
            Assert.AreEqual(new PowerPointInfo("16.0", "20625", "10.0.26100.0"), session.Start(s_minute));
            Assert.AreEqual(new OpenedFile(3, 960, true), session.Open(@"C:\work\ü 1.pptx", s_minute));
            session.Export("slide", @"C:\work\pages", 1920, s_minute);
            session.Close(s_minute);
        }

        Assert.AreEqual("start open export close end", string.Join(' ', host.Lines.Select(static line => (string)JsonNode.Parse(line)!["op"]!)));
        Assert.AreEqual(@"C:\work\ü 1.pptx", (string?)JsonNode.Parse(host.Lines[1])!["path"]);
        Assert.IsTrue(host.Lines.All(static line => line.All(char.IsAscii)), "The code page of the console must not matter.");
        Assert.AreEqual(1920, (int?)JsonNode.Parse(host.Lines[2])!["width"]);
    }

    [TestMethod]
    [DataRow("""{"error":"refused","message":"PowerPoint found a problem with content."}""", PowerPointFailure.Refused)]
    [DataRow("""{"error":"foreign","message":"x"}""", PowerPointFailure.ForeignPresentation)]
    [DataRow("""{"error":"unsupported","message":"x"}""", PowerPointFailure.Unsupported)]
    [DataRow("""{"error":"unavailable","message":"x"}""", PowerPointFailure.Unavailable)]
    [DataRow("no json", PowerPointFailure.Unavailable)]
    [DataRow(null, PowerPointFailure.NoAnswer)]
    public void Windows_ErrorsAreToldApart(string? answer, object failure)
    {
        using WindowsPowerPointSession session = new(() => new Host("""{"processId":7}""", answer), static _ => { });
        _ = session.Start(s_minute);

        Assert.AreEqual(failure, Assert.ThrowsExactly<PowerPointException>(() => session.Open("x", s_minute)).Failure);
    }

    // After a hang the session ends the PowerPoint that it started, by its process ID, and starts another.
    [TestMethod]
    public void Windows_StartsAgainAfterAHang()
    {
        Queue<Host> hosts = new([new Host("""{"processId":7}""", null), new Host("""{"processId":8}""", "{}")]);
        List<int> stopped = [];
        using WindowsPowerPointSession session = new(hosts.Dequeue, stopped.Add);
        _ = session.Start(s_minute);
        _ = Assert.ThrowsExactly<PowerPointException>(() => session.Open("x", s_minute));

        Assert.IsTrue(session.Restart(s_minute));

        CollectionAssert.AreEqual((int[])[7], stopped);
        _ = session.Open("y", s_minute);
    }

    private sealed class Scripts(params string[] outputs)
    {
        private int _next;

        public List<string> Arguments { get; } = [];

        public ScriptResult Run(string script, IReadOnlyList<string> arguments, TimeSpan timeout)
        {
            Arguments.Add(string.Join(' ', arguments));
            return new ScriptResult(0, outputs[_next++], string.Empty);
        }
    }

    private sealed class Host(params string?[] answers) : ILineHost
    {
        private int _next;

        public List<string> Lines { get; } = [];

        public string? Exchange(string line, TimeSpan timeout)
        {
            Lines.Add(line);
            return _next < answers.Length ? answers[_next++] : null;
        }

        public void Dispose()
        {
        }
    }
}
