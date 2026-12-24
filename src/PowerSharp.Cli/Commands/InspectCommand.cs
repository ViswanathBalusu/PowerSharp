// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.Cli.Output;
using PowerSharp.Conversion;
using PowerSharp.Inspection;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Reporting;

namespace PowerSharp.Cli.Commands;

/// <summary><c>inspect</c> (FR-LOW-146): what <see cref="PresentationInfo"/> knows without loading the presentation, and on request the parts, properties, text and hidden data.</summary>
internal static class InspectCommand
{
    /// <summary>Makes the command.</summary>
    public static CommandSpec Create(OutputFormatTable formats)
    {
        return new CommandSpec(
            "inspect",
            "Show the format, protection and content of a presentation.",
            "<input> [--parts] [--properties] [--text] [--hidden-data]",
            1,
            1,
            FindingOutput.With(
                formats,
                new("parts", "List the parts of the package."),
                new("properties", "Show the document properties."),
                new("text", "Show the text of the slides, their notes and comments."),
                new("hidden-data", "Report what the file has besides its visible content, such as comments, notes and metadata.")),
            Run);
    }

    private static int Run(CommandContext context)
    {
        string input = InputFiles.Single(context.Line.Arguments[0]);
        FindingOutput.Check(context);
        bool reports = context.Formats.Options.Any(option => context.Line.Has(option.Name));
        int exitCode = ExitCodes.Success;
        PresentationInfo info = InputFiles.Read(() => Presentation.Inspect(
            input,
            new InspectOptions
            {
                Password = context.Password,
                MaxPasswordAttempts = 1,
                Limits = context.Options.Limits,
                Diagnostics = new DiagnosticsOptions { Sink = context.Output },
                IncludeContentSummary = true,
            }));
        IReadOnlyList<PackagePartInfo>? parts = context.Line.Has("parts") ? info.Package.Parts : null;
        List<(string Name, string Value)>? properties = null;
        if (context.Line.Has("properties"))
        {
            properties = Properties(InputFiles.Read(info.ReadProperties));
        }

        PresentationText? text = null;
        InspectionReport? hidden = null;
        string? hiddenJson = null;
        IReadOnlyList<(string Name, object? Value)> facts = Facts(info, null);

        // The slides of an encrypted file are known only after it is loaded.
        if (context.Line.Has("text") || context.Line.Has("hidden-data") || reports || (info.SlideCount is null && context.Password is not null))
        {
            using Presentation presentation = context.Load(input);
            context.Token.ThrowIfCancellationRequested();
            facts = Facts(info, presentation);
            if (context.Line.Has("text"))
            {
                text = PresentationText.Extract(presentation, new TextExtractionOptions { IncludeHidden = true, IncludeNotes = true, IncludeComments = true });
            }

            if (reports)
            {
                // The hidden data are what is found here, and only an error of them is a failure of the command.
                var findings = new InputFindings(InputFiles.Display(System.IO.Path.GetFullPath(input), input), presentation.Inspect(InspectionOptions.Default).ToFindings(), null, presentation);
                var report = new FindingReport("inspect", DiagnosticSeverity.Error, [findings]);
                FindingOutput.WriteFiles(context, report);
                exitCode = report.Counted > 0 ? ExitCodes.Findings : ExitCodes.Success;
            }

            if (context.Line.Has("hidden-data"))
            {
                hidden = presentation.Inspect(InspectionOptions.Default);
                hiddenJson = InspectDocumentTool.Run(presentation).Report;
            }
        }

        string shown = InputFiles.Display(System.IO.Path.GetFullPath(input), input);
        context.Output.Json(JsonText.Write(writer =>
        {
            writer.WriteString("input", shown);
            foreach ((string name, object? value) in facts)
            {
                WriteFact(writer, name, value);
            }

            if (parts is not null)
            {
                writer.Array("parts", parts, part =>
                {
                    writer.WriteStartObject();
                    writer.WriteString("name", part.Name);
                    writer.Optional("contentType", part.ContentType);
                    writer.WriteNumber("size", part.UncompressedSize);
                    writer.WriteNumber("compressedSize", part.CompressedSize);
                    writer.WriteEndObject();
                });
            }

            if (properties is not null)
            {
                writer.Array("properties", properties, property =>
                {
                    writer.WriteStartObject();
                    writer.WriteString("name", property.Name);
                    writer.WriteString("value", property.Value);
                    writer.WriteEndObject();
                });
            }

            if (text is not null)
            {
                writer.Raw("text", text.ToJson());
            }

            if (hiddenJson is not null)
            {
                writer.Raw("hiddenData", hiddenJson);
            }
        }));

        foreach ((string name, object? value) in facts)
        {
            if (value is not null)
            {
                context.Output.Line(name + ": " + Show(value));
            }
        }

        foreach (PackagePartInfo part in parts ?? [])
        {
            context.Output.Line(string.Create(CultureInfo.InvariantCulture, $"part {part.Name} ({part.ContentType ?? "unknown type"}, {part.UncompressedSize} bytes)"));
        }

        foreach ((string name, string value) in properties ?? [])
        {
            context.Output.Line("property " + name + ": " + value);
        }

        foreach (Finding finding in hidden?.ToFindings() ?? [])
        {
            context.Output.Line("hidden data " + finding.RuleId + ": " + finding.Message);
        }

        if (text is not null)
        {
            // Slides are apart by a form feed, which is a control character for a terminal.
            context.Output.Text(text.ToPlainText().Replace("\f", "\n", StringComparison.Ordinal));
        }

        return exitCode;
    }

    private static List<(string Name, object? Value)> Facts(PresentationInfo info, Presentation? loaded)
    {
        return
        [
            ("format", ConsoleOutput.Camel(info.Format)),
            ("conformance", info.Conformance is { } conformance ? ConsoleOutput.Camel(conformance) : null),
            ("isEncrypted", info.IsEncrypted),
            ("encryption", info.Encryption is { } encryption ? string.Create(CultureInfo.InvariantCulture, $"{encryption.Cipher} {encryption.KeyBits} {encryption.Hash}") : null),
            ("isPasswordProtected", info.IsPasswordProtected),
            ("isWriteProtected", info.IsWriteProtected),
            ("isIrmProtected", info.IsIrmProtected),
            ("hasMacros", info.HasMacros),
            ("hasDigitalSignatures", info.HasDigitalSignatures),
            ("hasSensitivityLabels", info.HasSensitivityLabels),
            ("slideCount", info.SlideCount ?? loaded?.Slides.Count),
            ("slideWidthPt", (info.SlideSize ?? loaded?.SlideSize)?.Width.ToPoints()),
            ("slideHeightPt", (info.SlideSize ?? loaded?.SlideSize)?.Height.ToPoints()),

            // Which slides are hidden is in the slides themselves, which only a loaded presentation has.
            ("hiddenSlideCount", loaded?.Slides.Count(static slide => slide.Hidden)),
            ("notesPageCount", info.Content?.NotesPageCount),
            ("commentCount", info.Content?.CommentCount),
            ("embeddedObjectCount", info.Content?.EmbeddedObjectCount),
            ("customXmlPartCount", info.Content?.CustomXmlPartCount),
            ("externalRelationshipCount", info.Content?.ExternalRelationshipCount),
        ];
    }

    private static void WriteFact(Utf8JsonWriter writer, string name, object? value)
    {
        switch (value)
        {
            case null:
                writer.WriteNull(name);
                break;
            case bool flag:
                writer.WriteBoolean(name, flag);
                break;
            case int number:
                writer.WriteNumber(name, number);
                break;
            case double number:
                writer.WriteNumber(name, number);
                break;
            default:
                writer.WriteString(name, (string)value);
                break;
        }
    }

    private static string Show(object value)
    {
        return value is bool flag ? flag ? "yes" : "no" : ((IConvertible)value).ToString(CultureInfo.InvariantCulture);
    }

    private static List<(string Name, string Value)> Properties(DocumentProperties properties)
    {
        CoreProperties core = properties.Core;
        ExtendedProperties extended = properties.Extended;
        (string Name, string? Value)[] all =
        [
            ("title", core.Title),
            ("subject", core.Subject),
            ("creator", core.Creator),
            ("keywords", core.Keywords),
            ("description", core.Description),
            ("lastModifiedBy", core.LastModifiedBy),
            ("revision", core.Revision),
            ("created", Date(core.Created)),
            ("modified", Date(core.Modified)),
            ("lastPrinted", Date(core.LastPrinted)),
            ("category", core.Category),
            ("contentStatus", core.ContentStatus),
            ("contentType", core.ContentType),
            ("identifier", core.Identifier),
            ("language", core.Language),
            ("version", core.Version),
            ("application", extended.Application),
            ("appVersion", extended.AppVersion),
            ("company", extended.Company),
            ("manager", extended.Manager),
            ("template", extended.Template),
            ("presentationFormat", extended.PresentationFormat),
            ("hyperlinkBase", extended.HyperlinkBase),
            .. properties.Custom.Select(static property => ("custom:" + property.Name, (string?)property.Value.ToString())),
        ];
        return [.. all.Where(static property => !string.IsNullOrEmpty(property.Value)).Select(static property => (property.Name, property.Value!))];
    }

    private static string? Date(DateTimeOffset? date)
    {
        return date?.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
    }
}
