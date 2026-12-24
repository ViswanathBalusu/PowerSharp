// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Objects;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.SecurityScanning.Fixtures;

/// <summary>Files with one problem for each of PSL4030 to PSL4034, and files that only look like one (TR-ENH-010). Every deck is saved and loaded, as a scan gets it.</summary>
internal static class SecurityDeckBuilder
{
    /// <summary>A text that every payload has, so that a test can look for it in a report.</summary>
    public const string Payload = "zq-payload";

    /// <summary>The files with a problem, by rule.</summary>
    public static IReadOnlyDictionary<string, Func<Presentation>[]> Problems { get; } = new Dictionary<string, Func<Presentation>[]>(StringComparer.Ordinal)
    {
        ["PSL4030"] = [static () => WithMacro("Sub Auto_Open()\r\nMsgBox \"" + Payload + "\"\r\nEnd Sub"), static () => WithMacro("Sub Auto_Close()\r\nEnd Sub")],
        ["PSL4031"] =
        [
            static () => ScanDecks.WithFile([0x4D, 0x5A, .. System.Text.Encoding.ASCII.GetBytes(Payload)], "report.pdf"),
            static () => ScanDecks.WithFile("WScript.Echo \"zq-payload\""u8.ToArray(), "a.vbs"),
        ],
        ["PSL4032"] = [static () => WithLinkedObject("http://example.com/a.xlsx"), static () => WithLinkedObject("ftp://example.com/a.xlsx")],
        ["PSL4033"] =
        [
            static () => ScanDecks.WithLink("Click", "javascript:alert('" + Payload + "')"),
            static () => ScanDecks.WithLink("Click", "vbscript:MsgBox(1)"),
            static () => ScanDecks.WithLink("Click", "file:///c:/tools/a.exe"),
        ],
        ["PSL4034"] = [static () => ScanDecks.WithLink("www.example.com", "https://evil.test/" + Payload), static () => ScanDecks.WithLink("https://example.com/login", "https://example.com.evil.test/")],
    };

    /// <summary>The files that are harmless and look like a problem, by name.</summary>
    public static IReadOnlyDictionary<string, Func<Presentation>> Harmless { get; } = new Dictionary<string, Func<Presentation>>(StringComparer.Ordinal)
    {
        ["a PPTM without macros"] = static () => Load(ScanDecks.Create()),
        ["an HTTPS link whose text matches"] = static () => ScanDecks.WithLink("www.example.com", "https://example.com/about"),
        ["a link whose text is no address"] = static () => ScanDecks.WithLink("Read more", "https://example.com/about"),
        ["a mail link"] = static () => ScanDecks.WithLink("Write to us", "mailto:info@example.com"),
        ["a renamed text file"] = static () => ScanDecks.WithFile("Only text."u8.ToArray(), "notes.data"),
        ["a text file that names a program"] = static () => ScanDecks.WithFile("Start setup.exe."u8.ToArray(), "setup.exe.txt"),
        ["an object linked with HTTPS"] = static () => WithLinkedObject("https://example.com/a.xlsx"),
        ["a macro that a person starts"] = static () => WithMacro("Sub OpenReport()\r\n' Auto_Open is not here\r\nEnd Sub"),
    };

    public static Presentation Load(Presentation deck)
    {
        using (deck)
        {
            using var file = new MemoryStream();
            deck.Save(file, DocumentFormat.Pptm);
            return ObjectDecks.Load(file.ToArray());
        }
    }

    private static Presentation WithMacro(string source)
    {
        Presentation deck = ScanDecks.Create();
        deck.EnsureVbaProject().Modules.AddStandardModule("Start").SourceCode = source;
        return deck;
    }

    private static Presentation WithLinkedObject(string address)
    {
        Presentation deck = ScanDecks.Create();
        deck.Slides[0].Shapes.Shapes.Add(new OleObjectFrame(new LinkedOle(new Uri(address), false)) { ProgId = "Excel.Sheet.12" });
        return deck;
    }
}
