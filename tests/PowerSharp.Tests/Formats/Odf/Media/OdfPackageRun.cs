// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Flat;
using PowerSharp.Formats.Odf.Media;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Shapes;

namespace PowerSharp.Tests.Formats.Odf.Media;

/// <summary>Reads pages whose images, media, objects and fonts are files of a package that the test writes with the framework's own ZIP writer.</summary>
internal sealed class OdfPackageRun : IDisposable
{
    public const string PresentationType = "application/vnd.oasis.opendocument.presentation";

    private readonly OdfPackage _package;
    private readonly MemoryStream _archive;

    private OdfPackageRun(byte[] archive)
    {
        Read = new OdfReadRun();
        _archive = new MemoryStream(archive);
        _package = OdfPackage.Open(_archive, Read.Scope);
        Content = new OdfDocumentContent(_package, OdfResourceRegistry.Create(_package, Read.Presentation.Blobs), Read.Presentation.Blobs, Read.Scope);
        Images = OdfImageReader.Attach(Read.Document, Content);
    }

    public OdfReadRun Read { get; }

    public OdfDocumentContent Content { get; }

    public OdfImageReader Images { get; }

    /// <summary>Opens a package with files; a name that ends with a slash is a folder whose text is its media type.</summary>
    public static OdfPackageRun Open(params (string Name, byte[] Content, string MediaType)[] files)
    {
        return new OdfPackageRun(Write(files));
    }

    /// <summary>Opens a whole file and reads its fonts, masters and pages.</summary>
    public static OdfPackageRun Load(byte[] archive)
    {
        var run = new OdfPackageRun(archive);
        run.Read.ReadStylesPart(run.Bytes(run._package.Styles!));
        run.Read.ReadContentPart(run.Bytes(run._package.Content));
        return run;
    }

    public static byte[] Write(params (string Name, byte[] Content, string MediaType)[] files)
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "mimetype", Encoding.ASCII.GetBytes(PresentationType), CompressionLevel.NoCompression);
            var manifest = new StringBuilder("<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\" manifest:version=\"1.3\"><manifest:file-entry manifest:full-path=\"/\" manifest:media-type=\"" + PresentationType + "\"/>");
            foreach ((string name, byte[] content, string mediaType) in files)
            {
                _ = manifest.Append("<manifest:file-entry manifest:full-path=\"" + name + "\" manifest:media-type=\"" + mediaType + "\"/>");
                if (!name.EndsWith('/'))
                {
                    Add(zip, name, content, CompressionLevel.Optimal);
                }
            }

            if (!files.Any(static file => file.Name == "content.xml"))
            {
                _ = manifest.Append("<manifest:file-entry manifest:full-path=\"content.xml\" manifest:media-type=\"text/xml\"/>");
                Add(zip, "content.xml", "<x/>"u8.ToArray(), CompressionLevel.Optimal);
            }

            Add(zip, "META-INF/manifest.xml", Encoding.UTF8.GetBytes(manifest + "</manifest:manifest>"), CompressionLevel.Optimal);
        }

        return output.ToArray();
    }

    public Shape Shape(string shape, string automatic = "")
    {
        return Read.ReadShapes(shape, automatic).Shapes.Shapes[0];
    }

    public byte[] Blob(BlobId id)
    {
        using Stream stream = Read.Presentation.Blobs.Get(id).OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    public static string Frame(string content, string attributes = "")
    {
        return "<draw:frame svg:x=\"1cm\" svg:y=\"2cm\" svg:width=\"4cm\" svg:height=\"3cm\" " + attributes + ">" + content + "</draw:frame>";
    }

    /// <summary>The start of an MP4 file: a file type box with a brand, then an empty media data box.</summary>
    public static byte[] Mp4(string brand = "isom")
    {
        byte[] data = new byte[28];
        BinaryPrimitives.WriteInt32BigEndian(data, 20);
        Encoding.ASCII.GetBytes("ftyp" + brand).CopyTo(data, 4);
        Encoding.ASCII.GetBytes(brand).CopyTo(data, 16);
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(20), 8);
        "mdat"u8.CopyTo(data.AsSpan(24));
        return data;
    }

    /// <summary>One silent MPEG-1 layer III frame of 128 kbit/s at 44.1 kHz.</summary>
    public static byte[] Mp3()
    {
        byte[] data = new byte[417];
        data[0] = 0xFF;
        data[1] = 0xFB;
        data[2] = 0x90;
        return data;
    }

    /// <summary>A flat document read with its inline files.</summary>
    public static OdfDocumentContent Attach(OdfReadRun run, FlatOdfDocument document)
    {
        var content = new OdfDocumentContent(document, run.Presentation.Blobs, run.Scope);
        _ = OdfImageReader.Attach(run.Document, content);
        return content;
    }

    public void Dispose()
    {
        _package.Dispose();
        _archive.Dispose();
        Read.Dispose();
    }

    private static void Add(ZipArchive zip, string name, byte[] content, CompressionLevel level)
    {
        using Stream entry = zip.CreateEntry(name, level).Open();
        entry.Write(content);
    }

    private byte[] Bytes(OdfPart part)
    {
        using Stream stream = _package.OpenPart(part);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
