// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using PowerSharp.Graphics.Images;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Vision;

namespace PowerSharp.Rendering.Raster.Contracts;

/// <summary>Reads and writes the JSON of the options of raster output; nothing here uses reflection.</summary>
internal static class RasterJson
{
    /// <summary>Reads a contract and makes the options of it.</summary>
    /// <typeparam name="TContract">The contract.</typeparam>
    /// <typeparam name="TOptions">The options.</typeparam>
    /// <param name="json">The text.</param>
    /// <param name="type">The metadata of the contract.</param>
    /// <param name="convert">Makes the options.</param>
    /// <exception cref="JsonException">The text is not JSON of the contract, or a value is not allowed.</exception>
    internal static TOptions Read<TContract, TOptions>(string json, JsonTypeInfo<TContract> type, Func<TContract, TOptions> convert)
        where TContract : class
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            return convert(JsonSerializer.Deserialize(json, type) ?? throw new JsonException("The options are a JSON object, not null."));
        }
        catch (NotSupportedException exception)
        {
            // A page layout without its type.
            throw new JsonException(exception.Message, exception);
        }
        catch (ArgumentException exception)
        {
            throw new JsonException(exception.Message, exception);
        }
    }

    /// <summary>The names of an enumeration in camel case, never its numbers.</summary>
    /// <typeparam name="T">The enumeration.</typeparam>
    internal sealed class Names<T>() : JsonStringEnumConverter<T>(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
        where T : struct, Enum;
}

/// <summary>The source-generated metadata of the contracts of raster output (FR-RAS-400, NFR-AIX-003).</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    GenerationMode = JsonSourceGenerationMode.Metadata,
    RespectRequiredConstructorParameters = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    AllowOutOfOrderMetadataProperties = true,
    AllowDuplicateProperties = false,
    Converters =
    [
        typeof(RasterJson.Names<RasterFormat>), typeof(RasterJson.Names<RasterPixelFormat>), typeof(RasterJson.Names<RasterBackground>),
        typeof(RasterJson.Names<TiffOutputCompression>), typeof(RasterJson.Names<VisionSimulation>), typeof(RasterJson.Names<RasterBackendKind>),
        typeof(RasterJson.Names<ImageInterpolation>), typeof(RasterJson.Names<BlackWhiteConversion>), typeof(RasterJson.Names<DitherKind>),
        typeof(RasterJson.Names<CompressionLevel>), typeof(RasterJson.Names<OutputColorMode>), typeof(RasterJson.Names<CommentsPlacement>),
        typeof(RasterJson.Names<NotesPageSource>), typeof(RasterJson.Names<NotesPlacement>), typeof(RasterJson.Names<HandoutKind>),
        typeof(RasterJson.Names<VisionImageFormat>), typeof(RasterJson.Names<MarkScope>), typeof(RasterJson.Names<HiddenDataTableMode>),
    ])]
[JsonSerializable(typeof(RasterOptionsContract))]
[JsonSerializable(typeof(TiffOptionsContract))]
[JsonSerializable(typeof(RenderOptionsContract))]
[JsonSerializable(typeof(VisionOptionsContract))]
[JsonSerializable(typeof(RasterImageInfo))]
internal sealed partial class RasterJsonContext : JsonSerializerContext;
