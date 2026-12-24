// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.Cli.Output;
using PowerSharp.Cli.Security;
using PowerSharp.Conversion;
using PowerSharp.Conversion.Export;
using PowerSharp.Export.Svg;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Vision;

namespace PowerSharp.Cli.Commands;

/// <summary><c>render</c> (FR-LOW-147): slides as images or SVG through <see cref="Converter"/>, and the images for models of chapter 38 with their maps as JSON files.</summary>
internal static class RenderCommand
{
    private const int MaxSide = 32_768;
    private const float MaxDpi = 4800;

    private static readonly string[] s_sizes = ["width", "height", "dpi", "scale"];

    /// <summary>Gets the command.</summary>
    public static CommandSpec Spec { get; } = new(
        "render",
        "Render slides as images or SVG.",
        "<input> [--slides list] [--format name] [--width n | --height n | --dpi n | --scale n] [--out-dir dir] [--vision] [--marks] [--contact-sheet]",
        1,
        1,
        [
            new("slides", "The slides, such as 1-3,5,8-. All by default.", "list"),
            new("include-hidden", "Render hidden slides too."),
            new("format", "png (default), jpeg, bmp, tiff, gif or svg.", "name", 'f'),
            new("width", "The width in pixels.", "n"),
            new("height", "The height in pixels.", "n"),
            new("dpi", "The pixels per inch; 96 by default.", "n"),
            new("scale", "The pixels per point.", "n"),
            new("out-dir", "The folder of the images. By default the one of the input.", "dir", 'o'),
            new("name-pattern", "The names of the images: {name}, {number}, {index}, {id} and {ext}.", "pattern"),
            new("vision", "Images in the size that suits models."),
            new("marks", "Like --vision, with numbered marks on the shapes and a JSON file that maps them to refs."),
            new("contact-sheet", "All slides small in one image, and a JSON file that maps its cells to slides."),
        ],
        Run);

    private static int Run(CommandContext context)
    {
        string input = InputFiles.Single(context.Line.Arguments[0]);
        if (s_sizes.Count(context.Line.Has) > 1)
        {
            throw new UsageException("Only one of --width, --height, --dpi and --scale can be given.");
        }

        bool isVision = context.Line.Has("vision") || context.Line.Has("marks");
        bool isSheet = context.Line.Has("contact-sheet");
        if (isVision && isSheet)
        {
            throw new UsageException("The option --contact-sheet excludes --vision and --marks.");
        }

        if ((isVision || isSheet) && s_sizes.Any(context.Line.Has))
        {
            throw new UsageException("The images for models have their own size; --width, --height, --dpi and --scale are for the others.");
        }

        ExportFormat format = context.Line.GetChoice(
            "format",
            ("png", ExportFormat.Png),
            ("jpeg", ExportFormat.Jpeg),
            ("jpg", ExportFormat.Jpeg),
            ("bmp", ExportFormat.Bmp),
            ("tiff", ExportFormat.TiffPerSlide),
            ("gif", ExportFormat.GifPerSlide),
            ("svg", ExportFormat.Svg)) ?? ExportFormat.Png;
        if ((isVision || isSheet) && format is not (ExportFormat.Png or ExportFormat.Jpeg))
        {
            throw new UsageException("The images for models are png or jpeg.");
        }

        string pattern = context.Line.Get("name-pattern") ?? ConvertOptions.DefaultNamePattern;
        try
        {
            OutputNaming.Validate(pattern);
        }
        catch (ArgumentException exception)
        {
            throw new UsageException(exception.Message);
        }

        var options = new ConvertOptions
        {
            Format = format,
            Slides = ConvertCommand.ReadSlides(context.Line.Get("slides")),
            IncludeHidden = context.Line.Has("include-hidden"),
            NamePattern = pattern,
            Overwrite = context.Options.Overwrite,
            Diagnostics = context.Output,
        };
        string? like = context.Line.Get("out-dir");
        string folder = Path.GetFullPath(like ?? Path.GetDirectoryName(Path.GetFullPath(input))!);
        if (File.Exists(folder))
        {
            throw new CliException(ExitCodes.Output, "The value of --out-dir is a file.");
        }

        // Read before the input is, so that a wrong one costs no time.
        Func<Presentation, ConvertOptions> size = Size(context, options);
        using Presentation presentation = context.Load(input);
        string name = Path.GetFileNameWithoutExtension(input);
        IReadOnlyList<Rendered> images = isVision ? Vision(context, presentation, folder, name, options)
            : isSheet ? Sheet(context, presentation, folder, name, options)
            : Slides(context, presentation, folder, name, size(presentation));
        foreach (Rendered image in images)
        {
            context.Output.Done((image.Slide is { } slide ? "slide " + slide.ToString(CultureInfo.InvariantCulture) : "contact sheet") + " -> " + Shown(image.File));
            if (image.Map is { } map)
            {
                context.Output.Done("map -> " + Shown(map));
            }
        }

        context.Output.Json(JsonText.Write(writer =>
        {
            writer.WriteString("input", InputFiles.Display(Path.GetFullPath(input), input));
            writer.Array("images", images, image =>
            {
                writer.WriteStartObject();
                if (image.Slide is { } slide)
                {
                    writer.WriteNumber("slide", slide);
                }

                writer.WriteString("file", Shown(image.File));
                writer.Optional("map", image.Map is { } map ? Shown(map) : null);
                writer.WriteEndObject();
            });
        }));
        return ExitCodes.Success;

        string Shown(string path)
        {
            return InputFiles.Display(path, like ?? input);
        }
    }

    private static Func<Presentation, ConvertOptions> Size(CommandContext context, ConvertOptions options)
    {
        int? width = context.Line.GetNumber("width", 1, MaxSide);
        int? height = context.Line.GetNumber("height", 1, MaxSide);
        double? dpi = context.Line.GetDecimal("dpi", 1, MaxDpi);
        double? scale = context.Line.GetDecimal("scale", 0.01, MaxDpi / 72);
        ExportExecution execution = context.Options.ToExecution();
        if (options.Format != ExportFormat.Svg)
        {
            var raster = new RasterOptions { Width = width, Height = height, Scale = (float?)scale, Dpi = (float)(dpi ?? 96) };
            ConvertOptions images = options with { Raster = execution.Own(raster), Rendering = execution.Own(new RenderOptions()) };
            return _ => images;
        }

        return presentation =>
        {
            // The size of an SVG file is its number of pixels for each inch.
            SlideSize page = presentation.SlideSize;
            double pixels = width / page.Width.ToInches() ?? height / page.Height.ToInches() ?? scale * 72 ?? dpi ?? 96;
            return options with
            {
                Svg = SvgExportOptions.Default with { Rendering = execution.Own(SvgExportOptions.Default.Rendering), Size = SvgSizing(pixels) },
            };
        };
    }

    private static SvgSizing SvgSizing(double pixelsPerInch)
    {
        return new SvgSizing(PixelsPerInch: (float)pixelsPerInch);
    }

    private static List<Rendered> Slides(CommandContext context, Presentation presentation, string folder, string name, ConvertOptions options)
    {
        IReadOnlyList<int> positions = Select(presentation, options);
        options.Validate();
        string output = Path.Combine(folder, name + ExportFormats.GetDefaultExtension(options.Format!.Value));
        ConversionResult result = OutputGuard.Named(() => Converter.Convert(presentation, output, options, context.Token));
        return [.. positions.Zip(result.Outputs, static (position, file) => new Rendered(position, file, null))];
    }

    private static List<Rendered> Vision(CommandContext context, Presentation presentation, string folder, string name, ConvertOptions options)
    {
        IReadOnlyList<int> positions = Select(presentation, options);
        using AtomicOutputSet files = OutputGuard.Open(folder, options.Overwrite);
        Dictionary<int, string> names = OutputGuard.Named(() => Converter.NamesOf(presentation, options.Format!.Value, positions, name, options, null, files));
        bool hasMarks = context.Line.Has("marks");
        ExportExecution execution = context.Options.ToExecution();
        var images = new List<Rendered>(positions.Count);
        foreach (int position in positions)
        {
            Slide slide = presentation.Slides[position - 1];
            VisionImage image = slide.RenderForVision(
                new VisionRenderOptions
                {
                    MaxLongEdge = VisionProfiles.Standard.MaxLongEdge,
                    MaxPixels = VisionProfiles.Standard.MaxPixels,
                    Format = VisionFormat(options),
                    Marks = hasMarks,
                    Render = execution.Own(new RenderOptions()),
                },
                context.Token);
            string file = names[position];
            string? map = null;
            Write(files, file, image.MediaType, image.Data.Span);
            if (hasMarks)
            {
                map = Path.ChangeExtension(file, ".marks.json");
                Write(files, map, "application/json", MarkMapOf(image, ElementRef.Of(slide)));
            }

            images.Add(new Rendered(position, Path.Combine(folder, file), map is null ? null : Path.Combine(folder, map)));
        }

        context.Token.ThrowIfCancellationRequested();
        files.Commit();
        return images;
    }

    private static List<Rendered> Sheet(CommandContext context, Presentation presentation, string folder, string name, ConvertOptions options)
    {
        IReadOnlyList<int> positions = Select(presentation, options);
        using AtomicOutputSet files = OutputGuard.Open(folder, options.Overwrite);
        string file = name + "_contact-sheet" + ExportFormats.GetDefaultExtension(options.Format!.Value);
        string map = name + "_contact-sheet.json";
        OutputGuard.CheckName(file);
        files.ThrowIfTaken(file);
        files.ThrowIfTaken(map);
        ContactSheet sheet = presentation.RenderContactSheet(
            new ContactSheetOptions
            {
                Slides = PageSelection.Slides([.. positions.Select(static position => position - 1)]) with { IncludeHidden = true },
                Format = VisionFormat(options),
                Render = context.Options.ToExecution().Own(new RenderOptions()),
            },
            context.Token);
        Write(files, file, sheet.Image.MediaType, sheet.Image.Data.Span);
        Write(files, map, "application/json", CellsOf(sheet, presentation.Version));
        context.Token.ThrowIfCancellationRequested();
        files.Commit();
        return [new Rendered(null, Path.Combine(folder, file), Path.Combine(folder, map))];
    }

    private static IReadOnlyList<int> Select(Presentation presentation, ConvertOptions options)
    {
        IReadOnlyList<int> positions = FormatDispatch.Select(presentation, options.Format!.Value, options);
        return positions.Count > 0 ? positions : throw new UsageException("No slide is left to render; hidden slides need --include-hidden.");
    }

    private static VisionImageFormat VisionFormat(ConvertOptions options)
    {
        return options.Format == ExportFormat.Jpeg ? VisionImageFormat.Jpeg : VisionImageFormat.Png;
    }

    private static void Write(AtomicOutputSet files, string name, string mediaType, ReadOnlySpan<byte> bytes)
    {
        using Stream stream = files.CreateFile(name, mediaType);
        stream.Write(bytes);
    }

    private static void Write(AtomicOutputSet files, string name, string mediaType, string json)
    {
        Write(files, name, mediaType, Encoding.UTF8.GetBytes(json + "\n"));
    }

    // The result of the tool render_slide: the mark map of chapter 38 with what the image is.
    private static string MarkMapOf(VisionImage image, ElementRef slide)
    {
        using var map = JsonDocument.Parse(image.Marks.ToJson());
        return JsonText.Write(writer =>
        {
            foreach (JsonProperty member in map.RootElement.EnumerateObject())
            {
                member.WriteTo(writer);
            }

            writer.WriteString("slide", slide.ToString());
            writer.WriteNumber("version", image.DeckVersion);
            writer.WriteString("mediaType", image.MediaType);
            writer.WriteNumber("scale", image.Scale);
        });
    }

    // The result of the tool render_contact_sheet.
    private static string CellsOf(ContactSheet sheet, long version)
    {
        return JsonText.Write(writer =>
        {
            writer.WriteNumber("version", version);
            writer.WriteString("mediaType", sheet.Image.MediaType);
            writer.WriteNumber("width", sheet.Image.Width);
            writer.WriteNumber("height", sheet.Image.Height);
            writer.Array("cells", sheet.Cells, cell =>
            {
                writer.WriteStartObject();
                writer.WriteString("slide", cell.Slide.ToString());
                writer.WriteNumber("number", cell.Index + 1);
                writer.WriteStartObject("bounds");
                writer.WriteNumber("x", cell.Bounds.X);
                writer.WriteNumber("y", cell.Bounds.Y);
                writer.WriteNumber("width", cell.Bounds.Width);
                writer.WriteNumber("height", cell.Bounds.Height);
                writer.WriteEndObject();
                writer.WriteEndObject();
            });
        });
    }

    private sealed record Rendered(int? Slide, string File, string? Map);
}
