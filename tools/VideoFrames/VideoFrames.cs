#!/usr/bin/env dotnet
// VideoFrames: takes the reference frames out of a video that PowerPoint exported (T20.28.01, docs/testing/animation-reference-frames.md).
//
//   dotnet run tools/VideoFrames/VideoFrames.cs -- diff <video>
//   dotnet run tools/VideoFrames/VideoFrames.cs -- sheet <video> <starts.txt> <offsets> <sheet.png>
//
// diff writes a line for each frame: its number, how much it differs from the one before (0 to 255), and the level of its upper left corner (0 to 255),
// which a marker on the slides changes. From them the first frames of the slides are read. sheet writes a picture with a row for each line of starts.txt, which is the number of a frame, and a column for each offset: the frame
// that comes so many frames after the start, 320 by 180 pixels, each the mean of the pixels of the video that it covers. Offsets are separated by commas.
//
// The video is decoded by Media Foundation, so the tool needs Windows. Exit codes: 0 success, 1 the video is too short, 2 usage error.
#:project ../../src/PowerSharp.Imaging/PowerSharp.Imaging.csproj
#:property PublishAot=false
#:property InvariantGlobalization=true
// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Runtime.InteropServices;
using PowerSharp.Imaging;

const int Width = 320;
const int Height = 180;
if (args is not (["diff", _] or ["sheet", _, _, _, _]) || !OperatingSystem.IsWindows())
{
    Console.Error.WriteLine("usage: VideoFrames diff <video> | sheet <video> <starts.txt> <offsets> <sheet.png> (Windows only)");
    return 2;
}

if (args[0] == "diff")
{
    byte[]? before = null;
    int number = 0;
    foreach (byte[] frame in Video.Read(args[1], Width, Height))
    {
        long sum = 0;
        for (int i = 0; before is not null && i < frame.Length; i++)
        {
            sum += Math.Abs(frame[i] - before[i]);
        }

        double difference = (double)sum / frame.Length;
        double corner = Enumerable.Range(0, 100).Average(i => (double)frame[((((i / 10) + 2) * Width) + (i % 10) + 2) * 3]);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{number++}\t{difference:F3}\t{corner:F0}"));
        before = frame;
    }

    return 0;
}

int[] starts = [.. File.ReadLines(args[2]).Select(static line => int.Parse(line, CultureInfo.InvariantCulture))];
int rows = starts.Length;
int[] offsets = [.. args[3].Split(',').Select(static offset => int.Parse(offset, CultureInfo.InvariantCulture))];
ILookup<int, (int Row, int Column)> wanted = starts.SelectMany((start, row) => offsets.Select((offset, column) => (Frame: start + offset, row, column)))
    .ToLookup(static place => place.Frame, static place => (place.row, place.column));
using var sheet = RasterImage.Create(offsets.Length * Width, rows * Height, PixelFormat.Rgb24);
int found = 0;
int index = 0;
foreach (byte[] frame in Video.Read(args[1], Width, Height))
{
    foreach ((int row, int column) in wanted[index++])
    {
        for (int y = 0; y < Height; y++)
        {
            frame.AsSpan(y * Width * 3, Width * 3).CopyTo(sheet.GetRowSpan((row * Height) + y)[(column * Width * 3)..]);
        }

        found++;
    }
}

if (found != rows * offsets.Length)
{
    Console.Error.WriteLine($"The video has {index} frames; {(rows * offsets.Length) - found} of the wanted ones are not among them.");
    return 1;
}

using FileStream stream = File.Create(args[4]);
sheet.Encode(stream, new PngEncoderOptions());
return 0;

// The few methods of Media Foundation that a source reader needs, called through their places in the interfaces.
internal static class Video
{
    private const uint FirstVideoStream = 0xFFFFFFFC;
    private const uint EndOfStream = 2;

    private delegate int GetNative(IntPtr self, uint stream, out IntPtr type);

    private delegate int SetCurrent(IntPtr self, uint stream, IntPtr reserved, IntPtr type);

    private delegate int ReadSample(IntPtr self, uint stream, uint control, out uint actualStream, out uint flags, out long time, out IntPtr sample);

    private delegate int GetUInt64(IntPtr self, in Guid key, out ulong value);

    private delegate int SetUInt32(IntPtr self, in Guid key, uint value);

    private delegate int SetGuid(IntPtr self, in Guid key, in Guid value);

    private delegate int ToBuffer(IntPtr self, out IntPtr buffer);

    private delegate int LockBuffer(IntPtr self, out IntPtr pixels, out uint most, out uint length);

    private delegate int UnlockBuffer(IntPtr self);

    /// <summary>Reads every frame as RGB, each pixel the mean of the pixels that it covers.</summary>
    public static IEnumerable<byte[]> Read(string path, int width, int height)
    {
        Check(MFStartup(0x20070, 0));
        Check(MFCreateAttributes(out IntPtr attributes, 1));

        // MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING, so that the reader converts to RGB.
        Check(Method<SetUInt32>(attributes, 21)(attributes, new Guid("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d"), 1));
        Check(MFCreateSourceReaderFromURL(Path.GetFullPath(path), attributes, out IntPtr reader));
        Check(MFCreateMediaType(out IntPtr type));

        // MF_MT_MAJOR_TYPE is video and MF_MT_SUBTYPE is RGB32.
        SetGuid setGuid = Method<SetGuid>(type, 24);
        Check(setGuid(type, new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), new Guid("73646976-0000-0010-8000-00aa00389b71")));
        Check(setGuid(type, new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"), new Guid("00000016-0000-0010-8000-00aa00389b71")));
        Check(Method<SetCurrent>(reader, 7)(reader, FirstVideoStream, IntPtr.Zero, type));
        Check(Method<GetNative>(reader, 6)(reader, FirstVideoStream, out IntPtr current));

        // MF_MT_FRAME_SIZE.
        Check(Method<GetUInt64>(current, 8)(current, new Guid("1652c33d-d6b2-4012-b834-72030849a37d"), out ulong size));
        int fullWidth = (int)(size >> 32);
        int fullHeight = (int)(size & 0xFFFFFFFF);
        ReadSample read = Method<ReadSample>(reader, 9);
        while (true)
        {
            Check(read(reader, FirstVideoStream, 0, out _, out uint flags, out _, out IntPtr sample));
            if ((flags & EndOfStream) != 0)
            {
                yield break;
            }

            if (sample != IntPtr.Zero)
            {
                byte[] full = Copy(sample, fullWidth * fullHeight * 4);
                _ = Marshal.Release(sample);
                yield return Shrink(full, fullWidth, fullHeight, width, height);
            }
        }
    }

    private static byte[] Copy(IntPtr sample, int length)
    {
        Check(Method<ToBuffer>(sample, 41)(sample, out IntPtr buffer));
        Check(Method<LockBuffer>(buffer, 3)(buffer, out IntPtr pixels, out _, out uint has));
        if (has < length)
        {
            throw new InvalidDataException("The buffer of a frame is too short.");
        }

        byte[] full = new byte[length];
        Marshal.Copy(pixels, full, 0, length);
        Check(Method<UnlockBuffer>(buffer, 4)(buffer));
        _ = Marshal.Release(buffer);
        return full;
    }

    private static byte[] Shrink(byte[] full, int fullWidth, int fullHeight, int width, int height)
    {
        int cellWidth = fullWidth / width;
        int cellHeight = fullHeight / height;
        if (cellWidth == 0 || cellHeight == 0)
        {
            throw new InvalidDataException($"A frame of {fullWidth} by {fullHeight} pixels is smaller than the wanted picture.");
        }

        byte[] frame = new byte[width * height * 3];
        for (int i = 0; i < frame.Length; i++)
        {
            // The pixels of the video are blue, green, red and a byte without a meaning.
            (int y, int x) = Math.DivRem(i / 3, width);
            int sum = 0;
            for (int cell = 0; cell < cellWidth * cellHeight; cell++)
            {
                sum += full[((((y * cellHeight) + (cell / cellWidth)) * fullWidth) + (x * cellWidth) + (cell % cellWidth)) * 4 + 2 - (i % 3)];
            }

            frame[i] = (byte)(sum / (cellWidth * cellHeight));
        }

        return frame;
    }

    private static T Method<T>(IntPtr instance, int index)
        where T : Delegate
    {
        return Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), index * IntPtr.Size));
    }

    private static void Check(int result)
    {
        Marshal.ThrowExceptionForHR(result);
    }

    [DllImport("mfplat")]
    private static extern int MFStartup(uint version, uint flags);

    [DllImport("mfplat")]
    private static extern int MFCreateAttributes(out IntPtr attributes, uint size);

    [DllImport("mfplat")]
    private static extern int MFCreateMediaType(out IntPtr type);

    [DllImport("mfreadwrite", CharSet = CharSet.Unicode)]
    private static extern int MFCreateSourceReaderFromURL(string url, IntPtr attributes, out IntPtr reader);
}