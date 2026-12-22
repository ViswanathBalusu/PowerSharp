// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface.Operations.Media;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Objects;

/// <summary>The content of an OLE object: a file, a document, or a link.</summary>
public sealed record OleSourceJson
{
    /// <summary>Gets a file that is embedded; needs <see cref="FileName"/>.</summary>
    public MediaSourceSpecJson? File { get; init; }

    /// <summary>Gets the name of the file.</summary>
    public string? FileName { get; init; }

    /// <summary>Gets an OOXML document that is embedded as such; needs <see cref="ContentType"/>.</summary>
    public MediaSourceSpecJson? Document { get; init; }

    /// <summary>Gets the content type of the document.</summary>
    public string? ContentType { get; init; }

    /// <summary>Gets the address a linked object points to; a web address or a relative path. Needs <see cref="ProgId"/> when the object is new.</summary>
    public string? Link { get; init; }

    /// <summary>Gets the programmatic identifier.</summary>
    public string? ProgId { get; init; }
}

/// <summary><c>addOleObject</c>: embeds a file or document, or links one, in a new object frame (spec 15 section 12.3). Nothing is run.</summary>
public sealed record AddOleObjectOperation() : DeckOperation("addOleObject")
{
    /// <summary>Gets the slide or group the object goes on.</summary>
    public required string Parent { get; init; }

    /// <summary>Gets the frame.</summary>
    public required BoundsJson Bounds { get; init; }

    /// <summary>Gets the content.</summary>
    public required OleSourceJson Source { get; init; }

    /// <summary>Gets whether the object shows as an icon; an embedded object does by default.</summary>
    public bool? DisplayAsIcon { get; init; }

    /// <summary>Gets the caption of the object.</summary>
    public string? Label { get; init; }

    /// <summary>Gets the picture of the icon.</summary>
    public MediaSourceSpecJson? Icon { get; init; }

    /// <summary>Gets the picture of the content, used instead of an icon.</summary>
    public MediaSourceSpecJson? Preview { get; init; }
}

/// <summary><c>replaceOleData</c>: replaces the data of an OLE object; the frame stays (spec 15 section 12.3).</summary>
public sealed record ReplaceOleDataOperation() : DeckOperation("replaceOleData")
{
    /// <summary>Gets the object.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the new content; a link turns the object into a linked one.</summary>
    public required OleSourceJson Source { get; init; }

    /// <summary>Gets what happens to the preview; <c>keep</c> by default.</summary>
    public OlePreviewChoice? Preview { get; init; }

    /// <summary>Gets the picture for <c>preview: image</c>.</summary>
    public MediaSourceSpecJson? Image { get; init; }
}

/// <summary>The preview of replaced data.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(OlePreviewChoiceConverter))]
public enum OlePreviewChoice
{
    /// <summary>The preview stays and is stale.</summary>
    Keep,

    /// <summary>The preview is an icon.</summary>
    Icon,

    /// <summary>The preview is the given picture.</summary>
    Image,
}

/// <summary><c>setOleDisplay</c>: changes how an OLE object shows (spec 15 section 12.3).</summary>
public sealed record SetOleDisplayOperation() : DeckOperation("setOleDisplay")
{
    /// <summary>Gets the object.</summary>
    public required string Target { get; init; }

    /// <summary>Gets whether it shows as an icon.</summary>
    public bool? DisplayAsIcon { get; init; }

    /// <summary>Gets the caption.</summary>
    public string? Label { get; init; }

    /// <summary>Gets the picture of the new form.</summary>
    public MediaSourceSpecJson? Icon { get; init; }
}

internal sealed class OlePreviewChoiceConverter() : System.Text.Json.Serialization.JsonStringEnumConverter<OlePreviewChoice>(System.Text.Json.JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal static class AddOleObjectOperations
{
    internal static void Validate(AddOleObjectOperation operation, ValidationContext context)
    {
        _ = AddShapeOperations.CheckParent(operation.Parent, "/parent", context);
        _ = ObjectOperationSupport.ResolveBounds(operation.Bounds, context, out _);
        OleSources.Validate(operation.Source, "/source", context, needsProgId: true);
        ObjectOperationSupport.CheckImage(operation.Icon, "/icon", context);
        ObjectOperationSupport.CheckImage(operation.Preview, "/preview", context);
    }

    internal static void Apply(AddOleObjectOperation operation, ApplyContext context)
    {
        object parent = context.ResolveReference<object>(operation.Parent);
        ShapeCollection shapes = AddShapeOperations.ParentOf(parent)!;
        Rect2D bounds = ObjectOperationSupport.Bounds(context, operation.Bounds);
        PictureFill? preview = ObjectOperationSupport.Picture(context, operation.Preview ?? operation.Icon);
        OleObjectFrame frame = operation.Source.Link is { } link
            ? shapes.AddOleObject(new Uri(link, UriKind.RelativeOrAbsolute), operation.Source.ProgId!, bounds, false, preview)
            : shapes.AddOleObject(OleSources.Request(operation.Source, context), bounds, preview);
        if (operation.DisplayAsIcon is { } icon)
        {
            frame.SetDisplayAsIcon(icon, preview ?? frame.Preview);
        }

        if (operation.Label is { } label)
        {
            frame.ObjectName = label;
            if (preview is null && frame.DisplayAsIcon && context.Presentation.OleIconRenderer is not null)
            {
                frame.Preview = OleEmbeddingFactory.Icon(context.Presentation, label, frame.ProgId, new Size2D(bounds.Width, bounds.Height));
            }
        }

        if (preview is null && operation.DisplayAsIcon == false)
        {
            OleSources.WarnNoPreview(context);
        }

        context.ReportCreated(ElementRef.Of(frame));
    }
}

internal static class ReplaceOleDataOperations
{
    internal static void Validate(ReplaceOleDataOperation operation, ValidationContext context)
    {
        OleObjectFrame? frame = ObjectOperationSupport.Target<OleObjectFrame>(operation.Target, context, "an OLE object");
        OleSources.Validate(operation.Source, "/source", context, needsProgId: operation.Source.Link is not null && frame?.ProgId is null);
        if (operation.Preview == OlePreviewChoice.Image && operation.Image is null)
        {
            ObjectOperationSupport.Report(context, ObjectOperationSupport.InvalidOleSource, "/image", "preview image needs the image member.", operation.Target, ["image"]);
        }

        ObjectOperationSupport.CheckImage(operation.Image, "/image", context);
    }

    internal static void Apply(ReplaceOleDataOperation operation, ApplyContext context)
    {
        OleObjectFrame frame = context.ResolveTarget<OleObjectFrame>(operation.Target);
        OlePreviewChoice choice = operation.Preview ?? (operation.Image is null ? OlePreviewChoice.Keep : OlePreviewChoice.Image);
        if (operation.Source.Link is { } link)
        {
            frame.ChangeToLink(new Uri(link, UriKind.RelativeOrAbsolute), false);
            frame.ProgId = operation.Source.ProgId ?? frame.ProgId;
            if (choice == OlePreviewChoice.Icon)
            {
                Size2D size = frame.DeclaredTransform?.Extent ?? default;
                frame.SetDisplayAsIcon(true, OleEmbeddingFactory.Icon(context.Presentation, frame.ObjectName ?? frame.Name, frame.ProgId, size));
            }
        }
        else
        {
            frame.ReplaceData(OleSources.Request(operation.Source, context), choice == OlePreviewChoice.Icon ? OlePreviewPolicy.Replace : OlePreviewPolicy.Keep);
        }

        if (choice == OlePreviewChoice.Image)
        {
            frame.Preview = ObjectOperationSupport.Picture(context, operation.Image);
        }
        else if (choice == OlePreviewChoice.Keep && frame.Preview is not null)
        {
            OleSources.WarnNoPreview(context);
        }

        context.ReportChanged(ElementRef.Of(frame));
    }
}

internal static class SetOleDisplayOperations
{
    internal static void Validate(SetOleDisplayOperation operation, ValidationContext context)
    {
        _ = ObjectOperationSupport.Target<OleObjectFrame>(operation.Target, context, "an OLE object");
        ObjectOperationSupport.CheckImage(operation.Icon, "/icon", context);
    }

    internal static void Apply(SetOleDisplayOperation operation, ApplyContext context)
    {
        OleObjectFrame frame = context.ResolveTarget<OleObjectFrame>(operation.Target);
        PictureFill? picture = ObjectOperationSupport.Picture(context, operation.Icon);
        bool shownAsIcon = operation.DisplayAsIcon ?? frame.DisplayAsIcon;
        bool redraws = picture is null && shownAsIcon && context.Presentation.OleIconRenderer is not null && (operation.Label is not null || !frame.DisplayAsIcon);
        bool changesForm = shownAsIcon != frame.DisplayAsIcon;
        if (operation.Label is { } label)
        {
            frame.ObjectName = label;
        }

        if (redraws)
        {
            picture = OleEmbeddingFactory.Icon(context.Presentation, frame.ObjectName ?? frame.Name, frame.ProgId, frame.DeclaredTransform?.Extent ?? default);
        }

        if (picture is not null || changesForm)
        {
            frame.SetDisplayAsIcon(shownAsIcon, picture);
        }

        if (picture is null && (changesForm || operation.Label is not null))
        {
            OleSources.WarnNoPreview(context);
        }

        context.ReportChanged(ElementRef.Of(frame));
    }
}

internal static class OleSources
{
    internal static void WarnNoPreview(ApplyContext context)
    {
        context.ReportWarning(ObjectOperationSupport.NoPreview, string.Empty, PsaCodes.Format(ObjectOperationSupport.NoPreview, null), hint: "Give the picture that shows the object.");
    }

    internal static void Validate(OleSourceJson source, string pointer, ValidationContext context, bool needsProgId)
    {
        int members = (source.File is null ? 0 : 1) + (source.Document is null ? 0 : 1) + (source.Link is null ? 0 : 1);
        if (members != 1)
        {
            Report(context, pointer, "give exactly one of file, document and link", ObjectOperationSupport.Number(members) + " members");
            return;
        }

        if (source.Link is { } link)
        {
            if (!IsAllowedLink(link))
            {
                ObjectOperationSupport.Report(context, ObjectOperationSupport.LinkNotAllowed, pointer + "/link", "Embed the file, or give an http or https address or a relative path.", null, ["http", "https", "a relative path"], link);
            }

            if (needsProgId && string.IsNullOrEmpty(source.ProgId))
            {
                Report(context, pointer + "/progId", "a link needs progId", null);
            }

            return;
        }

        bool isFile = source.File is not null;
        ResolvedSource? resolved = MediaSources.Resolve(context, source.File ?? source.Document, pointer + (isFile ? "/file" : "/document"), SourceUse.File);
        if (isFile && NativeDataName(source) is null)
        {
            Report(context, pointer + "/fileName", "a file needs fileName", source.FileName);
        }
        else if (!isFile && ExtensionOf(source.ContentType) is null)
        {
            Report(context, pointer + "/contentType", "a document needs the content type of an OOXML document", source.ContentType);
        }
        else if (resolved is { Link: null })
        {
            byte[] data = Content(context.Presentation, resolved);
            bool isDocument = OoxmlEmbedding.Detect(data, NativeDataName(source) ?? "document" + ExtensionOf(source.ContentType), source.ContentType) is not null;
            if (data.Length == 0)
            {
                Report(context, pointer, "the data is empty", null);
            }
            else if (!isDocument && !isFile)
            {
                Report(context, pointer + "/document", "the data is no OOXML document of that type", null);
            }
            else if (!isDocument && source.ProgId is not (null or "Package"))
            {
                Report(context, pointer + "/progId", "a file that is no OOXML document is a Package object", source.ProgId);
            }
        }
    }

    private static byte[] Content(Presentation presentation, ResolvedSource source)
    {
        using System.IO.Stream content = presentation.Blobs.Get(source.Blob).OpenRead();
        byte[] bytes = new byte[content.Length];
        content.ReadExactly(bytes);
        return bytes;
    }

    internal static OleEmbeddingRequest Request(OleSourceJson source, ApplyContext context)
    {
        return source.File is { } file
            ? new OleEmbeddingRequest(ObjectOperationSupport.Read(context, file), source.FileName!, source.ProgId)
            : new OleEmbeddingRequest(ObjectOperationSupport.Read(context, source.Document!), "document" + ExtensionOf(source.ContentType), source.ProgId, source.ContentType);
    }

    private static void Report(ValidationContext context, string pointer, string problem, string? found)
    {
        ObjectOperationSupport.Report(context, ObjectOperationSupport.InvalidOleSource, pointer, problem, null, null, found);
    }

    private static string? NativeDataName(OleSourceJson source)
    {
        return source.File is not null && !string.IsNullOrWhiteSpace(source.FileName) ? source.FileName : null;
    }

    private static string? ExtensionOf(string? contentType)
    {
        return contentType switch
        {
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" => ".xlsx",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document" => ".docx",
            "application/vnd.openxmlformats-officedocument.presentationml.presentation" => ".pptx",
            _ => null,
        };
    }

    // A web address or a relative path: no file scheme, drive, root or UNC path.
    private static bool IsAllowedLink(string link)
    {
        if (link.Length == 0 || link.Any(char.IsControl))
        {
            return false;
        }

        if (Uri.TryCreate(link, UriKind.Absolute, out Uri? absolute))
        {
            return absolute.Scheme == Uri.UriSchemeHttp || absolute.Scheme == Uri.UriSchemeHttps;
        }

        return link[0] is not ('/' or '\\') && !link.Contains(':', StringComparison.Ordinal);
    }
}
