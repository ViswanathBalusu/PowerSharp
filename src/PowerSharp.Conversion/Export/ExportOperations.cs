// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Ai.Export;
using PowerSharp.Conversion.Export;
using PowerSharp.Export.Pdf;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Profiles;
using PowerSharp.Export.Pdf.Requests;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Svg.Requests;
using PowerSharp.Export.Web;
using PowerSharp.Export.Xps;
using PowerSharp.Export.Xps.Requests;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Threading;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Export.Requests;
using PowerSharp.Rendering.Raster;
using PowerSharp.Security;
using PowerSharp.Shapes;

namespace PowerSharp.Conversion;

/// <summary>
/// Runs the <c>exportPresentation</c> requests of agents and of the command line for every format (spec 27 section 12, FR-PDF-480, FR-PDF-491). The tool
/// <c>export_presentation</c> reaches it through <see cref="IPresentationExporter"/>.
/// </summary>
/// <remarks>
/// <para>
/// The presentation is not changed. The file goes only to the place that <see cref="ExportHostServices.Outputs"/> gives, which gets it when it is complete; passwords come only
/// from <see cref="ExportHostServices.Secrets"/>, unless the host allows them in a request, and are in no result, error or diagnostic.
/// </para>
/// <para>
/// A request makes one file. What a format writes as several files (images of several slides, XAML, Markdown with pictures, the frames of a show) becomes one ZIP file, whose
/// target ends in <c>.zip</c>.
/// </para>
/// <para>The members are safe to use from any thread.</para>
/// </remarks>
public sealed partial class ExportOperations : IPresentationExporter
{
    private const string AltTextRule = "PSL3810";
    private const int MaxTargetLength = 4096;
    private const int MaxSuggestions = 20;
    private const int MaxFrames = 20_000;
    private const int MaxSlideRefs = 10_000;

    private ExportOperations()
    {
    }

    /// <summary>Gets the instance.</summary>
    public static ExportOperations Default { get; } = new();

    /// <inheritdoc/>
    public JsonElement DescribeFormats()
    {
        return ExportFormatCatalog.Describe();
    }

    /// <inheritdoc/>
    public ValueTask<JsonElement> ExecuteAsync(Presentation presentation, JsonElement request, ExportHostServices host, CancellationToken ct = default)
    {
        return ExecuteAsync(presentation, request, host, ExportExecution.Default, ct);
    }

    /// <summary>Checks and runs a request with what the command line sets for all of its commands, such as its fonts. The rest is the same as for a request of an agent.</summary>
    internal static async ValueTask<JsonElement> ExecuteAsync(
        Presentation presentation, JsonElement request, ExportHostServices host, ExportExecution execution, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(host);
        ct.ThrowIfCancellationRequested();
        using var plan = new Plan();
        try
        {
            Prepare(presentation, request, host, plan, takesFiles: execution.Files is not null);
            ExportOutputTarget? target = null;
            try
            {
                ExportOutputRequest? output = plan.Request.Output;
                if (output is not null && execution.Files is null)
                {
                    target = await host.Outputs.ResolveAsync(output.Target, output.Overwrite ?? false, ct).ConfigureAwait(false)
                        ?? throw Refuse(ExportErrorCodes.OutputRefused, "/output/target", "The host refuses the target.");
                }

                CheckAccessibility(presentation, plan);
                if (plan.Request.DryRun == true)
                {
                    Preflight(presentation, plan, execution, ct);
                    return ExportResultJson.Write(plan.Outcome(written: false, pages: plan.CountPages()));
                }

                return await RunAsync(presentation, plan, target, host, execution, ct).ConfigureAwait(false);
            }
            finally
            {
                if (target is not null)
                {
                    await target.DisposeAsync().ConfigureAwait(false);
                }
            }
        }
        catch (RefusedException refused)
        {
            return ExportResultJson.Write(refused.Error, refused.SuggestedOps);
        }
    }

    // Everything that can be checked without the host, in the order of spec 27 section 12.2, and then the secrets.
    private static void Prepare(Presentation presentation, JsonElement json, ExportHostServices host, Plan plan, bool takesFiles)
    {
        plan.Format = FindFormat(json);
        JsonElement request = TakeInlineSecrets(json, host, plan);
        if (!ExportRequestJson.TryRead(request, ExportJsonContext.Default.ExportRequest, string.Empty, out ExportRequest? read, out OpError? error))
        {
            throw new RefusedException(error);
        }

        read = read with { IncludeHidden = read.IncludeHidden ?? AsksForHiddenSlides(read) };
        plan.Request = read;
        if (read.IfMatchVersion is { } expected && expected != presentation.Version)
        {
            throw new RefusedException(ExportRequestJson.Error(
                PsaCodes.StaleRead, "/ifMatchVersion", "The deck changed since it was read.", [MessageText.Invariant(expected)], MessageText.Invariant(presentation.Version)));
        }

        plan.Positions = Select(presentation, read, out IReadOnlyList<int> selected);
        plan.Selected = selected;
        var errors = new List<OpError>();
        plan.Layout = ExportLayoutMapper.ToLayout(read.Layout, errors);
        CheckLayout(plan, errors);
        CheckFormatOptions(plan, errors);
        ThrowFirst(errors);
        if (plan.Format.Format == ExportFormat.Pdf)
        {
            PreparePdf(host, plan, errors);
        }
        else
        {
            PrepareOptions(presentation, plan, errors);
            ThrowFirst(errors);
        }

        if (read.Output is null && read.DryRun != true)
        {
            throw Refuse(ExportErrorCodes.OutputRefused, "/output", "The request names no output.", ["output.target"]);
        }

        if (read.Output is { } output)
        {
            if (string.IsNullOrWhiteSpace(output.Target) || output.Target.Length > MaxTargetLength)
            {
                throw Refuse(ExportErrorCodes.OutputRefused, "/output/target", "The target is empty or too long.");
            }

            plan.IsZip = !takesFiles && output.Target.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
            if (!plan.IsZip && !takesFiles && plan.HasSeveralFiles)
            {
                throw SeveralFiles(plan);
            }
        }
    }

    private static ExportFormatEntry FindFormat(JsonElement json)
    {
        if (json.ValueKind != JsonValueKind.Object || !json.TryGetProperty("format", out JsonElement value) || value.ValueKind != JsonValueKind.String)
        {
            throw new RefusedException(ExportRequestJson.Error(
                PsaCodes.SchemaViolation, json.ValueKind == JsonValueKind.Object ? "/format" : string.Empty, "The request is an object with the format as a name.", ExportFormatCatalog.Names));
        }

        string name = value.GetString()!;
        if (ExportFormatCatalog.Find(name) is { } format)
        {
            return format;
        }

        string shown = name.Length > 32 ? name[..32] : name;
        throw new RefusedException(OutOfScopeErrors.TryCreate(shown, "/format", out OpError? outOfScope)
            ? outOfScope
            : ExportRequestJson.Error(ExportErrorCodes.UnknownFormat, "/format", "No format has the name.", ExportFormatCatalog.Names, MessageText.Sanitize(shown), "Use one of the formats that are listed."));
    }

    // Passwords in the request are refused, or taken out of it before anything reads or reports it (FR-PDF-483).
    private static JsonElement TakeInlineSecrets(JsonElement json, ExportHostServices host, Plan plan)
    {
        if (!json.TryGetProperty("pdf", out JsonElement pdf) || pdf.ValueKind != JsonValueKind.Object
            || !pdf.TryGetProperty("encryption", out JsonElement encryption) || encryption.ValueKind != JsonValueKind.Object)
        {
            return json;
        }

        bool found = false;
        foreach (string name in new[] { "userPassword", "ownerPassword" })
        {
            if (!encryption.TryGetProperty(name, out JsonElement secret))
            {
                continue;
            }

            string pointer = "/pdf/encryption/" + name;
            if (!host.AllowInlineSecrets)
            {
                throw Refuse(ExportErrorCodes.Secret, pointer, "A request has no password in it.", [name + "Ref"], "Ask the user for the name of a secret of the host, and give it in " + name + "Ref.");
            }

            if (secret.ValueKind != JsonValueKind.String || secret.GetString() is not { Length: > 0 } text)
            {
                throw Refuse(ExportErrorCodes.Secret, pointer, "The password is not a text.", ["string"]);
            }

            found = true;
            plan.Keep(name == "userPassword", SecretValue.FromChars(text));
        }

        return !found ? json : ExportResultJson.Write(writer => CopyWithout(json, writer, plan));
    }

    private static void CopyWithout(JsonElement json, Utf8JsonWriter writer, Plan plan)
    {
        foreach (JsonProperty member in json.EnumerateObject())
        {
            if (!member.NameEquals("pdf"))
            {
                member.WriteTo(writer);
                continue;
            }

            writer.WriteStartObject("pdf");
            foreach (JsonProperty part in member.Value.EnumerateObject())
            {
                if (!part.NameEquals("encryption"))
                {
                    part.WriteTo(writer);
                    continue;
                }

                writer.WriteStartObject("encryption");
                foreach (JsonProperty item in part.Value.EnumerateObject())
                {
                    if (!item.NameEquals("userPassword") && !item.NameEquals("ownerPassword"))
                    {
                        item.WriteTo(writer);
                    }
                }

                // The mapper wants a password; these two texts are only marks that no host is asked about.
                Mark(part.Value, writer, "userPasswordRef", plan.UserPassword);
                Mark(part.Value, writer, "ownerPasswordRef", plan.OwnerPassword);
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }

        static void Mark(JsonElement encryption, Utf8JsonWriter writer, string name, SecretValue? secret)
        {
            if (secret is not null && !encryption.TryGetProperty(name, out _))
            {
                writer.WriteString(name, "inline");
            }
        }
    }

    private static IReadOnlyList<int> Select(Presentation presentation, ExportRequest request, out IReadOnlyList<int> selected)
    {
        ExportPageSelection selection = ExportPageSelection.All;
        try
        {
            switch (request.Slides?.ValueKind)
            {
                case null or JsonValueKind.Null:
                    break;
                case JsonValueKind.String:
                    selection = ExportPageSelection.Parse(request.Slides.Value.GetString()!);
                    break;
                case JsonValueKind.Array:
                    selection = ExportPageSelection.FromRefs(SlideRefs(presentation, request.Slides.Value));
                    break;
                default:
                    throw new RefusedException(ExportRequestJson.Error(PsaCodes.SchemaViolation, "/slides", "The slides are refs in an array, or positions in a text.", ["[\"slide:256\"]", "\"1-3,5\""]));
            }

            selected = (selection with { IncludeHidden = true }).Resolve(presentation);
            IReadOnlyList<int> positions = request.IncludeHidden == true ? selected : (selection with { IncludeHidden = false }).Resolve(presentation);
            if (positions.Count > 0)
            {
                return positions;
            }

            throw selected.Count > 0
                ? Refuse(ExportErrorCodes.Selection, "/slides", "Every selected slide is hidden.", ["includeHidden: true"], "Set includeHidden to true, or select other slides.")
                : Refuse(ExportErrorCodes.Selection, "/slides", "The selection has no slide.", hint: "Add a slide first, or select slides that exist.");
        }
        catch (Exception exception) when (exception is FormatException or ArgumentException)
        {
            throw Refuse(ExportErrorCodes.Selection, "/slides", "The selection is not valid, or names a slide that the deck does not have.", [MessageText.Invariant(presentation.Slides.Count) + " slides", "1-3,5,8-"]);
        }
    }

    private static List<ElementRef> SlideRefs(Presentation presentation, JsonElement array)
    {
        var refs = new List<ElementRef>();
        if (array.GetArrayLength() > MaxSlideRefs)
        {
            throw Refuse(ExportErrorCodes.Selection, "/slides", "The selection has too many refs.", ["at most " + MessageText.Invariant(MaxSlideRefs)]);
        }

        foreach (JsonElement item in array.EnumerateArray())
        {
            string pointer = "/slides/" + MessageText.Invariant(refs.Count);
            if (item.ValueKind != JsonValueKind.String)
            {
                throw new RefusedException(ExportRequestJson.Error(PsaCodes.SchemaViolation, pointer, "A ref is a text.", ["slide:256"]));
            }

            string text = item.GetString()!;
            if (RefAliases.Normalize(presentation, text).Ref is not { } reference
                || !RefResolver.Default.TryResolve(presentation, reference, out object? node, out _)
                || node is not Slide slide
                || !ElementRef.TryOf(slide, out ElementRef? canonical))
            {
                throw new RefusedException(ExportRequestJson.Error(
                    ExportErrorCodes.Selection, pointer, "The ref is not the one of a slide of the deck.", ["slide:<id>"], MessageText.Sanitize(text.Length > 64 ? text[..64] : text),
                    "Read the deck again and use the ref of a slide, such as slide:256."));
            }

            refs.Add(canonical);
        }

        return refs;
    }

    private static void CheckLayout(Plan plan, List<OpError> errors)
    {
        string kind = JsonNamingPolicy.CamelCase.ConvertName((plan.Request.Layout?.Kind ?? ExportLayoutKind.Slides).ToString());
        if (!plan.Format.Layouts.Contains(kind))
        {
            errors.Add(ExportRequestJson.Error(PsaCodes.SchemaViolation, "/layout/kind", "The format " + plan.Format.Name + " does not have pages of that kind.", plan.Format.Layouts, kind));
        }
        else if (!plan.Format.HasNotesAndComments && plan.Request.Layout?.Comments?.Position is not (null or ExportCommentsPosition.None))
        {
            errors.Add(ExportRequestJson.Error(PsaCodes.SchemaViolation, "/layout/comments/position", "The format " + plan.Format.Name + " does not show comments.", ["none"]));
        }

        if (plan.Request.SlideFrame == true && plan.Format.Format is not (ExportFormat.Pdf or ExportFormat.Xps))
        {
            errors.Add(ExportRequestJson.Error(PsaCodes.SchemaViolation, "/slideFrame", "The format " + plan.Format.Name + " has no frame around slides.", ["false"], "true"));
        }
    }

    private static void PreparePdf(ExportHostServices host, Plan plan, List<OpError> errors)
    {
        PdfExportOptions options = PdfRequestMapper.Map(plan.Request.Pdf, out PdfExportRequest? request, errors);
        ThrowFirst(errors);
        options = options with { Layout = plan.Layout, SlideFrame = plan.Request.SlideFrame == true ? new SlideFrameStyle() : null };
        try
        {
            plan.Profile = PdfExport.ResolveProfile(options);
        }
        catch (Exception exception) when (exception is PdfExportException or ArgumentException)
        {
            throw Refuse(
                ExportErrorCodes.OptionConflict, options.Encryption is not null && options.Compliance.PdfA != PdfAPart.None ? "/pdf/encryption" : "/pdf/compliance", exception.Message,
                hint: "Leave out the option that conflicts, or use the compliance pdf-1.7.");
        }

        if (options.Encryption is { } encryption)
        {
            plan.UserPassword ??= Resolve(host, request!.Encryption!.UserPasswordRef, "/pdf/encryption/userPasswordRef");
            plan.OwnerPassword ??= Resolve(host, request!.Encryption!.OwnerPasswordRef, "/pdf/encryption/ownerPasswordRef");
            options = options with { Encryption = encryption with { UserPassword = plan.UserPassword, OwnerPassword = plan.OwnerPassword } };
        }

        if (request!.Signature is not null)
        {
            throw Refuse(ExportErrorCodes.NoSigning, "/pdf/signature/certificateRef", "The host has no signing service.", hint: "Leave out signature, or ask the user to set up signing.");
        }

        plan.Pdf = options;
    }

    // The reference itself is not repeated: a model may have put the secret there.
    private static SecretValue? Resolve(ExportHostServices host, string? reference, string pointer)
    {
        if (reference is null)
        {
            return null;
        }

        return host.Secrets.Resolve(reference) ?? throw Refuse(ExportErrorCodes.Secret, pointer, "The host has no secret for the reference.", hint: "Ask the user for the name of a secret that the host has.");
    }

    // What an accessible file needs and the presentation does not have (spec 27 section 12.4, PSA2706). The exporter would find it on the last page; here it costs nothing.
    private static void CheckAccessibility(Presentation presentation, Plan plan)
    {
        if (plan.Profile is not { } profile || !PdfAProfile.NeedsStructure(profile.Compliance))
        {
            return;
        }

        if (DocumentMetadata.GetLanguage(presentation, plan.Pdf!.Metadata) is null)
        {
            throw Refuse(
                ExportErrorCodes.AccessibilityPrerequisite, "/pdf/metadata/language", "The document has no language.", ["en-US"],
                "Set pdf.metadata.language to the language of the text, or give the deck a language with setProperties.");
        }

        if (profile.PdfUa != PdfUaPart.None
            && string.IsNullOrWhiteSpace(DocumentMetadata.GetInformation(presentation, plan.Pdf.Metadata).Title)
            && presentation.Slides.All(static slide => string.IsNullOrWhiteSpace(slide.GetTitle())))
        {
            throw Refuse(
                ExportErrorCodes.AccessibilityPrerequisite, "/pdf/metadata/title", "The document has no title, and no slide has one.",
                hint: "Set pdf.metadata.title, or give the deck a title with setProperties.");
        }

        IReadOnlyList<ElementRef> slides = [.. plan.Positions.Select(position => ElementRef.TryOf(presentation.Slides[position - 1], out ElementRef? slide) ? slide : null).OfType<ElementRef>()];
        LintOptions lint = new LintOptions { OnlyEnabledRules = true, Scope = slides }.WithRule(AltTextRule, new LintRuleSettings { Enabled = true });
        LintReport report = new DeckLinter().Lint(presentation, lint);
        LintFinding[] findings = [.. report.Findings.Where(static finding => finding.RuleId == AltTextRule)];
        if (findings.Length > 0)
        {
            var operations = new List<JsonElement>();
            foreach (LintFinding finding in findings.Take(MaxSuggestions))
            {
                using var document = JsonDocument.Parse(finding.ToJson(OperationRegistry.Core));
                if (document.RootElement.TryGetProperty("suggestedOps", out JsonElement suggested))
                {
                    operations.AddRange(suggested.EnumerateArray().Select(static operation => operation.Clone()));
                }
            }

            throw new RefusedException(
                ExportRequestJson.Error(
                    ExportErrorCodes.AccessibilityPrerequisite, "/pdf/compliance", MessageText.Invariant(findings.Length) + " elements have no alternative text.",
                    [.. findings.Take(MaxSuggestions).Select(static finding => finding.Ref.ToString())], hint: "Describe each of them with setAltText, or mark it as decorative.", target: findings[0].Ref.ToString()),
                operations);
        }
    }

    // The passwords of the options stay out of the rules, and so do the callbacks and sinks of the host.
    private static void Preflight(Presentation presentation, Plan plan, ExportExecution execution, CancellationToken ct)
    {
        object? options = plan.Pdf is { } pdf ? pdf with { Encryption = null } : (object?)plan.Xps ?? (object?)plan.Svg ?? plan.Emf;
        plan.Findings = ExportPreflight.Run(
            presentation, plan.Format.Name, plan.Selected, plan.Request.IncludeHidden == true, options, plan.Profile, execution.Own(new RenderOptions()), isTrial: plan.Request.DryRun == true, ct);
    }

    private static async ValueTask<JsonElement> RunAsync(
        Presentation presentation, Plan plan, ExportOutputTarget? target, ExportHostServices host, ExportExecution execution, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        long started = Stopwatch.GetTimestamp();
        if (host.MaxDuration is { } duration)
        {
            limit.CancelAfter(duration);
        }

        var sink = new CollectingDiagnosticsSink();
        LimitedStream? output = null;
        try
        {
            Preflight(presentation, plan, execution, limit.Token);
            IDiagnosticsSink all = execution.Diagnostics is { } also ? DiagnosticsSinks.Composite(sink, also) : sink;
            if (target is null)
            {
                // The files of the command line. Their owner commits them when all is well.
                DispatchResult several = Write(presentation, plan, null, all, host, execution, limit.Token);
                RequireTimeLeft();
                return ExportResultJson.Write(plan.Outcome(written: true, several.PageCount) with { BytesWritten = execution.Files!.Length, Diagnostics = sink.Diagnostics });
            }

            Stream stream = await target.OpenAsync(plan.MediaType, limit.Token).ConfigureAwait(false);
            output = new LimitedStream(stream, host.MaxOutputBytes);
            DispatchResult result = ParallelismPolicy.IsParallelismSupported
                ? await Task.Run(() => Write(presentation, plan, output, all, host, execution, limit.Token), limit.Token).ConfigureAwait(false)
                : Write(presentation, plan, output, all, host, execution, limit.Token);
            await stream.FlushAsync(limit.Token).ConfigureAwait(false);
            long length = stream.Length;
            stream.Position = 0;
            string digest = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, limit.Token).ConfigureAwait(false));
            RequireTimeLeft();
            await target.CommitAsync(limit.Token).ConfigureAwait(false);
            return ExportResultJson.Write(plan.Outcome(written: true, result.PageCount) with
            {
                BytesWritten = length,
                Sha256 = digest,
                Link = target.Link,
                Statistics = (result.Result as PdfExportResult)?.Statistics,
                Diagnostics = sink.Diagnostics,
            });
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw Refuse(
                ExportErrorCodes.OverBudget, string.Empty, "The export took longer than the host allows.", ["at most " + MessageText.Invariant(host.MaxDuration!.Value.TotalSeconds) + " seconds"],
                "Export fewer slides.");
        }
        catch (Exception) when (output is { IsExceeded: true })
        {
            throw Refuse(
                ExportErrorCodes.OverBudget, string.Empty, "The file is greater than the host allows.", ["at most " + MessageText.Invariant(host.MaxOutputBytes) + " bytes"],
                "Export fewer slides, or use a lower resolution of pictures.");
        }
        catch (Converter.SeveralFilesException)
        {
            throw SeveralFiles(plan);
        }
        catch (PdfExportException exception)
        {
            throw Failed(exception);
        }
        catch (ResourceLimitExceededException exception)
        {
            throw Refuse(ExportErrorCodes.OverBudget, string.Empty, exception.Code + ": " + exception.Message);
        }
        catch (PowerSharpException exception)
        {
            throw Failed(exception);
        }

        // On a busy computer the timer of the limit can be later than the end of the export, so the time is compared before a file is kept.
        void RequireTimeLeft()
        {
            if (host.MaxDuration is { } most && Stopwatch.GetElapsedTime(started) > most)
            {
                limit.Cancel();
            }

            limit.Token.ThrowIfCancellationRequested();
        }
    }

    private static DispatchResult Write(
        Presentation presentation, Plan plan, Stream? stream, IDiagnosticsSink sink, ExportHostServices host, ExportExecution execution, CancellationToken ct)
    {
        ExportFormatEntry format = plan.Format;
        ConvertOptions options = (execution with { Charts = plan.Request.Charts?.ToOptions() ?? execution.Charts }).Apply(new ConvertOptions
        {
            Pdf = plan.Pdf,
            Xps = plan.Xps,
            Raster = plan.Raster,
            Tiff = plan.Tiff,
            Svg = plan.Svg?.Svg,
            Emf = plan.Emf?.Emf,
            Html = plan.Html,
            Html5 = plan.Html5,
            Markdown = plan.Markdown,
            Xaml = plan.Xaml,
            Gif = plan.Gif,
        });

        // Names in a ZIP file are made here and not from the deck.
        string name = plan.IsZip && plan.Markdown is { } markdown ? markdown.FileName : (execution.Files is null ? "presentation" : execution.BaseName) + plan.Extension;
        using ZipExportOutput? zip = plan.IsZip ? new ZipExportOutput(stream!, leaveOpen: true) : null;
        IExportOutput output = execution.Files ?? (IExportOutput?)zip ?? new Converter.SingleOutput(stream!);
        if (format.Format is not { } known)
        {
            var signed = SealedOutput.For(presentation, output);
            FramesExportResult frames = presentation.SaveAsFrames(signed ?? output, FrameOptions(plan, options.Rendering!, sink), ct);
            signed?.Complete();
            return new DispatchResult(frames.Summary.PageCount, frames);
        }

        if (plan.Shapes.Count > 0 || (plan.IsZip && known is ExportFormat.Svg or ExportFormat.Emf))
        {
            return WriteDrawings(presentation, plan, new DispatchTarget(output, name, sink) { Progress = host.Progress }, options, ct);
        }

        Dictionary<int, string>? names = execution.Files is { } files && IsPerSlide(format)
            ? Converter.NamesOf(presentation, known, plan.Positions, execution.BaseName, new ConvertOptions { NamePattern = execution.NamePattern }, namer: null, files)
            : null;
        var target = new DispatchTarget(output, name, sink)
        {
            NameOf = (_, position) => names is null ? FormattableString.Invariant($"slide-{position:000}{format.Extension}") : names[position],
            Progress = host.Progress,
            HasFiles = plan.HasWebFiles,
            HasOwnNames = plan.HasXamlNames,
        };
        return FormatDispatch.Write(presentation, known, plan.Positions, target, plan.HasExternalFiles ? options with { Svg = options.Svg! with { Resources = output } } : options, ct);
    }

    private static FrameGenerationOptions FrameOptions(Plan plan, RenderOptions rendering, IDiagnosticsSink sink)
    {
        return (plan.Frames ?? new FrameGenerationOptions()) with
        {
            Pages = ExportPageSelection.FromPositions([.. plan.Positions]) with { IncludeHidden = true },
            IncludeHiddenSlides = true,
            Rendering = rendering with { Diagnostics = sink },
        };
    }

    private static bool IsPerSlide(ExportFormatEntry format)
    {
        return format.Format is { } known && ExportFormats.GetKind(known) == ExportFormatKind.PerSlide;
    }

    private static RefusedException SeveralFiles(Plan plan)
    {
        ExportFormatEntry format = plan.Format;
        return format.Format is ExportFormat.Svg or ExportFormat.Emf
            ? new RefusedException(SvgRequestValidator.SeveralFiles(format.Name, plan.HasExternalFiles))
            : Refuse(
                ExportErrorCodes.OutputRefused, "/output/target", "The format " + format.Name + " writes several files for this selection, and an output is one file.", ["a target that ends in .zip"],
                IsPerSlide(format) ? "Use a target that ends in .zip, or select one slide." : "Use a target that ends in .zip.");
    }

    private static RefusedException Failed(PowerSharpException exception)
    {
        string code = exception.Code.ToString();
        string message = code + ": " + exception.Message;
        return code switch
        {
            "PS2701" => Refuse(ExportErrorCodes.OptionConflict, "/pdf", message),
            "PS2704" => Refuse(ExportErrorCodes.Selection, "/slides", message),
            "PS2717" => Refuse(ExportErrorCodes.FontNotEmbeddable, "/pdf/fonts/restricted", message, ["outline", "raster"], "Set pdf.fonts.restricted to outline, or give the text another font with formatText."),
            "PS2724" => Refuse(ExportErrorCodes.AccessibilityPrerequisite, "/pdf/metadata/language", message),
            "PS2803" => Refuse(
                XpsRequestValidator.FontCode, "/xps/fonts/restricted", message, ["outline", "raster"], "Set xps.fonts.restricted to outline, or give the text another font with formatText."),
            "PS2728" => Refuse(ExportErrorCodes.AccessibilityPrerequisite, "/pdf/compliance", message),
            _ => Refuse(ExportErrorCodes.Failed, string.Empty, message),
        };
    }

    private static void ThrowFirst(List<OpError> errors)
    {
        if (errors.Count > 0)
        {
            throw new RefusedException(errors[0]);
        }
    }

    private static RefusedException Refuse(string code, string pointer, string detail, IReadOnlyList<string>? expected = null, string? hint = null)
    {
        return new RefusedException(ExportRequestJson.Error(code, pointer, detail, expected, hint: hint));
    }

    // Ends a request that is refused; it never leaves this class.
    private sealed class RefusedException(OpError error, IReadOnlyList<JsonElement>? suggestedOps = null) : Exception(error.Message)
    {
        public OpError Error { get; } = error;

        public IReadOnlyList<JsonElement>? SuggestedOps { get; } = suggestedOps;
    }

    // What a request asks for, as far as it was checked. It owns the secrets.
    private sealed class Plan : IDisposable
    {
        public ExportFormatEntry Format { get; set; } = null!;

        public ExportRequest Request { get; set; } = null!;

        public IReadOnlyList<int> Positions { get; set; } = [];

        /// <summary>Gets or sets the positions of the selection with its hidden slides, exported or not.</summary>
        public IReadOnlyList<int> Selected { get; set; } = [];

        public PageLayoutOptions Layout { get; set; } = SlidePageLayout.Default;

        public PdfExportOptions? Pdf { get; set; }

        public PdfProfile? Profile { get; set; }

        public SecretValue? UserPassword { get; set; }

        public SecretValue? OwnerPassword { get; set; }

        public bool IsZip { get; set; }

        /// <summary>Gets or sets the findings of the preflight.</summary>
        public IReadOnlyList<JsonElement> Findings { get; set; } = [];

        public XpsExportOptions? Xps { get; set; }

        public RasterOptions? Raster { get; set; }

        public TiffOptions? Tiff { get; set; }

        public SvgDeckOptions? Svg { get; set; }

        public EmfDeckOptions? Emf { get; set; }

        public HtmlExportOptions? Html { get; set; }

        public Html5ExportOptions? Html5 { get; set; }

        /// <summary>Gets or sets a value indicating whether a web page has files beside it.</summary>
        public bool HasWebFiles { get; set; }

        public MarkdownExportOptions? Markdown { get; set; }

        public XamlExportOptions? Xaml { get; set; }

        /// <summary>Gets or sets a value indicating whether the request names the pages of XAML.</summary>
        public bool HasXamlNames { get; set; }

        public GifExportOptions? Gif { get; set; }

        public FrameGenerationOptions? Frames { get; set; }

        /// <summary>Gets or sets the shapes that are written in place of the slides.</summary>
        public IReadOnlyList<Shape> Shapes { get; set; } = [];

        /// <summary>Gets a value indicating whether pictures or fonts of SVG are files of their own.</summary>
        public bool HasExternalFiles => Svg is { } deck && (deck.Svg.Images == SvgResourceMode.External || deck.Svg.Fonts == SvgFontMode.Link);

        public bool HasSeveralFiles => Format.Format is null or ExportFormat.Xaml || HasExternalFiles || HasWebFiles || (IsPerSlide(Format) && (Shapes.Count > 0 ? Shapes.Count : Positions.Count) > 1);

        public string MediaType => IsZip ? ExportFormatCatalog.ZipMediaType : Xps is { } xps ? XpsRequestValidator.FileOf(xps.Variant).MediaType : Format.MediaType;

        public string Extension => Xps is { } xps ? XpsRequestValidator.FileOf(xps.Variant).Extension : Format.Extension;

        public void Keep(bool isUser, SecretValue secret)
        {
            if (isUser)
            {
                UserPassword = secret;
            }
            else
            {
                OwnerPassword = secret;
            }
        }

        // Without drawing: notes that go on to another page are not known yet.
        public int CountPages()
        {
            if (Shapes.Count > 0)
            {
                return Shapes.Count;
            }

            int perPage = Layout is HandoutPageLayout ? Request.Layout?.Handout?.SlidesPerPage ?? 6 : 1;
            return (Positions.Count + perPage - 1) / perPage;
        }

        public ExportOutcome Outcome(bool written, int pages)
        {
            return new ExportOutcome { Format = Format.Name, Written = written, PageCount = pages, Target = Request.Output?.Target, MediaType = MediaType, Profile = Profile, Preflight = Findings };
        }

        public void Dispose()
        {
            UserPassword?.Dispose();
            OwnerPassword?.Dispose();
        }
    }
}
