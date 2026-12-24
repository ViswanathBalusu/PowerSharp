// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using PowerSharp.Cli.Commands;
using PowerSharp.Cli.Security;
using PowerSharp.Conversion;

namespace PowerSharp.Cli;

/// <summary>The presentation that a command writes: its format is the one of its extension, and it is there completely or not at all.</summary>
/// <param name="Path">The file.</param>
/// <param name="Format">The format.</param>
internal sealed record DocumentOutput(string Path, ExportFormat Format)
{
    /// <summary>Checks the output before the work starts.</summary>
    /// <exception cref="UsageException">The extension is not one of a presentation.</exception>
    /// <exception cref="CliException">The file exists or cannot be written.</exception>
    public static DocumentOutput Of(string path, bool overwrite)
    {
        if (!ExportFormats.TryFromExtension(System.IO.Path.GetExtension(path), out ExportFormat format) || ExportFormats.GetKind(format) != ExportFormatKind.Document)
        {
            throw new UsageException("The output needs the extension of a presentation, such as .pptx or .odp; 'powersharp convert' writes the other formats.");
        }

        OutputGuard.Check(path, overwrite);
        return new DocumentOutput(path, format);
    }

    /// <summary>Loads the input. When it is the output too, the file is read completely first, because it is replaced while the presentation is open.</summary>
    public Presentation Load(CommandContext context, string input)
    {
        return File.Exists(Path)
            ? InputFiles.Read(() =>
            {
                context.Token.ThrowIfCancellationRequested();
                LoadOptions options = context.Options.ToLoadOptions(context.Password, context.Output) with { SourceAccess = Primitives.Blobs.SourceAccess.LoadIntoMemory };
                return Presentation.Load(input, options);
            })
            : context.Load(input);
    }

    /// <summary>Writes the presentation.</summary>
    public void Save(CommandContext context, Presentation presentation)
    {
        var options = new ConvertOptions { Format = Format, Overwrite = context.Options.Overwrite, Diagnostics = context.Output };
        _ = Converter.Convert(presentation, Path, options, context.Token);
    }

    /// <summary>Shows the path.</summary>
    public string Display()
    {
        return InputFiles.Display(System.IO.Path.GetFullPath(Path), Path);
    }
}
