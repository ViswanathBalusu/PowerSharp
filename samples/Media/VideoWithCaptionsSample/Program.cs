// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Adds a video with a poster and captions, saves the deck and reads it back (FR-MED-410). The video bytes are only the start of an MP4 file:
// the sample shows the calls and needs no media file.

using System;
using System.IO;
using System.Linq;
using PowerSharp;
using PowerSharp.Media;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

byte[] mp4 = [0, 0, 0, 16, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'m', (byte)'p', (byte)'4', (byte)'2', 0, 0, 0, 0];
byte[] png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGNgYGD4DwABBAEAX+XDSwAAAABJRU5ErkJggg==");
byte[] captions = "WEBVTT\n\n00:00.000 --> 00:01.000\nHello\n"u8.ToArray();
using var saved = new MemoryStream();

using (var presentation = Presentation.Create())
{
    Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
    var bounds = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(4.5));
    PresentationImage poster = presentation.Images.Add(png);
    VideoFrame video = slide.Shapes.Shapes.AddVideo(mp4, bounds, "video/mp4", poster.Reference);
    _ = video.Captions.AddWebVtt(new MemoryStream(captions), "English", "en");
    presentation.Save(saved, DocumentFormat.Pptx);
}

saved.Position = 0;
using var loaded = Presentation.Load(saved);
VideoFrame read = loaded.Slides[loaded.Slides.Count - 1].Shapes.Shapes.OfType<VideoFrame>().Single();
Console.WriteLine("videos: 1");
Console.WriteLine($"captions: {read.Captions.Count} {read.Captions[0].Label}");
