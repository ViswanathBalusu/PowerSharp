// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.ReferenceRenderTool;

/// <summary>
/// A picture that PowerPoint exported, written again with its pixels only: an exported file may name the account in its metadata, and that must not reach the store.
/// </summary>
/// <param name="Image">The pixels.</param>
/// <param name="Png">The file without metadata.</param>
/// <param name="ColorProfile">The name of the color profile that the exported file had, or <see langword="null"/> for none and for sRGB.</param>
internal sealed record ExportedPicture(RgbaImage Image, byte[] Png, string? ColorProfile)
{
    /// <summary>Reads an exported file.</summary>
    /// <param name="file">The bytes.</param>
    /// <returns>The picture.</returns>
    /// <exception cref="InvalidDataException">The file is damaged, or has a form that baselines do not have.</exception>
    public static ExportedPicture Read(byte[] file)
    {
        RgbaImage image = TestPng.Read(file);
        return new ExportedPicture(image, TestPng.Write(image), Profile(file));
    }

    /// <summary>Lists the exported files in the order of their pages.</summary>
    /// <param name="folder">The folder.</param>
    /// <returns>The paths, sorted by the number at the end of the name: PowerPoint translates the word before it.</returns>
    /// <exception cref="InvalidDataException">The numbers are not 1, 2, 3 and so on.</exception>
    public static IReadOnlyList<string> Files(string folder)
    {
        (string Path, int Number)[] files = [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(static path => Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase))
            .Select(static path => (path, Number(Path.GetFileNameWithoutExtension(path))))
            .OrderBy(static file => file.Item2)];
        for (int i = 0; i < files.Length; i++)
        {
            if (files[i].Number != i + 1)
            {
                throw new InvalidDataException("The names of the exported files do not number the pages from 1.");
            }
        }

        return [.. files.Select(static file => file.Path)];
    }

    private static int Number(string name)
    {
        int digits = name.Length;
        while (digits > 0 && char.IsAsciiDigit(name[digits - 1]))
        {
            digits--;
        }

        return int.TryParse(name.AsSpan(digits), out int number) ? number : -1;
    }

    // The name of an iCCP chunk is Latin-1 text up to a zero byte. TestPng has checked the lengths of the chunks before.
    private static string? Profile(ReadOnlySpan<byte> file)
    {
        for (int position = 8; position + 12 <= file.Length;)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(file[position..]);
            ReadOnlySpan<byte> type = file.Slice(position + 4, 4);
            if (type.SequenceEqual("IDAT"u8))
            {
                return null;
            }

            if (type.SequenceEqual("iCCP"u8))
            {
                ReadOnlySpan<byte> content = file.Slice(position + 8, length);
                int end = content.IndexOf((byte)0);
                string name = Encoding.Latin1.GetString(end < 0 ? content : content[..end]);
                return name.Contains("sRGB", StringComparison.OrdinalIgnoreCase) ? null : name;
            }

            position += length + 12;
        }

        return null;
    }
}
