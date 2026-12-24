// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Themes;

/// <summary>
/// The options of <see cref="Theme.Load"/>: the limits that bound the reading of a theme file, which is untrusted input, and where its diagnostics go.
/// </summary>
public sealed record ThemeLoadOptions : OptionsBase
{
    /// <summary>Gets the options with every member at its default.</summary>
    public static ThemeLoadOptions Default { get; } = new();

    /// <summary>Gets the limits that bound the load. The default is <see cref="ResourceLimits.Server"/>.</summary>
    public ResourceLimits Limits { get; init; } = ResourceLimits.Server;

    /// <summary>Gets the diagnostics settings of the load. The default is <see cref="DiagnosticsOptions.Default"/>.</summary>
    public DiagnosticsOptions Diagnostics { get; init; } = DiagnosticsOptions.Default;

    /// <inheritdoc/>
    public override void Validate()
    {
        RequireNotNull(Limits, nameof(Limits));
        RequireNotNull(Diagnostics, nameof(Diagnostics));
        try
        {
            Limits.Validate();
            Diagnostics.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(Limits), exception.Message);
        }
    }
}

/// <summary>
/// Theme files (spec 08 section 5.5, FR-THM-160, FR-THM-161, SR-THM-050, SR-THM-051): reads <c>.thmx</c> packages, theme XML and the theme of the
/// first slide master of a presentation or template, and writes <c>.thmx</c> packages.
/// </summary>
internal static class ThemeFile
{
    private const string ThemeContentType = "application/vnd.openxmlformats-officedocument.theme+xml";
    private const string ManagerContentType = "application/vnd.openxmlformats-officedocument.themeManager+xml";
    private const string ManagerPart = "/theme/theme/themeManager.xml";
    private const string OverrideContentType = "application/vnd.openxmlformats-officedocument.themeOverride+xml";
    private const string OverridePart = "/theme/theme/themeOverride1.xml";
    private const string ThemePart = "/theme/theme/theme1.xml";

    private static readonly string s_officeDocument = OoxmlNamespaces.RelationshipsTransitional + "/officeDocument";
    private static readonly string s_override = OoxmlNamespaces.RelationshipsTransitional + "/themeOverride";
    private static readonly string s_theme = OoxmlNamespaces.RelationshipsTransitional + "/theme";

    internal static Theme Load(Stream stream, ThemeLoadOptions options)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        DiagnosticsReporter diagnostics = options.Diagnostics.CreateReporter();
        using MemoryStream data = Buffer(stream, options.Limits, diagnostics);
        ReadOnlySpan<byte> bytes = data.GetBuffer().AsSpan(0, (int)data.Length);
        if (bytes is [(byte)'P', (byte)'K', ..])
        {
            return LoadPackage(data, options, diagnostics);
        }

        if (LooksLikeXml(bytes))
        {
            using var scope = new OperationScope(options.Limits, diagnostics);
            var context = new PptxReadContext(scope);
            return ReadTheme(diagnostics, "theme XML", () => context.OpenStream(data, "theme XML", ownsStream: false), context);
        }

        PptxReader.ThrowUnsupported(diagnostics, DocumentFormat.Pptx, "The input is not a theme package, a theme XML document or a presentation package.");
        return null!;
    }

    internal static void Save(Theme theme, Stream stream)
    {
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(stream);
        Save(ThemePart, ThemeContentType, s_theme, ThemeNodes.Of(theme), (output, scope, name) => ThemePartWiring.WritePart(theme, output, scope, name), stream);
    }

    /// <summary>Saves a theme override as a theme package whose manager leads to the override. PPT files keep the override of a page in this form.</summary>
    /// <param name="themeOverride">The override.</param>
    /// <param name="stream">The stream, which stays open.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void SaveOverride(ThemeOverride themeOverride, Stream stream)
    {
        ArgumentNullException.ThrowIfNull(themeOverride);
        ArgumentNullException.ThrowIfNull(stream);
        Save(
            OverridePart, OverrideContentType, s_override, ThemeNodes.Of(themeOverride), (output, scope, name) => ThemeOverridePartMapper.WritePart(themeOverride, output, scope, name), stream);
    }

    private static void Save(string name, string contentType, string relationship, IEnumerable<ModelNode> nodes, Action<Stream, OperationScope, string> write, Stream stream)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        using var package = OpcPackage.Create();
        var managerName = PartName.Parse(ManagerPart);
        var themeName = PartName.Parse(name);
        OpcPart manager = package.AddPart(managerName, ManagerContentType);
        using (Stream output = manager.OpenWrite())
        {
            byte[] xml = Encoding.UTF8.GetBytes(
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n<a:themeManager xmlns:a=\"" + ThemeXml.DrawingMlNamespace + "\"/>");
            output.Write(xml);
        }

        OpcPart part = package.AddPart(themeName, contentType);
        using (Stream output = part.OpenWrite())
        {
            write(output, scope, themeName.Value);
        }

        _ = package.Relationships.AddInternal(s_officeDocument, managerName, "rId1");
        _ = manager.Relationships.AddInternal(relationship, themeName, "rId1");
        WriteTargets(nodes, package, part);
        package.Save(stream, new PackageWriteOptions(), null, scope);
    }

    // The images and external targets that the content of the theme names, under the identifiers that the theme part was written with.
    private static void WriteTargets(IEnumerable<ModelNode> nodes, OpcPackage package, OpcPart part)
    {
        var written = new Dictionary<PresentationImage, PartName>();
        var done = new HashSet<string>(StringComparer.Ordinal);
        foreach (ModelNode node in nodes)
        {
            if (!ThemeRelationshipTargets.TryGet(node, out ThemeTargetSet? set) || set is null)
            {
                continue;
            }

            foreach (string id in ThemeRelationshipReferences.OfNode(node))
            {
                if (!set.Targets.TryGetValue(id, out ThemeRelationshipTarget target) || !done.Add(id))
                {
                    continue;
                }

                string type = target.IsImageLayer ? RelationshipBlipWriteHost.HdPhotoRelationshipType : RelationshipBlipWriteHost.ImageRelationshipType;
                if (target.Image is { } image)
                {
                    if (!written.TryGetValue(image, out PartName name))
                    {
                        name = PartName.Parse(string.Create(CultureInfo.InvariantCulture, $"/theme/media/image{written.Count + 1}.{ExtensionOf(image.ContentType)}"));
                        OpcPart media = package.AddPart(name, image.ContentType);
                        using (Stream output = media.OpenWrite())
                        using (Stream input = image.OpenRead())
                        {
                            input.CopyTo(output);
                        }

                        written.Add(image, name);
                    }

                    _ = part.Relationships.AddInternal(type, name, id);
                }
                else if (target.ExternalTarget is { } external)
                {
                    _ = part.Relationships.Add(target.Type ?? type, external, TargetMode.External, id);
                }
            }
        }
    }

    private static string ExtensionOf(string contentType)
    {
        return contentType switch
        {
            "image/png" => "png",
            "image/jpeg" => "jpeg",
            "image/gif" => "gif",
            "image/bmp" => "bmp",
            "image/tiff" => "tiff",
            "image/svg+xml" => "svg",
            "image/x-emf" => "emf",
            "image/x-wmf" => "wmf",
            "image/webp" => "webp",
            "image/vnd.ms-photo" => "wdp",
            _ => "bin",
        };
    }

    // The most bytes that are set aside before anything is read.
    private const long MaxBufferHint = 16 << 20;

    private static MemoryStream Buffer(Stream stream, ResourceLimits limits, DiagnosticsReporter diagnostics)
    {
        // The length that a stream gives is a hint for the size of the buffer only; what is read decides.
        long expected = stream.CanSeek ? Math.Clamp(stream.Length - stream.Position, 0, Math.Clamp(limits.MaxInputBytes, 0, MaxBufferHint)) : 0;
        var data = new MemoryStream((int)expected);
        byte[] chunk = ArrayPool<byte>.Shared.Rent(81920);
        try
        {
            int read;
            while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
            {
                if (data.Length + read > limits.MaxInputBytes)
                {
                    diagnostics.ThrowLimitExceeded(LimitIds.MaxInputBytes, limits.MaxInputBytes, data.Length + read);
                }

                data.Write(chunk, 0, read);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk);
        }

        data.Position = 0;
        return data;
    }

    private static bool LooksLikeXml(ReadOnlySpan<byte> bytes)
    {
        if (bytes is [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..])
        {
            return true;
        }

        if (bytes is [0xEF, 0xBB, 0xBF, ..])
        {
            bytes = bytes[3..];
        }

        bytes = bytes.TrimStart(" \t\r\n"u8);
        return bytes is [(byte)'<', ..];
    }

    private static Theme ReadTheme(DiagnosticsReporter diagnostics, string partName, Func<PptxPartReader> open, PptxReadContext context)
    {
        Theme? theme = null;
        try
        {
            using PptxPartReader reader = open();
            theme = ThemePartReader.Read(context, reader);
            while (reader.Read())
            {
            }
        }
        catch (XmlException exception)
        {
            PptxReader.ThrowMalformedMainPart(diagnostics, DocumentFormat.Pptx, partName, exception);
        }

        if (theme is null)
        {
            PptxReader.ThrowUnsupported(diagnostics, DocumentFormat.Pptx, "The XML document is not a theme.");
        }

        return theme;
    }

    private static Theme LoadPackage(MemoryStream data, ThemeLoadOptions options, DiagnosticsReporter diagnostics)
    {
        using var scope = new OperationScope(options.Limits, diagnostics);
        DocumentFormat format;
        using (var package = OpcPackage.Open(data, PackageReadOptions.Default, scope))
        {
            OpcPart main = PptxReader.FindMainPart(package, diagnostics, DocumentFormat.Pptx);
            OpcPart? part = null;
            if (string.Equals(main.ContentType, ThemeContentType, StringComparison.OrdinalIgnoreCase))
            {
                part = main;
            }
            else if (string.Equals(main.ContentType, ManagerContentType, StringComparison.OrdinalIgnoreCase))
            {
                foreach (Relationship relationship in main.Relationships)
                {
                    if (relationship.Type.EndsWith("/relationships/theme", StringComparison.Ordinal) && relationship.ResolvedTarget is { } target)
                    {
                        part = package.GetPart(target);
                        break;
                    }
                }

                if (part is null)
                {
                    PptxReader.ThrowCorrupt(
                        diagnostics,
                        DocumentFormat.Pptx,
                        DiagnosticDescriptors.PartUnreadable.Code,
                        "The theme manager of the package does not lead to a theme part.",
                        new DiagnosticLocation(PartName: main.Name.Value));
                }
            }
            else if (!main.ContentType.Contains("presentationml", StringComparison.OrdinalIgnoreCase)
                && !main.ContentType.Contains("ms-powerpoint", StringComparison.OrdinalIgnoreCase))
            {
                PptxReader.ThrowUnsupported(diagnostics, DocumentFormat.Pptx, "The package is not a theme package or a presentation package.");
            }

            format = FormatOf(main.ContentType);
            if (part is not null)
            {
                var context = new PptxReadContext(scope, conformance: package.Conformance);
                OpcPart found = part;
                Theme theme = ReadTheme(diagnostics, found.Name.Value, () => context.OpenPart(found), context);
                CaptureTargets(theme, package, found, options.Limits, diagnostics);
                return theme;
            }
        }

        data.Position = 0;
        return FromPresentation(data, format, options, diagnostics);
    }

    private static DocumentFormat FormatOf(string mainContentType)
    {
        bool macros = mainContentType.Contains("macroEnabled", StringComparison.OrdinalIgnoreCase);
        if (mainContentType.Contains("template", StringComparison.OrdinalIgnoreCase))
        {
            return macros ? DocumentFormat.Potm : DocumentFormat.Potx;
        }

        if (mainContentType.Contains("slideshow", StringComparison.OrdinalIgnoreCase))
        {
            return macros ? DocumentFormat.Ppsm : DocumentFormat.Ppsx;
        }

        return macros ? DocumentFormat.Pptm : DocumentFormat.Pptx;
    }

    // The theme of the first slide master; the pictures that it uses move to a presentation of their own, which lives as long as the theme needs it.
    private static Theme FromPresentation(MemoryStream data, DocumentFormat format, ThemeLoadOptions options, DiagnosticsReporter diagnostics)
    {
        using var source = Presentation.Load(data, new LoadOptions { Format = format, Limits = options.Limits, Diagnostics = options.Diagnostics });
        if (source.Masters.Count == 0)
        {
            PptxReader.ThrowUnsupported(diagnostics, DocumentFormat.Pptx, "The presentation has no slide master.");
        }

        Theme original = source.Masters[0].Theme;
        Theme theme = original.Clone();
        ThemePartReader.CopyExtensionLayouts(original, theme);
        foreach (ModelNode node in ThemeNodes.Of(theme))
        {
            if (ThemeRelationshipTargets.TryGet(node, out _))
            {
                ThemeRelationshipTargets.AttachTheme(new Presentation(), theme);
                break;
            }
        }

        return theme;
    }

    private static void CaptureTargets(Theme theme, OpcPackage package, OpcPart part, ResourceLimits limits, DiagnosticsReporter diagnostics)
    {
        Presentation? holder = null;
        var images = new Dictionary<PartName, PresentationImage>();
        object load = new();
        foreach (ModelNode node in ThemeNodes.Of(theme))
        {
            var targets = new Dictionary<string, ThemeRelationshipTarget>(StringComparer.Ordinal);
            foreach (string id in ThemeRelationshipReferences.OfNode(node))
            {
                if (part.Relationships.GetById(id) is not { } relationship)
                {
                    continue;
                }

                bool layer = relationship.Type.EndsWith("/hdphoto", StringComparison.Ordinal);
                if (relationship.TargetMode == TargetMode.External)
                {
                    targets[id] = new ThemeRelationshipTarget(null, relationship.Type, relationship.Target, layer);
                }
                else if (relationship.ResolvedTarget is { } name && package.GetPart(name) is { } media)
                {
                    if (!images.TryGetValue(name, out PresentationImage? image))
                    {
                        using Stream input = media.OpenRead();
                        using MemoryStream bytes = Buffer(input, limits, diagnostics);
                        holder ??= new Presentation();
                        image = holder.Images.Add(bytes.ToArray(), new AddImageOptions(ValidateHeader: false));
                        images.Add(name, image);
                    }

                    targets[id] = new ThemeRelationshipTarget(image, null, null, layer);
                }
            }

            if (targets.Count > 0)
            {
                ThemeRelationshipTargets.Set(node, new ThemeTargetSet(targets, load, part.Name.Value));
            }
        }
    }
}
