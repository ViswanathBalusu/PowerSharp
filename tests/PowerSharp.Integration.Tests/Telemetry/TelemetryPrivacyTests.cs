// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Native;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Backends;
using PowerSharp.RichText;
using PowerSharp.Security;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Integration.Tests.Telemetry;

/// <summary>
/// T35.16.07: the telemetry has no content, path or file name unless the caller asks for it (NFR-NFR-272), a sink of the library holds no lock while it
/// calls the code of the user (NFR-NFR-273), and the native core counts through the managed instruments (NFR-NFR-274).
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Integration)]
public sealed partial class TelemetryPrivacyTests
{
    // Every text that the user chose has this word in it.
    private const string Marker = "Zanzibar";

    [GeneratedRegex(@"\b(e?println|e?print|dbg|log::\w+|tracing::\w+|syslog)!", RegexOptions.CultureInvariant)]
    private static partial Regex RustPrintPattern();

    [TestMethod]
    [Requirement("NFR-NFR-272")]
    public async Task Operations_ByDefault_RecordNoContentPathOrFileName()
    {
        using var directory = new TestTempDirectory();
        _ = Directory.CreateDirectory(directory.GetPath(Marker + " folder"));
        using var recorder = new TelemetryRecorder();
        foreach ((DocumentFormat format, string extension) in ((DocumentFormat, string)[])[(DocumentFormat.Pptx, ".pptx"), (DocumentFormat.Odp, ".odp"), (DocumentFormat.Ppt, ".ppt")])
        {
            string path = directory.GetPath(Marker + " folder", Marker + " file" + extension);
            using (Presentation written = Deck())
            {
                written.Save(path);
            }

            using (var loaded = Presentation.Load(path))
            {
                using (RenderedImage image = loaded.Slides[0].RenderToImage())
                {
                }

                loaded.SaveAsPdf(directory.GetPath(Marker + " folder", Marker + ".pdf"));
                using var output = new MemoryStream();
                await loaded.SaveAsync(output, format);
            }

            Fail(path, extension);
        }

        AssertSpans(recorder, "powersharp.load", "powersharp.save", "powersharp.decrypt", "powersharp.font.resolve", "powersharp.render.page", "powersharp.export.page");
        IReadOnlyList<string> texts = recorder.Texts();
        Assert.Contains("error.type=" + typeof(InvalidPasswordException).FullName, texts);
        Assert.Contains("error.type=" + typeof(FileNotFoundException).FullName, texts);
        string[] leaks =
        [
            .. texts.Where(text => text.Contains(Marker, StringComparison.OrdinalIgnoreCase)
                || text.Contains(directory.Path, StringComparison.OrdinalIgnoreCase)
                || text.Contains(Path.GetFileName(directory.Path), StringComparison.OrdinalIgnoreCase)
                || text.Contains("exception.message", StringComparison.Ordinal)
                || text.Contains("powersharp.diagnostic.message", StringComparison.Ordinal)).Distinct(),
        ];
        Assert.IsEmpty(leaks, string.Join(Environment.NewLine, leaks));
    }

    [TestMethod]
    [Requirement("NFR-NFR-272")]
    public void Messages_AreRecordedWhenTheCallerOptsIn()
    {
        using var directory = new TestTempDirectory();
        string path = directory.WriteAllBytes(Marker + ".pptx", [.. "PK\u0003\u0004 not a package"u8]);
        using var recorder = new TelemetryRecorder();

        foreach (bool include in (bool[])[false, true])
        {
            _ = Assert.Throws<PowerSharpException>(() => Presentation.Load(path, new LoadOptions { Diagnostics = new DiagnosticsOptions { IncludeMessagesInTelemetry = include } }));
        }

        Activity[] loads = [.. recorder.Spans.Where(static span => span.OperationName == "powersharp.load")];
        Assert.HasCount(2, loads);
        Assert.IsFalse(HasMessage(loads[0]));
        Assert.IsTrue(HasMessage(loads[1]), "the message that the caller asked for");
    }

    [TestMethod]
    [Requirement("NFR-NFR-273")]
    public void DefaultSink_IsOffAndHoldsNoState()
    {
        IDiagnosticsSink sink = new DiagnosticsOptions().Sink;

        Assert.AreSame(DiagnosticsSinks.Null, sink);
        Assert.IsFalse(sink.IsEnabled(DiagnosticSeverity.Error));
        Assert.IsEmpty(sink.GetType().GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Default, CooperativeCancellation = true)]
    [Requirement("NFR-NFR-273")]
    public void SinksOfTheLibrary_HoldNoLockWhileTheyCallTheUser()
    {
        Diagnostic diagnostic = new()
        {
            Code = DiagnosticCode.Parse("PS0411"),
            Severity = DiagnosticSeverity.Warning,
            Category = DiagnosticCategory.DataLoss,
            Message = "A value was repaired.",
        };
        IDiagnosticsSink? shared = null;
        var collecting = new CollectingDiagnosticsSink();
        int calls = 0;
        IDiagnosticsSink callback = DiagnosticsSinks.Callback(_ =>
        {
            // Another thread uses the same sinks while this one is in the code of the user. It would wait for ever for a lock that is held here.
            if (Interlocked.Increment(ref calls) == 1)
            {
                var other = new Thread(() => shared!.Report(diagnostic)) { IsBackground = true };
                other.Start();
                Assert.IsTrue(other.Join(TimeSpan.FromSeconds(30)), "a sink held a lock while it called the user");
            }

            return DiagnosticAction.Continue;
        });
        shared = DiagnosticsSinks.Escalating(DiagnosticsSinks.Filter(DiagnosticsSinks.Composite(collecting, callback, DiagnosticsSinks.Null), DiagnosticSeverity.Info), DiagnosticSeverity.Error);

        Assert.AreEqual(DiagnosticAction.Continue, shared.Report(diagnostic));

        Assert.AreEqual(2, calls);
        Assert.HasCount(2, collecting.Diagnostics);
    }

    [TestMethod]
    [Requirement("NFR-NFR-274")]
    public void NativeRender_IsCountedByTheManagedInstruments()
    {
        using Presentation presentation = Deck();
        using var recorder = new TelemetryRecorder();
        RasterBackendRegistry backends = RasterBackendRegistry.ManagedOnly.WithNative(NativeRenderCore.CreateFactory());

        using RenderedImage image = presentation.Slides[0].RenderToImage(new RasterOptions
        {
            Backend = RasterBackendKind.Native,
            BackendOptions = new RasterBackendOptions { Backends = backends },
        });

        // A computer without the library draws the page with the managed backend, and that is counted too.
        string backend = image.Backend == RasterBackendKind.Native ? "native" : "managed";
        TelemetryRecorder.Measurement page = recorder.Measurements.Single(static measurement => measurement.Instrument == PowerSharpTelemetry.InstrumentNames.PagesRendered);
        Assert.AreEqual(1d, page.Value);
        Assert.AreEqual(backend, page.Tag(PowerSharpTelemetry.TagNames.Backend));
        Assert.AreEqual(backend == "native" ? 0d : 1d, recorder.Sum(PowerSharpTelemetry.InstrumentNames.NativeFallbacks));
    }

    [TestMethod]
    [Requirement("NFR-NFR-274")]
    public void NativeCore_WritesNoLogOfItsOwn()
    {
        string crates = Path.Combine(Root(), "native", "crates");
        List<string> found = [];
        int files = 0;
        foreach (string file in Directory.EnumerateFiles(crates, "*.rs", SearchOption.AllDirectories))
        {
            string[] folders = Path.GetRelativePath(crates, file).Split(Path.DirectorySeparatorChar);
            if (folders.Length < 3 || folders[1] != "src")
            {
                continue;
            }

            files++;
            found.AddRange(File.ReadLines(file).Where(static line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal) && RustPrintPattern().IsMatch(line)).Select(line => string.Join('/', folders) + ": " + line.Trim()));
        }

        Assert.IsGreaterThan(5, files, "the scan finds the sources of the core");
        Assert.IsEmpty(found, string.Join(Environment.NewLine, found));
    }

    // Loads that fail in several ways, all of them with exceptions that name the file or the content.
    private static void Fail(string path, string extension)
    {
        _ = Assert.ThrowsExactly<FileNotFoundException>(() => Presentation.Load(path + " missing" + extension));
        byte[] content = File.ReadAllBytes(path);
        string damaged = path + " damaged" + extension;
        File.WriteAllBytes(damaged, content[..(content.Length / 2)]);
        try
        {
            using var repaired = Presentation.Load(damaged);
        }
        catch (Exception exception) when (exception is PowerSharpException or IOException)
        {
            // Either is fine: a repair tells its diagnostics to the span, and a failure its type.
        }

        string locked = path + " locked" + extension;
        using (Presentation secret = Deck())
        using (var password = SecretValue.FromChars(Marker + " password"))
        {
            secret.Security.SetPassword(password);
            secret.Save(locked);
        }

        using var wrong = SecretValue.FromChars(Marker + " wrong");
        _ = Assert.ThrowsExactly<InvalidPasswordException>(() => Presentation.Load(locked, new LoadOptions { Password = wrong }));
    }

    private static Presentation Deck()
    {
        var presentation = Presentation.Create();
        presentation.Properties.Core.Title = Marker + " title";
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        AutoShape box = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(4), Length.FromInches(1)), Marker + " text");
        box.Name = Marker + " shape";
        box.AltText = Marker + " description";
        box.TextBody!.Paragraphs[0].Runs.First().Properties.Latin = new TextFont(Marker + " Sans");
        return presentation;
    }

    private static bool HasMessage(Activity span)
    {
        return span.Events.Any(static happened => happened.Tags.Any(static tag => tag.Key is "exception.message" or "powersharp.diagnostic.message"));
    }

    private static void AssertSpans(TelemetryRecorder recorder, params string[] names)
    {
        HashSet<string> seen = [.. recorder.Spans.Select(static span => span.OperationName)];
        foreach (string name in names)
        {
            Assert.Contains(name, seen);
        }
    }

    private static string Root([CallerFilePath] string here = "")
    {
        // A build on GitHub writes other source paths into the program, so the folder of the program counts too.
        foreach (string start in (string[])[Path.GetDirectoryName(here)!, AppContext.BaseDirectory])
        {
            for (string? folder = start; folder is not null; folder = Path.GetDirectoryName(folder))
            {
                if (File.Exists(Path.Combine(folder, "PowerSharp.slnx")))
                {
                    return folder;
                }
            }
        }

        throw new InvalidOperationException("PowerSharp.slnx was not found.");
    }
}
