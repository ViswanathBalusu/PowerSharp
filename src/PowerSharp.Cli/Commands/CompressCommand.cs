// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO;
using PowerSharp.Cli.Output;
using PowerSharp.Conversion;

namespace PowerSharp.Cli.Commands;

/// <summary><c>compress</c> (FR-LOW-153): a smaller copy of a presentation through <see cref="PresentationCompressor"/>.</summary>
internal static class CompressCommand
{
    /// <summary>Gets the command.</summary>
    public static CommandSpec Spec { get; } = new(
        "compress",
        "Write a smaller copy of a presentation.",
        "<input> -o output [--dpi n] [--quality n]",
        1,
        1,
        [
            new("output", "The presentation to write.", "path", 'o'),
            new("dpi", "The resolution that pictures keep, in pixels per inch; 220 by default.", "n"),
            new("quality", "The quality of JPEG pictures, 1 to 100; 85 by default.", "n"),
            new("delete-cropped", "Delete the parts of pictures that are cropped."),
            new("png-to-jpeg", "Write opaque PNG pictures as JPEG when that is smaller."),
            new("no-images", "Leave pictures as they are."),
            new("no-fonts", "Keep every character of embedded fonts."),
            new("keep-masters", "Keep masters and layouts that no slide uses."),
        ],
        Run);

    private static int Run(CommandContext context)
    {
        string input = InputFiles.Single(context.Line.Arguments[0]);
        var output = DocumentOutput.Of(context.Line.Require("output"), context.Options.Overwrite);
        var images = new ImageCompressionOptions();
        images = images with
        {
            TargetDpi = context.Line.GetNumber("dpi", 1, 4800) ?? images.TargetDpi,
            JpegQuality = context.Line.GetNumber("quality", 1, 100) ?? images.JpegQuality,
            DeleteCroppedAreas = context.Line.Has("delete-cropped"),
            ConvertOpaquePngToJpeg = context.Line.Has("png-to-jpeg"),
        };
        bool keepsMasters = context.Line.Has("keep-masters");
        var options = new CompressionOptions
        {
            RemoveUnusedMasters = !keepsMasters,
            RemoveUnusedLayouts = !keepsMasters,
            CompressImages = !context.Line.Has("no-images"),
            SubsetFonts = !context.Line.Has("no-fonts"),
            Images = images,
            Diagnostics = context.Output,
        };
        long before = new FileInfo(input).Length;
        using Presentation presentation = output.Load(context, input);
        CompressionReport report = PresentationCompressor.Compress(presentation, options, context.Token);
        output.Save(context, presentation);
        long after = new FileInfo(output.Path).Length;

        context.Output.Done(string.Create(
            CultureInfo.InvariantCulture,
            $"removed: {report.RemovedMasters} masters, {report.RemovedLayouts} layouts, {report.RemovedMedia} media files"));
        context.Output.Done(string.Create(
            CultureInfo.InvariantCulture, $"pictures: {report.Images.DownsampledImages} made smaller, {report.Images.BytesBefore} -> {report.Images.BytesAfter} bytes"));
        context.Output.Done(string.Create(
            CultureInfo.InvariantCulture, $"fonts: {report.Fonts.SubsetFonts} subset, {report.Fonts.BytesBefore} -> {report.Fonts.BytesAfter} bytes"));
        context.Output.Done(string.Create(CultureInfo.InvariantCulture, $"file: {before} -> {after} bytes -> ") + output.Display());
        context.Output.Json(JsonText.Write(writer =>
        {
            writer.WriteString("input", InputFiles.Display(Path.GetFullPath(input), input));
            writer.WriteString("output", output.Display());
            writer.WriteNumber("fileBytesBefore", before);
            writer.WriteNumber("fileBytesAfter", after);
            writer.WriteNumber("bytesSaved", report.BytesSaved);
            writer.WriteNumber("removedMasters", report.RemovedMasters);
            writer.WriteNumber("removedLayouts", report.RemovedLayouts);
            writer.WriteNumber("removedMedia", report.RemovedMedia);
            writer.WriteNumber("mediaBytesBefore", report.MediaBytesBefore);
            writer.WriteNumber("mediaBytesAfter", report.MediaBytesAfter);
            writer.WriteStartObject("images");
            writer.WriteNumber("downsampled", report.Images.DownsampledImages);
            writer.WriteNumber("bytesBefore", report.Images.BytesBefore);
            writer.WriteNumber("bytesAfter", report.Images.BytesAfter);
            writer.WriteEndObject();
            writer.WriteStartObject("fonts");
            writer.WriteNumber("subset", report.Fonts.SubsetFonts);
            writer.WriteNumber("kept", report.Fonts.KeptFonts);
            writer.WriteNumber("bytesBefore", report.Fonts.BytesBefore);
            writer.WriteNumber("bytesAfter", report.Fonts.BytesAfter);
            writer.WriteEndObject();
        }));
        return ExitCodes.Success;
    }
}
