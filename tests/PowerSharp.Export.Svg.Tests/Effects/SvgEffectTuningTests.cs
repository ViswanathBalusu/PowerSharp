// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.Export.Svg.Effects;
using PowerSharp.Export.Svg.Images;
using PowerSharp.Export.Svg.Tests.Images;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;
using BlendMode = PowerSharp.Graphics.Layers.BlendMode;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Svg.Tests.Effects;

/// <summary>
/// The filters of effects in real browsers against the raster backend (RR-SVG-003, T29.06.03): SSIM of at least 0.97 over the region of each effect, at two pixels per point and at the default width of 1280 px (4/3).
/// The browsers are those that are installed: Chrome, Edge and Firefox, or the program that <c>POWERSHARP_BROWSER</c> names (for example the <c>chrome-headless-shell</c> of the browser smoke job).
/// </summary>
[TestClass]
public sealed class SvgEffectTuningTests
{
    private const int Units = 300;
    private const int Columns = 4;

    public required TestContext TestContext { get; set; }

    [TestMethod]
    [Requirement("RR-SVG-003")]
    [Timeout(300_000, CooperativeCancellation = true)]
    [DataRow(2 * Units, DisplayName = "two pixels per point")]
    [DataRow(Units * 4 / 3, DisplayName = "the default width of 1280 px")]
    public void EveryFilter_LooksLikeTheRasterBackend(int pixels)
    {
        (string Name, string Program)[] browsers = [.. Browsers().Where(static b => File.Exists(b.Program))];
        if (browsers.Length == 0)
        {
            Assert.Inconclusive("No browser is installed. Set POWERSHARP_BROWSER to a Chromium or Firefox program.");
        }

        (string Name, Func<DisplayListBuilder, Effect> Effect, bool Star)[] cases = Cases().SelectMany(static c => new[] { (c.Name + " star", c.Effect, Star: true), (c.Name + " rectangle", c.Effect, Star: false) }).ToArray();
        int rows = (cases.Length + Columns - 1) / Columns;
        string folder = Directory.CreateTempSubdirectory("powersharp-svg-effects-").FullName;
        try
        {
            var references = new List<byte[]>(cases.Length);
            string page = System.IO.Path.Combine(folder, "effects.svg");
            File.WriteAllText(page, Compose(cases, rows, pixels, references));
            var failures = new List<string>();
            foreach ((string name, string program) in browsers)
            {
                byte[] shot = Screenshot(program, page, folder, name, Columns * pixels, rows * pixels, TestContext.CancellationToken);
                byte[] rgba = SvgPictureScene.Pixels(shot, out int width, out int height);
                Assert.IsTrue(width >= Columns * pixels && height >= rows * pixels, FormattableString.Invariant($"{name} wrote {width}x{height}."));
                for (int i = 0; i < cases.Length; i++)
                {
                    byte[] expected = SvgPictureScene.Pixels(references[i], out int side, out _);
                    double ssim = Ssim(Luma(expected, side, 0, 0, pixels, pixels), Luma(rgba, width, i % Columns * pixels, i / Columns * pixels, pixels, pixels), pixels);
                    TestContext.WriteLine(FormattableString.Invariant($"{name} {cases[i].Name}: {ssim:F4}"));
                    if (ssim < 0.97)
                    {
                        failures.Add(FormattableString.Invariant($"{name} {cases[i].Name}: {ssim:F4}"));
                    }
                }
            }

            Assert.IsEmpty(failures, string.Join("; ", failures));
        }
        finally
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A process of the browser still holds its profile; the folder is in the temporary directory.
            }
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-044")]
    [Requirement("RR-SVG-003")]
    public void SmallGlows_AreIslands()
    {
        var router = new SvgEffectRouter(SvgEffectsMode.Filters, SvgProfile.Svg11);
        var color = new ColorF(1f, 0f, 0f, 1f);

        SvgEffectRoute Route(float radius, float scale)
        {
            return router.Route(EffectStack.Create([new GlowEffect(color, radius)]), Matrix3x2.CreateScale(scale), static _ => throw new InvalidOperationException());
        }

        Assert.AreEqual(SvgEffectRoute.Island, Route(SvgEffectParameters.SmallestFilteredGlow - 0.1f, 1f));
        Assert.AreEqual(SvgEffectRoute.Filter, Route(SvgEffectParameters.SmallestFilteredGlow, 1f));
        Assert.AreEqual(SvgEffectRoute.Filter, Route(SvgEffectParameters.SmallestFilteredGlow, 2f));
    }

    private static IEnumerable<(string Name, Func<DisplayListBuilder, Effect> Effect)> Cases()
    {
        var black = new ColorF(0f, 0f, 0f, 0.6f);
        var red = new ColorF(1f, 0f, 0f, 1f);
        foreach (float size in new[] { 4f, 12f, 30f })
        {
            string n = size.ToString(CultureInfo.InvariantCulture);
            yield return ("outer shadow " + n, _ => new OuterShadowEffect(black, size, 10f, 0.8f));
            yield return ("inner shadow " + n, _ => new InnerShadowEffect(black, size, 8f, 0.8f));
            yield return ("soft edge " + n, _ => new SoftEdgeEffect(size));
            yield return ("blur " + n, _ => new BlurEffect(size, true));
        }

        foreach (float size in new[] { SvgEffectParameters.SmallestFilteredGlow, 12f, 30f })
        {
            yield return ("glow " + size.ToString(CultureInfo.InvariantCulture), _ => new GlowEffect(red, size));
        }

        foreach (BlendMode mode in new[] { BlendMode.Normal, BlendMode.Multiply, BlendMode.Screen, BlendMode.Darken, BlendMode.Lighten })
        {
            yield return ("fill overlay " + mode, b => new FillOverlayEffect(b.AddPaint(new SolidPaint(new ColorF(0.9f, 0.5f, 0.1f, 0.6f))), mode));
        }
    }

    // One document with a cell for every case, each with IDs of its own, and the picture of the raster backend for each cell.
    private static string Compose((string, Func<DisplayListBuilder, Effect> Effect, bool Star)[] cases, int rows, int pixels, List<byte[]> references)
    {
        var backend = new ManagedRasterBackend(new RasterBackendOptions());
        using var text = new StringWriter(CultureInfo.InvariantCulture);
        text.Write(FormattableString.Invariant(
            $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{Columns * pixels}px\" height=\"{rows * pixels}px\">"));
        for (int i = 0; i < cases.Length; i++)
        {
            DisplayList list = Build(cases[i].Effect, cases[i].Star);
            var definitions = new SvgDefinitions(FormattableString.Invariant($"c{i}-"));
            var body = new SvgPageBuffer();
            var services = new SvgPageServices { Effects = new SvgEffectRouter(SvgEffectsMode.Filters, SvgProfile.Svg11) };
            new SvgPageEmitter(body, definitions, false, services: services).EmitPage(list);
            using var cell = new StringWriter(CultureInfo.InvariantCulture);
            using (var writer = new SvgXmlWriter(cell, writeDeclaration: false))
            {
                _ = writer.StartElement("svg", "http://www.w3.org/2000/svg")
                    .Attribute("x", (i % Columns * pixels).ToString(CultureInfo.InvariantCulture))
                    .Attribute("y", (i / Columns * pixels).ToString(CultureInfo.InvariantCulture))
                    .Attribute("width", pixels.ToString(CultureInfo.InvariantCulture))
                    .Attribute("height", pixels.ToString(CultureInfo.InvariantCulture))
                    .Attribute("viewBox", "0 0 300 300");
                definitions.WriteTo(writer);
                body.ReplayTo(writer);
                _ = writer.EndElement();
                writer.Finish();
            }

            text.Write(cell.ToString());
            using RasterIsland island = ((IRasterIslandRenderer)backend).Render(
                IslandRequest.ForCommandRange(list, 0, list.CommandCount, new RectangleF(0f, 0f, Units, Units), 72f * pixels / Units, IslandBackground.PageBackground), CancellationToken.None);
            references.Add(SvgImageEncoder.EncodePixels(island.Image, default)!.Value.Bytes.ToArray());
        }

        text.Write("</svg>");
        return text.ToString();
    }

    // A blue star with sharp and reflex corners, or a rectangle, with the effect, on white.
    private static DisplayList Build(Func<DisplayListBuilder, Effect> effect, bool star)
    {
        var builder = new DisplayListBuilder(new SizeF(Units, Units));
        SvgPictureScene.Fill(builder, 0f, 0f, Units, Units, new ColorF(1f, 1f, 1f, 1f));
        Path path = star ? Star() : SvgPictureScene.Rectangle(80f, 90f, 140f, 110f);
        builder.PushLayer(new LayerParams(1f, BlendMode.Normal, false, effects: EffectStack.Create([effect(builder)])));
        builder.FillPath(builder.AddPath(path), builder.AddPaint(new SolidPaint(new ColorF(0.2f, 0.4f, 0.8f, 1f))));
        builder.PopLayer();
        return builder.Build();
    }

    private static Path Star()
    {
        var path = new PathBuilder();
        for (int i = 0; i < 10; i++)
        {
            double radius = i % 2 == 0 ? 80 : 40;
            double angle = (-Math.PI / 2) + (i * Math.PI / 5);
            var point = new Vector2((float)(150 + (radius * Math.Cos(angle))), (float)(150 + (radius * Math.Sin(angle))));
            _ = i == 0 ? path.MoveTo(point) : path.LineTo(point);
        }

        return path.Close().ToPath();
    }

    internal static IEnumerable<(string Name, string Program)> Browsers()
    {
        if (Environment.GetEnvironmentVariable("POWERSHARP_BROWSER") is { Length: > 0 } named)
        {
            yield return (System.IO.Path.GetFileNameWithoutExtension(named), named);
            yield break;
        }

        foreach (string root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) })
        {
            yield return ("chrome", System.IO.Path.Combine(root, "Google", "Chrome", "Application", "chrome.exe"));
            yield return ("msedge", System.IO.Path.Combine(root, "Microsoft", "Edge", "Application", "msedge.exe"));
            yield return ("firefox", System.IO.Path.Combine(root, "Mozilla Firefox", "firefox.exe"));
        }

        yield return ("chrome", "/usr/bin/google-chrome");
        yield return ("firefox", "/usr/bin/firefox");
    }

    internal static byte[] Screenshot(string program, string page, string folder, string name, int width, int height, CancellationToken ct)
    {
        string shot = System.IO.Path.Combine(folder, name + ".png");
        string profile = Directory.CreateDirectory(System.IO.Path.Combine(folder, name)).FullName;
        string url = new Uri(page).AbsoluteUri;
        var start = new ProcessStartInfo(program) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
        string size = FormattableString.Invariant($"--window-size={width},{height}");
        string[] arguments = name.Contains("firefox", StringComparison.OrdinalIgnoreCase)
            ? ["--headless", "--no-remote", "--profile", profile, size, "--screenshot", shot, url]
            : ["--headless", "--disable-gpu", "--no-first-run", "--hide-scrollbars", "--force-device-scale-factor=1", "--user-data-dir=" + profile, size, "--screenshot=" + shot, url];
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(start)!;
        process.OutputDataReceived += static (_, _) => { };
        process.ErrorDataReceived += static (_, _) => { };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            // Some launchers exit before the picture is written.
            var clock = Stopwatch.StartNew();
            while (clock.Elapsed < TimeSpan.FromSeconds(90))
            {
                ct.ThrowIfCancellationRequested();
                if (process.WaitForExit(200) && File.Exists(shot))
                {
                    return File.ReadAllBytes(shot);
                }

                Thread.Sleep(100);
            }

            Assert.Fail(name + " wrote no picture.");
            return [];
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
    }

    // The grey values of one cell of a picture.
    internal static double[] Luma(byte[] rgba, int stride, int left, int top, int columns, int rows)
    {
        double[] result = new double[columns * rows];
        for (int j = 0; j < rows; j++)
        {
            for (int i = 0; i < columns; i++)
            {
                int k = 4 * (((top + j) * stride) + left + i);
                result[(j * columns) + i] = (0.299 * rgba[k]) + (0.587 * rgba[k + 1]) + (0.114 * rgba[k + 2]);
            }
        }

        return result;
    }

    // The mean SSIM of windows of 8 pixels every 4, over the box of what is not the background in either picture.
    internal static double Ssim(double[] x, double[] y, int columns, double background = 255)
    {
        int rows = x.Length / columns;
        int left = columns, top = rows, right = 0, bottom = 0;
        for (int k = 0; k < x.Length; k++)
        {
            if (Math.Abs(x[k] - background) > 0.5 || Math.Abs(y[k] - background) > 0.5)
            {
                (left, right) = (Math.Min(left, k % columns), Math.Max(right, (k % columns) + 1));
                (top, bottom) = (Math.Min(top, k / columns), Math.Max(bottom, (k / columns) + 1));
            }
        }

        // A thin shape, such as a line, still needs one window.
        (left, right) = (Math.Max(0, Math.Min(left, right - 8)), Math.Min(columns, Math.Max(right, left + 8)));
        (top, bottom) = (Math.Max(0, Math.Min(top, bottom - 8)), Math.Min(rows, Math.Max(bottom, top + 8)));

        double sum = 0;
        int count = 0;
        for (int j = top; j + 8 <= bottom; j += 4)
        {
            for (int i = left; i + 8 <= right; i += 4)
            {
                double mx = 0, my = 0, vx = 0, vy = 0, covariance = 0;
                for (int q = 0; q < 64; q++)
                {
                    int k = ((j + (q / 8)) * columns) + i + (q % 8);
                    mx += x[k];
                    my += y[k];
                }

                mx /= 64;
                my /= 64;
                for (int q = 0; q < 64; q++)
                {
                    int k = ((j + (q / 8)) * columns) + i + (q % 8);
                    double dx = x[k] - mx, dy = y[k] - my;
                    vx += dx * dx;
                    vy += dy * dy;
                    covariance += dx * dy;
                }

                const double C1 = 6.5025, C2 = 58.5225;
                sum += ((2 * mx * my) + C1) * ((2 * covariance / 63) + C2) / (((mx * mx) + (my * my) + C1) * ((vx / 63) + (vy / 63) + C2));
                count++;
            }
        }

        return count == 0 ? 0 : sum / count;
    }
}
