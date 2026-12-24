// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Formats;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Transitions;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Conformance.Odf;

/// <summary>
/// The round trip PPTX to ODP to PPTX of the corpus with the markers of PowerSharp (T23.19.03, spec 23 TR-ODP-005): masters, layouts, sections, slides and shapes come back, and what
/// is not as it was has a loss in the conversion report for the same element.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-ODP-005")]
[Requirement("FR-ODP-412")]
public sealed class LosslessOdpRoundTripTests
{
    private const string Rule = "ODP-LOSSLESS";
    private const int ShownFindings = 60;

    // ODF writes lengths in millimetres with a limited number of digits, so a frame may move by this much: 0.02 mm.
    private const long ToleranceEmu = 720;

    // An object that is written as something else: whatever is different about the element follows from it.
    private static readonly string[] s_replaced = ["PS2347", "PS2348", "PS2349", "PS2359"];

    // The losses that explain a difference of an aspect: a code, or a code with a feature. An aspect that is not here has to come back unless the object was replaced.
    private static readonly Dictionary<string, string[]> s_explains = new(StringComparer.Ordinal)
    {
        ["sections"] = ["PS2352"],
        ["comments"] = ["PS2353"],
        ["transition"] = ["PS2355"],
        ["effects"] = ["PS2354"],
        ["placeholder"] = ["PS2360"],
        ["click action"] = ["PS2361"],
        ["rotation"] = ["PS2366", "PS2305:table.rotation"],
        ["text"] = ["PS2325", "PS2326", "PS2346"],
        ["table text"] = ["PS2325", "PS2326", "PS2346"],
        ["notes"] = ["PS2325", "PS2326", "PS2346"],
        ["fill"] = ["PS2343", "PS2344"],
        ["chart"] = ["PS2325:chart.contour", "PS2325:chart.wireframe", "PS2325:chart.combination", "PS2325:chart.class", "PS2325:chart.bubble3D"],
        ["kind"] = ["PS2305:shape.textBox", "PS2350:media.source"],
        ["unused layout"] = ["PS2305:layout.unused"],
        ["masters"] = ["PS2305:master.unused"],
    };

    /// <summary>Gets or sets the context of the running test.</summary>
    public required TestContext TestContext { get; set; }

    /// <summary>The manifest ID of each PPTX file that a consumer opens without a repair.</summary>
    public static IEnumerable<string> Files()
    {
        return CorpusApi.Query("format:pptx and not hostile and not malformed").Select(static file => file.Id);
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void DeckOfTheCorpus_ComesBackOrIsReported(string id)
    {
        CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        using var source = Presentation.Load(file.ReadAllBytes(), new LoadOptions { Format = DocumentFormat.Pptx });
        var options = new SaveOptions { Odp = new OdpSaveOptions { Extensions = OdfExtensions.LibreOffice | OdfExtensions.PowerSharpRoundTrip } };
        var comparison = new Comparison(OdfConversionPlanner.ListLosses(source, options, DocumentFormat.Odp, TestContext.CancellationToken));
        using Presentation result = ThroughOdp(source, options);

        comparison.Compare(source, result);

        var report = new RoundTripFileResult(
            id,
            comparison.Failures.Count == 0 ? RoundTripOutcome.Passed : RoundTripOutcome.Failed,
            comparison.Failures,
            comparison.Accepted,
            comparison.Accepted.GroupBy(static finding => finding.AcceptedByRule!, StringComparer.Ordinal).ToDictionary(static group => group.Key, static group => group.Count(), StringComparer.Ordinal),
            false,
            null);
        WriteReport(id, report);
        Assert.AreEqual(RoundTripOutcome.Passed, report.Outcome, $"{id}: {comparison.Failures.Count} differences without a loss:\n{string.Join("\n", comparison.Failures.Take(ShownFindings))}");
    }

    private static Presentation ThroughOdp(Presentation source, SaveOptions options)
    {
        using var odp = new MemoryStream();
        source.Save(odp, DocumentFormat.Odp, options);
        odp.Position = 0;
        using var loaded = Presentation.Load(odp);
        using var pptx = new MemoryStream();
        loaded.Save(pptx, DocumentFormat.Pptx);
        return Presentation.Load(pptx.ToArray());
    }

    private void WriteReport(string id, RoundTripFileResult report)
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "reports", "odp-lossless", string.Concat(id.Select(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' ? c : '_')));
        DiffReportWriter.Write(folder, "odp", [report, report with { Id = id + " (reported losses)", Failures = report.Accepted }]);
        TestContext.AddResultFile(Path.Combine(folder, "differences.json"));
    }

    /// <summary>Compares two presentations and looks for a loss for each difference.</summary>
    private sealed class Comparison
    {
        private readonly Dictionary<string, SortedSet<string>> _losses = new(StringComparer.Ordinal);
        private string _part = "(presentation)";

        public Comparison(IReadOnlyList<ConversionLoss> losses)
        {
            foreach (ConversionLoss loss in losses)
            {
                string key = loss.Target is { } target ? target.WithRange(null).ToString() : string.Empty;
                if (!_losses.TryGetValue(key, out SortedSet<string>? codes))
                {
                    _losses.Add(key, codes = new SortedSet<string>(StringComparer.Ordinal));
                }

                _ = codes.Add(loss.Code);
                _ = codes.Add(loss.Code + ":" + loss.Feature);
            }
        }

        public List<RoundTripFinding> Failures { get; } = [];

        public List<RoundTripFinding> Accepted { get; } = [];

        public void Compare(Presentation source, Presentation result)
        {
            Check(null, "slide size", Show(source.SlideSize.Width.Emu, source.SlideSize.Height.Emu), Show(result.SlideSize.Width.Emu, result.SlideSize.Height.Emu));
            Check(null, "title", source.Properties.Core.Title ?? string.Empty, result.Properties.Core.Title ?? string.Empty);
            Check(null, "sections", Sections(source), Sections(result));
            Check(null, "masters", Count(source.Masters.Count), Count(result.Masters.Count));
            for (int i = 0; i < Math.Min(source.Masters.Count, result.Masters.Count); i++)
            {
                SlideMaster before = source.Masters[i];
                SlideMaster after = result.Masters[i];
                _part = "master " + Count(i + 1);
                Check(before, "name", before.Name ?? string.Empty, after.Name ?? string.Empty);
                ComparePage(before, after);
                CompareLayouts(source, before, after, "master " + Count(i + 1) + " layout ");
            }

            _part = "(presentation)";
            Check(null, "slides", Count(source.Slides.Count), Count(result.Slides.Count));
            for (int i = 0; i < Math.Min(source.Slides.Count, result.Slides.Count); i++)
            {
                Slide before = source.Slides[i];
                Slide after = result.Slides[i];
                _part = "slide " + Count(i + 1);
                Check(before, "hidden", before.Hidden.ToString(), after.Hidden.ToString());
                Check(before, "layout", LayoutOf(source, before), LayoutOf(result, after));
                Check(before, "notes", NotesOf(before), NotesOf(after));
                Check(before, "comments", Count(before.Comments.Count), Count(after.Comments.Count));
                Check(before, "transition", TransitionOf(before), TransitionOf(after));
                Check(before, "effects", EffectsOf(before), EffectsOf(after));
                ComparePage(before, after);
            }
        }

        // A layout that no slide has is left out, which the report says (FR-ODP-374). The others come back in their order.
        private void CompareLayouts(Presentation source, SlideMaster before, SlideMaster after, string part)
        {
            var left = new Queue<SlideLayout>(after.Layouts);
            foreach (SlideLayout layout in before.Layouts)
            {
                _part = part + layout.Name;
                if (left.TryPeek(out SlideLayout? other) && other.Name == layout.Name)
                {
                    _ = left.Dequeue();
                    Check(layout, "layout type", layout.LayoutType.ToString(), other.LayoutType.ToString());
                    ComparePage(layout, other);
                }
                else
                {
                    Report(layout, null, source.Slides.Any(slide => ReferenceEquals(slide.Layout, layout)) ? "layout" : "unused layout", layout.Name, null);
                }
            }

            foreach (SlideLayout extra in left)
            {
                _part = part + extra.Name;
                Report(before, null, "added layout", null, extra.Name);
            }
        }

        private void ComparePage(SlideBase before, SlideBase after)
        {
            CompareShapes(before, before.Shapes.Shapes, after.Shapes.Shapes, "/");
        }

        // Shapes are compared in their order. When the number differs, the names find the ones that belong together.
        private void CompareShapes(ModelNode owner, ShapeCollection before, ShapeCollection after, string path)
        {
            var left = new List<Shape>(after);
            foreach (Shape shape in before)
            {
                int place = before.Count == after.Count ? 0 : left.FindIndex(other => other.Name == shape.Name);
                string own = path + shape.Name + "[" + Count(shape.ZIndex + 1) + "]";
                if (place < 0 || left.Count == 0)
                {
                    Report(shape, own, "shape", shape.Kind + " " + shape.Name, null);
                    continue;
                }

                Shape other = left[place];
                left.RemoveAt(place);
                CompareShape(shape, other, own);
            }

            foreach (Shape extra in left)
            {
                Report(owner, path + extra.Name, "added shape", null, extra.Kind + " " + extra.Name);
            }
        }

        private void CompareShape(Shape before, Shape after, string path)
        {
            Check(before, "kind", before.Kind.ToString(), after.Kind.ToString(), path);
            Check(before, "name", before.Name, after.Name, path);
            Check(before, "alt text", before.AltText ?? string.Empty, after.AltText ?? string.Empty, path);
            Check(before, "hidden", before.IsHidden.ToString(), after.IsHidden.ToString(), path);
            Check(before, "placeholder", before.Placeholder?.Type.ToString() ?? string.Empty, after.Placeholder?.Type.ToString() ?? string.Empty, path);
            Check(before, "click action", ActionOf(before.ClickAction), ActionOf(after.ClickAction), path);
            CompareFrame(before, after, path);
            Check(before, "geometry", GeometryOf(before), GeometryOf(after), path);
            Check(before, "text", TextOf(before), TextOf(after), path);
            Check(before, "fill", FillOf(before), FillOf(after), path);
            switch (before, after)
            {
                case (GroupShape group, GroupShape other):
                    CompareShapes(before, group.Shapes, other.Shapes, path + "/");
                    break;
                case (Table table, Table other):
                    Check(before, "table size", Count(table.Rows.Count) + "x" + Count(table.Columns.Count), Count(other.Rows.Count) + "x" + Count(other.Columns.Count), path);
                    long[] grid = GridOf(table);
                    long[] otherGrid = GridOf(other);

                    // A row without a height is as high as its text; the least height that is read is one point.
                    if (grid.Length == otherGrid.Length && grid.Zip(otherGrid).Any(static pair => Math.Abs(pair.First - pair.Second) > (pair.First == 0 ? Length.EmuPerPoint : ToleranceEmu)))
                    {
                        Report(before, path, "table grid", Show(grid), Show(otherGrid));
                    }

                    Check(before, "table text", TextOf(table), TextOf(other), path);
                    break;
                case (ChartFrame chart, ChartFrame other):
                    Check(before, "chart", ChartOf(chart.Chart), ChartOf(other.Chart), path);
                    break;
                case (PictureFrame picture, PictureFrame other):
                    Check(before, "image", picture.Image is null ? "none" : "image", other.Image is null ? "none" : "image", path);
                    break;
            }
        }

        private void CompareFrame(Shape before, Shape after, string path)
        {
            ShapeFrame? left = before.GetEffectiveFrame().Value;
            ShapeFrame? right = after.GetEffectiveFrame().Value;
            if (left is not { } a || right is not { } b)
            {
                Check(before, "frame", left is null ? "none" : "frame", right is null ? "none" : "frame", path);
                return;
            }

            // The size of a table is that of its columns and rows, whatever its frame says.
            bool isClose = Close(a.X.Emu, b.X.Emu) && Close(a.Y.Emu, b.Y.Emu) && (before is Table || (Close(a.Width.Emu, b.Width.Emu) && Close(a.Height.Emu, b.Height.Emu)));
            if (!isClose)
            {
                Report(before, path, "frame", Show(a.X.Emu, a.Y.Emu, a.Width.Emu, a.Height.Emu), Show(b.X.Emu, b.Y.Emu, b.Width.Emu, b.Height.Emu));
            }

            double turn = Math.Abs(a.Rotation.Degrees - b.Rotation.Degrees) % 360;
            if (Math.Min(turn, 360 - turn) > 0.02 || a.FlipHorizontal != b.FlipHorizontal || a.FlipVertical != b.FlipVertical)
            {
                Report(before, path, "rotation", Turn(a), Turn(b));
            }

            static bool Close(long x, long y)
            {
                return Math.Abs(x - y) <= ToleranceEmu;
            }

            static string Turn(ShapeFrame frame)
            {
                return frame.Rotation.Degrees.ToString("0.##", CultureInfo.InvariantCulture) + (frame.FlipHorizontal ? " H" : string.Empty) + (frame.FlipVertical ? " V" : string.Empty);
            }
        }

        private void Check(ModelNode? owner, string aspect, string before, string after, string? path = null)
        {
            if (!string.Equals(before, after, StringComparison.Ordinal))
            {
                Report(owner, path, aspect, before, after);
            }
        }

        private void Report(ModelNode? owner, string? path, string aspect, string? before, string? after)
        {
            string? code = FindLoss(owner, aspect);
            (code is null ? Failures : Accepted).Add(new RoundTripFinding(Rule, _part, path, aspect, before, after, code));
        }

        // A loss of the element, of what holds it, or of the whole presentation.
        private string? FindLoss(ModelNode? owner, string aspect)
        {
            var codes = new SortedSet<string>(StringComparer.Ordinal);
            for (ModelNode? node = owner; node is not null; node = node.Parent)
            {
                if (ElementRef.TryOf(node, out ElementRef? target) && _losses.TryGetValue(target.WithRange(null).ToString(), out SortedSet<string>? found))
                {
                    codes.UnionWith(found);
                }
            }

            if (_losses.TryGetValue(string.Empty, out SortedSet<string>? deck))
            {
                codes.UnionWith(deck);
            }

            string[] explaining = s_explains.GetValueOrDefault(aspect, []);
            _ = codes.RemoveWhere(code => !explaining.Contains(code) && !s_replaced.Contains(code));
            return codes.Count == 0 ? null : string.Join(' ', codes);
        }

        private static string Sections(Presentation presentation)
        {
            return string.Join("; ", presentation.Sections.Select(static section => section.Name + ": " + string.Join(',', section.Slides.Select(static slide => Count(slide.Index)))));
        }

        private static string LayoutOf(Presentation presentation, Slide slide)
        {
            if (slide.Layout is not { Master: { } master } layout)
            {
                return "none";
            }

            int place = 0;
            while (place < presentation.Masters.Count && !ReferenceEquals(presentation.Masters[place], master))
            {
                place++;
            }

            return Count(place + 1) + "/" + layout.Name;
        }

        private static string NotesOf(Slide slide)
        {
            return slide.Notes?.NotesText is { } body ? AgentText.GetText(body) : string.Empty;
        }

        private static string TransitionOf(Slide slide)
        {
            // No transition and a cut that is not through black look the same: the next slide is there.
            return slide.Transition is not { } transition ? string.Empty
                : transition is { Kind: TransitionKind.None } or { Kind: TransitionKind.Cut, Options: ThroughBlackOptions { ThroughBlack: false } } ? transition.AdvanceAfter.ToString() ?? string.Empty
                : transition.Kind + " " + transition.AdvanceAfter;
        }

        private static string EffectsOf(Slide slide)
        {
            return slide.Timing is { HasRoot: true } timing ? Count(timing.MainSequence.Effects.Count) : "0";
        }

        private static string ActionOf(Hyperlink? action)
        {
            return action is null ? string.Empty : action.ActionType + " " + action.Url + " " + (action.TargetSlide is { } slide ? Count(slide.Index) : string.Empty);
        }

        private static string GeometryOf(Shape shape)
        {
            ShapeGeometry? geometry = shape switch
            {
                AutoShape auto => auto.GetEffectiveGeometry().Value,
                Connector connector => connector.GetEffectiveGeometry().Value,
                _ => null,
            };
            return geometry switch
            {
                null => string.Empty,
                // The two are the same straight line.
                PresetGeometry { Preset: PresetShape.Line } => nameof(PresetShape.StraightConnector1),
                PresetGeometry preset => preset.Preset.ToString(),
                _ => "custom",
            };
        }

        private static string FillOf(Shape shape)
        {
            return shape is AutoShape ? shape.GetEffectiveFormat().Fill.Value?.GetType().Name ?? string.Empty : string.Empty;
        }

        private static string TextOf(Shape shape)
        {
            if (shape is not AutoShape { TextBody: { } body })
            {
                return string.Empty;
            }

            if (shape.Placeholder?.Type is PlaceholderType.DateTime or PlaceholderType.SlideNumber)
            {
                // The text that a field had when it was shown last is not content: every program computes it again.
                body = body.Clone();
                foreach (TextField field in body.Paragraphs.SelectMany(static paragraph => paragraph.Items).OfType<TextField>())
                {
                    field.CachedText = "(field)";
                }
            }

            return AgentText.GetText(body);
        }

        private static long[] GridOf(Table table)
        {
            return [.. table.Columns.Select(static column => column.Width.Emu), .. table.Rows.Select(static row => row.Height.Emu)];
        }

        private static string TextOf(Table table)
        {
            return string.Join('|', table.Rows.SelectMany(static row => row.Cells).Select(static cell => cell.TextBody is { } body ? AgentText.GetText(body) : string.Empty));
        }

        private static string ChartOf(Chart chart)
        {
            return chart.IsReadable
                ? chart.Type + " " + string.Join(';', chart.Series.Select(static series => series.GetEffectiveName() + "=" + Count(series.Values.PointCount)))
                : "unreadable";
        }

        private static string Count(int value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        private static string Show(params long[] values)
        {
            return string.Join(' ', values.Select(static value => value.ToString(CultureInfo.InvariantCulture)));
        }
    }
}
