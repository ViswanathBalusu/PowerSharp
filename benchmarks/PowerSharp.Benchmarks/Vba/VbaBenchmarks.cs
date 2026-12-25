// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Vba;
using PowerSharp.Vba.Risk;

namespace PowerSharp.Benchmarks.Vba;

/// <summary>
/// T33.10.05: the parse of a VBA project of 2 MB with 50 modules (under 40 ms, NFR-VBA-001), decompression (at least 200 MB/s, NFR-VBA-002), the load of a presentation
/// whose project is not looked at (NFR-VBA-003) and the risk scan of 2 MB (under 20 ms, NFR-VBA-004).
/// </summary>
/// <remarks>
/// The benchmarks go through the public API, so <c>vba.parse.2MB</c> also opens the compound file, and <c>vba.decompress.16MB</c> also opens it and decodes the text: 16 MB
/// in under 80 ms are 200 MB/s of output. <c>vba.load.untouched</c> and <c>vba.load.accessed</c> load the same presentation; the first has to cost less by the time of the parse.
/// </remarks>
internal static class VbaBenchmarks
{
    private const int ModuleCount = 50;
    private const int ProjectChars = 2_000_000;
    private const int LargeModuleChars = 16_000_000;

    public static IEnumerable<IBenchmark> Create()
    {
        var project = new Lazy<byte[]>(static () => Build(ModuleCount, ProjectChars / ModuleCount));
        var large = new Lazy<byte[]>(static () => Build(1, LargeModuleChars));
        var deck = new Lazy<byte[]>(() => Deck(project.Value));

        yield return Micro.Of("vba.parse.2MB", "vba", () => project.Value, static bytes => Parse(bytes, ModuleCount), "NFR-VBA-001");
        yield return Micro.Of("vba.decompress.16MB", "vba", () => large.Value, static bytes => Parse(bytes, 1), "NFR-VBA-002");
        yield return Micro.Of("vba.load.untouched", "vba", () => deck.Value, static bytes => Load(bytes, access: false), "NFR-VBA-003");
        yield return Micro.Of("vba.load.accessed", "vba", () => deck.Value, static bytes => Load(bytes, access: true));
        yield return Micro.Of("vba.scan.2MB", "vba", () => VbaProject.FromBinary(project.Value), static project => _ = MacroScanner.Scan(project), "NFR-VBA-004");
    }

    private static void Parse(byte[] bytes, int modules)
    {
        if (VbaProject.FromBinary(bytes).Modules.Count != modules)
        {
            throw new InvalidOperationException("The project was read without its modules.");
        }
    }

    private static void Load(byte[] deck, bool access)
    {
        using var presentation = Presentation.Load(deck, new LoadOptions { Format = DocumentFormat.Pptm });
        if (access && presentation.VbaProject is not { Modules.Count: ModuleCount })
        {
            throw new InvalidOperationException("The presentation was read without its project.");
        }
    }

    private static byte[] Deck(byte[] project)
    {
        using var presentation = Presentation.Create();
        presentation.VbaProject = VbaProject.FromBinary(project);
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptm);
        return output.ToArray();
    }

    // Code as people write it: declarations, calls, comments, strings and continued lines, with numbers that change so that it does not compress to nothing.
    private static byte[] Build(int modules, int charsPerModule)
    {
        var project = new VbaProject("Benchmark");
        var text = new StringBuilder(charsPerModule + 512);
        for (int module = 1; module <= modules; module++)
        {
            text.Clear();
            for (int procedure = 0; text.Length < charsPerModule; procedure++)
            {
                text.Append(CultureInfo.InvariantCulture, $"Public Function Calculate{procedure}(ByVal value As Double, Optional ByVal factor As Double = {procedure % 97}) As Double\r\n");
                text.Append(CultureInfo.InvariantCulture, $"    ' Step {procedure * 7919 % 10007}: the total of the rows\r\n    Dim total As Double, i As Long\r\n");
                text.Append(CultureInfo.InvariantCulture, $"    For i = 1 To {procedure * 31 % 1009}\r\n        total = total + value * factor / (i + {procedure * 13 % 89})\r\n    Next i\r\n");
                text.Append(CultureInfo.InvariantCulture, $"    If total > {procedure * 104729 % 99991} Then Debug.Print \"Large: \" & Format$(total, \"0.00\") & _\r\n        \" in row {procedure}\"\r\n");
                text.Append(CultureInfo.InvariantCulture, $"    Calculate{procedure} = total\r\nEnd Function\r\n\r\n");
            }

            project.Modules.AddStandardModule(string.Create(CultureInfo.InvariantCulture, $"Module{module}")).SourceCode = text.ToString();
        }

        return project.ToBinary();
    }
}
