// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Testing.Suites;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using PowerSharp.Text.Tests.Layout.Snapshots.Fixtures;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout;

/// <summary>
/// The layouts of the snapshot fixtures to the last bit (T12.23.05, TR-LYT-012, NFR-LYT-012). The snapshots round their numbers; the hashes here are of the bits of every number, and they are committed, so
/// that the run on every platform compares with the same ones. The fonts are those of the fixtures, which the tests build, so no machine is without them.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Determinism)]
[Requirement("TR-LYT-012")]
[Requirement("NFR-LYT-012")]
public sealed class DeterminismTests
{
    private static readonly string s_file = Path.Combine(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory), "tests", "PowerSharp.Text.Tests", "Layout", "Snapshots", "layout-hashes.json");

    private static readonly JsonSerializerOptions s_indented = new() { WriteIndented = true };

    [TestMethod]
    public void EveryFixture_HasItsCommittedHash()
    {
        SortedDictionary<string, string> actual = HashAll();
        if (SnapshotMode.IsUpdateMode())
        {
            File.WriteAllText(s_file, JsonSerializer.Serialize(actual, s_indented).ReplaceLineEndings("\n") + "\n");
            return;
        }

        Dictionary<string, string> committed = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(s_file))!;
        string differences = Differences(committed, actual);

        Assert.AreEqual(string.Empty, differences, $"{RuntimeInformation.RuntimeIdentifier} lays these fixtures out in another way than the committed hashes say. The snapshot of the fixture shows a difference that is larger than its rounding.");
    }

    /// <summary>
    /// A number that is written or read with the culture of the thread. The tests run without the data of the cultures, so the culture is made here; the children of the determinism harness of the
    /// conformance tests have a real one.
    /// </summary>
    [TestMethod]
    public void ACultureWithOtherNumbers_ChangesNothing()
    {
        SortedDictionary<string, string> expected = HashAll();
        CultureInfo previous = CultureInfo.CurrentCulture;
        var other = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        other.NumberFormat = new NumberFormatInfo { NumberDecimalSeparator = ",", NumberGroupSeparator = ".", NegativeSign = "\u2212", PositiveSign = "&" };
        try
        {
            CultureInfo.CurrentCulture = other;
            Assert.AreEqual("\u22121,5", (-1.5).ToString(CultureInfo.CurrentCulture));

            Assert.AreEqual(string.Empty, Differences(expected, HashAll()));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>The caches of a provider are filled in another order by every thread, which must not show in a layout.</summary>
    [TestMethod]
    public void ThreadsWithOneProvider_LayOutWhatOneThreadDoes()
    {
        SortedDictionary<string, string> expected = HashAll();
        string[] names = [.. expected.Keys];
        using FontProvider shared = Provider(LayoutFixtures.Latin, LayoutFixtures.Second);
        string[] differences = new string[4];
        var failures = new Exception?[differences.Length];
        using var start = new Barrier(differences.Length);
        Thread[] threads =
        [
            .. Enumerable.Range(0, differences.Length).Select(thread => new Thread(() =>
            {
                try
                {
                    var actual = new Dictionary<string, string>(StringComparer.Ordinal);
                    start.SignalAndWait();
                    for (int i = 0; i < names.Length; i++)
                    {
                        // One thread goes through the fixtures from the end, the others start at different places.
                        string name = names[((thread == 0 ? names.Length - 1 - i : i) + (thread * names.Length / differences.Length)) % names.Length];
                        actual.Add(name, Hash(TextLayoutEngine.Layout(LayoutFixtures.All[name], shared)));
                    }

                    differences[thread] = Differences(expected, actual);
                }
                catch (Exception exception)
                {
                    failures[thread] = exception;
                }
            })),
        ];
        foreach (Thread thread in threads)
        {
            thread.Start();
        }

        foreach (Thread thread in threads)
        {
            thread.Join();
        }

        Assert.IsNull(failures.FirstOrDefault(static failure => failure is not null));
        Assert.AreEqual(string.Empty, string.Concat(differences));
    }

    /// <summary>The hash is one of the bits: a position that moves by the smallest step has another one.</summary>
    [TestMethod]
    public void TheHash_SeesTheLastBit()
    {
        using FontProvider provider = Provider(LayoutFixtures.Latin);
        LayoutRunStyle style = Style("Latin", size: 10f);

        string hash = Hash(TextLayoutEngine.Layout(Input(style), provider));
        string moved = Hash(TextLayoutEngine.Layout(Input(style with { SizePt = MathF.BitIncrement(10f) }), provider));

        Assert.AreNotEqual(hash, moved);
        Assert.AreEqual(hash, Hash(TextLayoutEngine.Layout(Input(style), provider)));

        static TextLayoutInput Input(LayoutRunStyle style)
        {
            return new TextLayoutInput { TextRectangle = new SizeF(200, 100), Box = NoInsets, Paragraphs = [Paragraph(null, ("abc", style))] };
        }
    }

    private static string Differences(IReadOnlyDictionary<string, string> expected, IReadOnlyDictionary<string, string> actual)
    {
        string[] names = [.. expected.Keys.Union(actual.Keys, StringComparer.Ordinal).Where(name => expected.GetValueOrDefault(name) != actual.GetValueOrDefault(name)).Order(StringComparer.Ordinal)];
        return names.Length == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"{names.Length} fixtures: {string.Join(", ", names)}. ");
    }

    private static SortedDictionary<string, string> HashAll()
    {
        var hashes = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach ((string name, TextLayoutInput input) in LayoutFixtures.All)
        {
            using FontProvider provider = Provider(LayoutFixtures.Latin, LayoutFixtures.Second);
            hashes.Add(name, Hash(TextLayoutEngine.Layout(input, provider)));
        }

        return hashes;
    }

    private static string Hash(TextLayout layout)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Box(layout.ContentBounds);
        Matrix3x2 frame = layout.FrameTransform;
        Floats(frame.M11, frame.M12, frame.M21, frame.M22, frame.M31, frame.M32);
        Integers(layout.Overflow.Fits ? 1 : 0, layout.Overflow.HiddenLineCount, layout.Overflow.FirstHiddenParagraph, layout.Overflow.FirstHiddenOffset);
        Floats(layout.Overflow.ExcessHeightPt, layout.Overflow.ExcessWidthPt);
        Box(layout.Overflow.ClipRectangle ?? default);
        Integers((int)(layout.Autofit?.Kind ?? 0));
        Floats(layout.Autofit?.FontScale ?? 0, layout.Autofit?.LineSpacingReduction ?? 0);
        Integers(layout.Columns.Count, layout.Lines.Count, layout.GlyphRuns.Count, layout.Bullets.Count, layout.InlineObjects.Count);
        foreach (LayoutColumn column in layout.Columns)
        {
            Integers(column.FirstLine, column.LineCount);
            Box(column.Bounds);
        }

        for (int i = 0; i < layout.Lines.Count; i++)
        {
            LayoutLine line = layout.Lines[i];
            Integers(line.ParagraphIndex, line.Start, line.Length, (int)line.EndReason);
            Box(line.Bounds);
            Floats(line.BaselinePt, line.AscentPt, line.DescentPt);
            foreach (TextClusterBox cluster in layout.GetClusterBoxes(i))
            {
                Integers(cluster.Start, cluster.Length);
                Floats(cluster.Left, cluster.Right);
            }
        }

        foreach (PositionedGlyphRun run in layout.GlyphRuns)
        {
            Run(run);
        }

        foreach (PositionedBullet bullet in layout.Bullets)
        {
            Integers(bullet.ParagraphIndex, bullet.LineIndex, bullet.StyleKey, bullet.PictureId, bullet.GlyphRuns.Count);
            Box(bullet.Bounds);
            foreach (PositionedGlyphRun run in bullet.GlyphRuns)
            {
                Run(run);
            }
        }

        foreach (PositionedInlineObject inline in layout.InlineObjects)
        {
            Integers(inline.ObjectId, inline.ParagraphIndex, inline.LineIndex);
            Box(inline.Bounds);
            Floats(inline.BaselinePt, inline.Scale);
        }

        foreach (TextDecoration decoration in layout.GetDecorations())
        {
            Integers((int)decoration.Kind, decoration.ParagraphIndex, decoration.LineIndex, decoration.StyleKey, decoration.IsHairline ? 1 : 0, decoration.Outline.VerbCount);
            foreach (Vector2 point in decoration.Outline.Points)
            {
                Floats(point.X, point.Y);
            }
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());

        void Run(PositionedGlyphRun run)
        {
            Integers(run.ParagraphIndex, run.LineIndex, run.Start, run.Length, run.IsUpright ? 1 : 0, run.HasVerticalMetrics ? 1 : 0, run.Run.BidiLevel, run.Run.GlyphCount);
            Floats(run.Run.EmSize, run.Run.Origin.X, run.Run.Origin.Y);
            hash.AppendData(Encoding.UTF8.GetBytes(run.Run.SourceText));
            for (int i = 0; i < run.Run.GlyphCount; i++)
            {
                Integers((int)run.Run.GlyphIds[i]);
                Floats(run.Run.Positions.Advances[i], run.Run.Positions.Offsets[i].X, run.Run.Positions.Offsets[i].Y);
            }

            foreach (GlyphHeightTransform transform in run.HeightTransforms ?? [])
            {
                Floats(transform.ScaleY, transform.RisePt);
            }
        }

        void Box(RectangleF box)
        {
            Floats(box.X, box.Y, box.Width, box.Height);
        }

        void Integers(params ReadOnlySpan<int> values)
        {
            Span<byte> bytes = stackalloc byte[4];
            foreach (int value in values)
            {
                BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
                hash.AppendData(bytes);
            }
        }

        void Floats(params ReadOnlySpan<float> values)
        {
            foreach (float value in values)
            {
                Integers(BitConverter.SingleToInt32Bits(value));
            }
        }
    }
}
