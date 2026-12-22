// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Media;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Media.Captions;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-061")]
[Requirement("FR-MED-062")]
[Requirement("TR-MED-003")]
public sealed class WebVttParserTests
{
    private static WebVttDocument Parse(string text)
    {
        return WebVttDocument.Parse(Encoding.UTF8.GetBytes(text));
    }

    [TestMethod]
    public void Parse_CuesWithIdentifiersSettingsAndHours_AreRead()
    {
        WebVttDocument document = Parse("\uFEFFWEBVTT kind\r\n\r\nintro\r\n00:01.500 --> 00:04.000 align:start line:-1 position:10%,line-left size:50%\r\nHello\r\nworld\r\n\r\n01:02:03.004 --> 100:00:00.000\nBye\n");

        Assert.IsTrue(document.IsValid, string.Join(';', document.Errors));
        Assert.HasCount(2, document.Cues);
        Assert.AreEqual(new WebVttCue("intro", TimeSpan.FromMilliseconds(1500), TimeSpan.FromSeconds(4), "align:start line:-1 position:10%,line-left size:50%", "Hello\nworld"), document.Cues[0]);
        Assert.AreEqual(new TimeSpan(0, 1, 2, 3, 4), document.Cues[1].Start);
        Assert.AreEqual(TimeSpan.FromHours(100), document.Cues[1].End);
    }

    [TestMethod]
    public void Parse_NoteStyleAndRegionBlocks_AreNotCues()
    {
        WebVttDocument document = Parse("WEBVTT\n\nNOTE a comment\nwith two lines\n\nSTYLE\n::cue { color: red }\n\nREGION\nid:top width:40% lines:3 regionanchor:0%,100% viewportanchor:10%,90% scroll:up\n\nNOTE\n\n00:00.000 --> 00:01.000 region:top vertical:rl\nx\n");

        Assert.IsTrue(document.IsValid, string.Join(';', document.Errors));
        Assert.HasCount(1, document.Cues);
        Assert.AreEqual("::cue { color: red }", document.StyleSheets.Single());
        Assert.HasCount(1, document.Regions);
    }

    [TestMethod]
    [DataRow("WEBVT\n\n00:00.000 --> 00:01.000\nx\n", 1)]
    [DataRow("WEBVTTX\n", 1)]
    [DataRow("", 1)]
    [DataRow("WEBVTT\nheader\n", 2)]
    [DataRow("WEBVTT\n\n00:00.00 --> 00:01.000\nx\n", 3)]
    [DataRow("WEBVTT\n\n00:60.000 --> 01:01.000\nx\n", 3)]
    [DataRow("WEBVTT\n\n00:00,000 --> 00:01,000\nx\n", 3)]
    [DataRow("WEBVTT\n\n00:05.000 --> 00:01.000\nx\n", 3)]
    [DataRow("WEBVTT\n\nid\n00:00.000 -> 00:01.000\n", 3)]
    [DataRow("WEBVTT\n\njust text\n", 3)]
    [DataRow("WEBVTT\n\n00:00.000 --> 00:01.000 align:middle\nx\n", 3)]
    [DataRow("WEBVTT\n\n00:00.000 --> 00:01.000 size:101%\nx\n", 3)]
    [DataRow("WEBVTT\n\n00:00.000 --> 00:01.000 line:1.\nx\n", 3)]
    [DataRow("WEBVTT\n\n00:00.000 --> 00:01.000 position:5\nx\n", 3)]
    [DataRow("WEBVTT\n\n00:00.000 --> 00:01.000 vertical:up\nx\n", 3)]
    [DataRow("WEBVTT\n\n00:00.000 --> 00:01.000 colour:red\nx\n", 3)]
    [DataRow("WEBVTT\n\n00:00.000 --> 00:01.000 size:1% size:2%\nx\n", 3)]
    [DataRow("WEBVTT\n\n00:00.000 --> 00:01.000\nx\n00:02.000 --> 00:03.000\ny\n", 5)]
    [DataRow("WEBVTT\n\n00:00.000 --> 00:01.000\nx\n\nSTYLE\n::cue {}\n", 6)]
    [DataRow("WEBVTT\n\nREGION\nid:a width:200%\n", 4)]
    public void Parse_BrokenRule_ReportsTheLine(string text, int line)
    {
        WebVttDocument document = Parse(text);

        Assert.IsFalse(document.IsValid);
        Assert.AreEqual(line, document.Errors[0].Line, document.Errors[0].Message);
    }

    [TestMethod]
    public void Parse_NotUtf8_ReportsTheLine()
    {
        var document = WebVttDocument.Parse([.. "WEBVTT\n\n00:00.000 --> 00:01.000\n"u8, 0xE9, (byte)'\n']);

        Assert.AreEqual(4, document.Errors.Single().Line);
    }

    [TestMethod]
    public void GetPlainText_MarkupAndReferences_AreStrippedAndDecoded()
    {
        WebVttDocument document = Parse("WEBVTT\n\n00:00.000 --> 00:01.000\n<v Ann><c.loud>A &amp; B</c></v> <00:00.500><i>&lt;x&gt;</i> <ruby>k<rt>r</rt></ruby> <lang en>&#65; &bogus &</lang> <b\n\n00:01.000 --> 00:02.000\nnext\n");

        Assert.AreEqual("A & B <x> kr A &bogus & \nnext", document.GetPlainText());
    }

    [TestMethod]
    public void Parse_LargerThanTheLimit_IsRefused()
    {
        byte[] data = new byte[(10 * 1024 * 1024) + 1];
        "WEBVTT\n"u8.CopyTo(data);

        Assert.AreEqual(0, WebVttDocument.Parse(data).Errors.Single().Line);
    }
}
