// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;

namespace PowerSharp.Tests.Privacy;

/// <content>The edit of one entry of a package, in its own file because the conformance tests link it.</content>
internal static partial class PiiDeck
{
    public static byte[] EditEntry(byte[] package, string name, Func<string, string> edit)
    {
        var buffer = new MemoryStream();
        buffer.Write(package);
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Update, leaveOpen: true))
        {
            string text;
            using (var reader = new StreamReader(zip.GetEntry(name)!.Open()))
            {
                text = reader.ReadToEnd();
            }

            zip.GetEntry(name)!.Delete();
            using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
            writer.Write(edit(text));
        }

        return buffer.ToArray();
    }
}
