// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text.Json;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Testing;

/// <summary>
/// Reads the analytic paint fixtures of <c>tests/fixtures/paints</c> (T03.04.06, TR-DLS-005) into <see cref="PaintFixtureCase"/>
/// objects with real <see cref="Paint"/> instances, so that every test that checks paint output (the reference evaluators of E03, the
/// managed rasterizer of E25) builds the same paints from the same files that the native core (E26) reads as JSON.
/// </summary>
/// <remarks>
/// The reader is strict: an unknown property, a missing property or a value of the wrong kind throws <see cref="InvalidDataException"/>
/// that names the file, the case and the property, so a typo in a fixture cannot silently weaken a test.
/// </remarks>
public static class PaintFixtureLoader
{
    /// <summary>The value of the <c>format</c> property of every fixture file.</summary>
    public const string FormatName = "powersharp-paint-fixtures";

    /// <summary>The value of the <c>version</c> property that this reader understands.</summary>
    public const int FormatVersion = 1;

    private const string SolutionFile = "PowerSharp.slnx";

    /// <summary>Gets the folder that holds the fixture files: <c>tests/fixtures/paints</c> below the repository root.</summary>
    /// <exception cref="DirectoryNotFoundException">The repository root is not above the test assembly, or the folder does not exist.</exception>
    public static string FixtureDirectory
    {
        get
        {
            string? directory = AppContext.BaseDirectory;
            while (directory is not null && !File.Exists(System.IO.Path.Combine(directory, SolutionFile)))
            {
                directory = System.IO.Path.GetDirectoryName(directory);
            }

            if (directory is null)
            {
                throw new DirectoryNotFoundException($"The repository root ({SolutionFile}) was not found above '{AppContext.BaseDirectory}'.");
            }

            string fixtures = System.IO.Path.Combine(directory, "tests", "fixtures", "paints");
            return Directory.Exists(fixtures) ? fixtures : throw new DirectoryNotFoundException($"The fixture folder '{fixtures}' does not exist.");
        }
    }

    /// <summary>Reads every <c>*.json</c> file of a folder in ordinal file-name order.</summary>
    /// <param name="directory">The folder, or <see langword="null"/> for <see cref="FixtureDirectory"/>.</param>
    /// <returns>The cases of all files, files in name order and cases in file order.</returns>
    /// <exception cref="InvalidDataException">A file is not a valid fixture file.</exception>
    public static IReadOnlyList<PaintFixtureCase> LoadAll(string? directory = null)
    {
        string folder = directory ?? FixtureDirectory;
        string[] files = Directory.GetFiles(folder, "*.json");
        Array.Sort(files, StringComparer.Ordinal);
        var cases = new List<PaintFixtureCase>();
        foreach (string file in files)
        {
            cases.AddRange(Load(file));
        }

        return cases;
    }

    /// <summary>Reads one fixture file.</summary>
    /// <param name="path">The path of the file.</param>
    /// <returns>The cases in file order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidDataException">The file is not a valid fixture file.</exception>
    public static IReadOnlyList<PaintFixtureCase> Load(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        string fileName = System.IO.Path.GetFileName(path);
        try
        {
            var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Disallow, AllowTrailingCommas = false };
            using var document = JsonDocument.Parse(File.ReadAllBytes(path), options);
            return new Reader(fileName).ReadFile(document.RootElement);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"{fileName}: {ex.Message}", ex);
        }
    }

    private sealed class Reader(string file)
    {
        private readonly Dictionary<string, PaintFixtureImage> _images = new(StringComparer.Ordinal);

        internal List<PaintFixtureCase> ReadFile(JsonElement root)
        {
            Keys(root, file, "format", "version", "description", "images", "cases");
            if (!string.Equals(Text(root, "format", file), FormatName, StringComparison.Ordinal))
            {
                throw Fail(file, "format", $"must be \"{FormatName}\"");
            }

            if (Int(root, "version", file) != FormatVersion)
            {
                throw Fail(file, "version", $"must be {FormatVersion}");
            }

            _ = Text(root, "description", file);
            if (root.TryGetProperty("images", out JsonElement images))
            {
                foreach (JsonProperty image in images.EnumerateObject())
                {
                    _images.Add(image.Name, ReadImage(image.Name, image.Value));
                }
            }

            var cases = new List<PaintFixtureCase>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonElement element in ArrayOf(root, "cases", file).EnumerateArray())
            {
                PaintFixtureCase fixture;
                try
                {
                    fixture = ReadCase(element);
                }
                catch (ArgumentException ex)
                {
                    throw new InvalidDataException($"{file}: {ex.Message}", ex);
                }

                if (!names.Add(fixture.Name))
                {
                    throw Fail(file, "cases", $"has the case name \"{fixture.Name}\" twice");
                }

                cases.Add(fixture);
            }

            return cases;
        }

        private PaintFixtureImage ReadImage(string name, JsonElement element)
        {
            string where = $"{file} image \"{name}\"";
            Keys(element, where, "width", "height", "dpi", "pixels");
            int width = Int(element, "width", where);
            int height = Int(element, "height", where);
            float dpi = Number(element, "dpi", where);
            JsonElement pixels = ArrayOf(element, "pixels", where);
            if (width < 1 || height < 1 || pixels.GetArrayLength() != width * height)
            {
                throw Fail(where, "pixels", $"must hold width x height = {width * height} hexadecimal RGBA8 strings");
            }

            byte[] data = new byte[width * height * 4];
            int offset = 0;
            foreach (JsonElement pixel in pixels.EnumerateArray())
            {
                string hex = pixel.ValueKind == JsonValueKind.String ? pixel.GetString()! : string.Empty;
                if (hex.Length != 8 || !byte.TryParse(hex.AsSpan(0, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out byte r)
                    || !byte.TryParse(hex.AsSpan(2, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out byte g)
                    || !byte.TryParse(hex.AsSpan(4, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out byte b)
                    || !byte.TryParse(hex.AsSpan(6, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out byte a))
                {
                    throw Fail(where, "pixels", $"entry \"{hex}\" is not 8 hexadecimal digits (RRGGBBAA)");
                }

                data[offset++] = r;
                data[offset++] = g;
                data[offset++] = b;
                data[offset++] = a;
            }

            return new PaintFixtureImage(name, width, height, dpi, data);
        }

        private PaintFixtureCase ReadCase(JsonElement element)
        {
            string name = Text(element, "name", file);
            string where = $"{file} case \"{name}\"";
            Keys(element, where, "name", "description", "paint", "tolerance", "samples", "fillBox", "interpolation");
            string description = Text(element, "description", where);
            float tolerance = Number(element, "tolerance", where);
            JsonElement paintElement = ObjectOf(element, "paint", where);
            Paint paint = ReadPaint(paintElement, where, out Path? boundary, out PaintFixtureImage? image);
            RectangleF fillBox = element.TryGetProperty("fillBox", out JsonElement box) ? Rectangle(box, "fillBox", where) : default;
            ImageInterpolation interpolation = element.TryGetProperty("interpolation", out JsonElement filter)
                ? Choice(filter, "interpolation", where, ("nearest", ImageInterpolation.Nearest), ("bilinear", ImageInterpolation.Bilinear))
                : ImageInterpolation.Bilinear;

            var samples = new List<PaintFixtureSample>();
            foreach (JsonElement sample in ArrayOf(element, "samples", where).EnumerateArray())
            {
                Keys(sample, where + " sample", "at", "expect", "tolerance", "boundary", "note");
                float sampleTolerance = sample.TryGetProperty("tolerance", out JsonElement own) ? own.GetSingle() : tolerance;
                bool isBoundary = sample.TryGetProperty("boundary", out JsonElement flag) && flag.GetBoolean();
                string? note = sample.TryGetProperty("note", out JsonElement text) ? text.GetString() : null;
                samples.Add(new PaintFixtureSample(Point(sample, "at", where), Color(ArrayOf(sample, "expect", where), "expect", where), sampleTolerance, isBoundary, note));
            }

            if (samples.Count == 0)
            {
                throw Fail(where, "samples", "must not be empty");
            }

            return new PaintFixtureCase(file, name, description, paint, boundary, image, fillBox, interpolation, samples);
        }

        private Paint ReadPaint(JsonElement element, string where, out Path? boundary, out PaintFixtureImage? image)
        {
            boundary = null;
            image = null;
            string kind = Text(element, "kind", where);
            switch (kind)
            {
                case "solid":
                    Keys(element, where + " paint", "kind", "color");
                    return new SolidPaint(Color(ArrayOf(element, "color", where), "color", where));
                case "linear":
                    Keys(element, where + " paint", "kind", "start", "end", "stops", "extend", "space", "alpha", "transform");
                    return new LinearGradientPaint(Point(element, "start", where), Point(element, "end", where), Stops(element, where), Extend(element, where), Space(element, where), Alpha(element, where), Transform(element, where));
                case "radial":
                    Keys(element, where + " paint", "kind", "focalCenter", "focalRadius", "center", "radius", "stops", "extend", "space", "alpha", "transform");
                    return new RadialGradientPaint(
                        Point(element, "focalCenter", where),
                        Number(element, "focalRadius", where),
                        Point(element, "center", where),
                        Number(element, "radius", where),
                        Stops(element, where),
                        Extend(element, where),
                        Space(element, where),
                        Alpha(element, where),
                        Transform(element, where));
                case "sweep":
                    Keys(element, where + " paint", "kind", "center", "startAngle", "endAngle", "stops", "extend", "space", "alpha", "transform");
                    return new SweepGradientPaint(Point(element, "center", where), Number(element, "startAngle", where), Number(element, "endAngle", where), Stops(element, where), Extend(element, where), Space(element, where), Alpha(element, where), Transform(element, where));
                case "rect":
                    Keys(element, where + " paint", "kind", "focus", "bounds", "stops", "space", "alpha", "transform");
                    return new RectGradientPaint(Rectangle(element, "focus", where), Rectangle(element, "bounds", where), Stops(element, where), Space(element, where), Alpha(element, where), Transform(element, where));
                case "shape":
                    Keys(element, where + " paint", "kind", "boundary", "focus", "stops", "space", "alpha", "transform");
                    boundary = ReadBoundary(ObjectOf(element, "boundary", where), where);
                    return new ShapeGradientPaint(new PathId(0), Rectangle(element, "focus", where), Stops(element, where), Space(element, where), Alpha(element, where), Transform(element, where));
                case "image":
                    Keys(element, where + " paint", "kind", "image", "tileMode", "alignment", "scale", "transform");
                    image = Image(element, where);
                    float[] scale = Floats(ArrayOf(element, "scale", where), 2, "scale", where);
                    return new ImagePaint(
                        new ImageId(0),
                        Choice(Property(element, "tileMode", where), "tileMode", where, ("none", ImageTileMode.None), ("tile", ImageTileMode.Tile), ("flipX", ImageTileMode.FlipX), ("flipY", ImageTileMode.FlipY), ("flipXY", ImageTileMode.FlipXY)),
                        Choice(Property(element, "alignment", where), "alignment", where, ("topLeft", ImageAlignment.TopLeft), ("top", ImageAlignment.Top), ("topRight", ImageAlignment.TopRight), ("left", ImageAlignment.Left), ("center", ImageAlignment.Center), ("right", ImageAlignment.Right), ("bottomLeft", ImageAlignment.BottomLeft), ("bottom", ImageAlignment.Bottom), ("bottomRight", ImageAlignment.BottomRight)),
                        scale[0],
                        scale[1],
                        Transform(element, where));
                case "pattern":
                    Keys(element, where + " paint", "kind", "image", "tileRect", "transform");
                    image = Image(element, where);
                    return PatternPaint.FromImage(new ImageId(0), Rectangle(element, "tileRect", where), Transform(element, where));
                default:
                    throw Fail(where, "kind", $"\"{kind}\" is not solid, linear, radial, sweep, rect, shape, image or pattern");
            }
        }

        private PaintFixtureImage Image(JsonElement element, string where)
        {
            string name = Text(element, "image", where);
            return _images.TryGetValue(name, out PaintFixtureImage? image) ? image : throw Fail(where, "image", $"\"{name}\" is not in the images of the file");
        }

        private static Path ReadBoundary(JsonElement element, string where)
        {
            Keys(element, where + " boundary", "polygon");
            JsonElement polygon = ArrayOf(element, "polygon", where);
            if (polygon.GetArrayLength() < 3)
            {
                throw Fail(where, "boundary.polygon", "needs at least three points");
            }

            var builder = new PathBuilder();
            bool first = true;
            foreach (JsonElement point in polygon.EnumerateArray())
            {
                float[] xy = Floats(point, 2, "boundary.polygon", where);
                var vector = new Vector2(xy[0], xy[1]);
                _ = first ? builder.MoveTo(vector) : builder.LineTo(vector);
                first = false;
            }

            return builder.Close().ToPath();
        }

        private static GradientStops Stops(JsonElement element, string where)
        {
            JsonElement array = ArrayOf(element, "stops", where);
            var stops = new List<GradientStop>();
            foreach (JsonElement stop in array.EnumerateArray())
            {
                Keys(stop, where + " stop", "offset", "color");
                stops.Add(new GradientStop(Number(stop, "offset", where), Color(ArrayOf(stop, "color", where), "color", where)));
            }

            return GradientStops.Create(stops.ToArray());
        }

        private static ExtendMode Extend(JsonElement element, string where)
        {
            return Choice(Property(element, "extend", where), "extend", where, ("pad", ExtendMode.Pad), ("repeat", ExtendMode.Repeat), ("reflect", ExtendMode.Reflect));
        }

        private static GradientSpace Space(JsonElement element, string where)
        {
            return Choice(Property(element, "space", where), "space", where, ("srgb", GradientSpace.Srgb), ("linear-srgb", GradientSpace.LinearSrgb));
        }

        private static AlphaInterpolation Alpha(JsonElement element, string where)
        {
            return Choice(Property(element, "alpha", where), "alpha", where, ("premultiplied", AlphaInterpolation.Premultiplied), ("straight", AlphaInterpolation.Straight));
        }

        private static Matrix3x2? Transform(JsonElement element, string where)
        {
            if (!element.TryGetProperty("transform", out JsonElement array))
            {
                return null;
            }

            float[] m = Floats(array, 6, "transform", where);
            return new Matrix3x2(m[0], m[1], m[2], m[3], m[4], m[5]);
        }

        private static ColorF Color(JsonElement array, string property, string where)
        {
            float[] c = Floats(array, 4, property, where);
            return new ColorF(c[0], c[1], c[2], c[3]);
        }

        private static PointF Point(JsonElement element, string property, string where)
        {
            float[] xy = Floats(ArrayOf(element, property, where), 2, property, where);
            return new PointF(xy[0], xy[1]);
        }

        private static RectangleF Rectangle(JsonElement element, string property, string where)
        {
            float[] r = Floats(element.ValueKind == JsonValueKind.Array ? element : ArrayOf(element, property, where), 4, property, where);
            return new RectangleF(r[0], r[1], r[2], r[3]);
        }

        private static float[] Floats(JsonElement array, int count, string property, string where)
        {
            if (array.ValueKind != JsonValueKind.Array || array.GetArrayLength() != count)
            {
                throw Fail(where, property, $"must be an array of {count} numbers");
            }

            float[] values = new float[count];
            int i = 0;
            foreach (JsonElement item in array.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Number)
                {
                    throw Fail(where, property, $"must be an array of {count} numbers");
                }

                values[i++] = item.GetSingle();
            }

            return values;
        }

        private static T Choice<T>(JsonElement element, string property, string where, params (string Name, T Value)[] choices)
        {
            string? text = element.ValueKind == JsonValueKind.String ? element.GetString() : null;
            foreach ((string name, T value) in choices)
            {
                if (string.Equals(name, text, StringComparison.Ordinal))
                {
                    return value;
                }
            }

            throw Fail(where, property, "must be one of " + string.Join(", ", System.Array.ConvertAll(choices, static c => "\"" + c.Name + "\"")));
        }

        private static JsonElement Property(JsonElement element, string name, string where)
        {
            return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out JsonElement value) ? value : throw Fail(where, name, "is missing");
        }

        private static JsonElement ArrayOf(JsonElement element, string name, string where)
        {
            JsonElement value = Property(element, name, where);
            return value.ValueKind == JsonValueKind.Array ? value : throw Fail(where, name, "must be an array");
        }

        private static JsonElement ObjectOf(JsonElement element, string name, string where)
        {
            JsonElement value = Property(element, name, where);
            return value.ValueKind == JsonValueKind.Object ? value : throw Fail(where, name, "must be an object");
        }

        private static string Text(JsonElement element, string name, string where)
        {
            JsonElement value = Property(element, name, where);
            return value.ValueKind == JsonValueKind.String ? value.GetString()! : throw Fail(where, name, "must be a string");
        }

        private static float Number(JsonElement element, string name, string where)
        {
            JsonElement value = Property(element, name, where);
            return value.ValueKind == JsonValueKind.Number ? value.GetSingle() : throw Fail(where, name, "must be a number");
        }

        private static int Int(JsonElement element, string name, string where)
        {
            JsonElement value = Property(element, name, where);
            return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) ? number : throw Fail(where, name, "must be an integer");
        }

        private static void Keys(JsonElement element, string where, params string[] allowed)
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                throw Fail(where, "(value)", "must be an object");
            }

            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (System.Array.IndexOf(allowed, property.Name) < 0)
                {
                    throw Fail(where, property.Name, "is not a known property");
                }
            }
        }

        private static InvalidDataException Fail(string where, string property, string problem)
        {
            return new InvalidDataException($"{where}: \"{property}\" {problem}.");
        }
    }
}
