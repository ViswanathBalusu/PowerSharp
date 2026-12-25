// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Media.Probing;

namespace PowerSharp.Conformance.Corpora;

/// <summary>The corpus of the media half of chapter 15 (T15.21.01, TR-MED-001, TR-MED-002, TR-MED-008) and the decks that hold what no file of the store does.</summary>
internal static class MediaDecks
{
    private const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
    private const string MediaType = "http://schemas.microsoft.com/office/2007/relationships/media";
    private const string Poster = "<a:blip r:embed=\"" + FixtureDeck.Picture + "\"/><a:stretch><a:fillRect/></a:stretch>";
    private const string Silence = "This file has no sound.";

    /// <summary>The containers of spec 15 section 6.1. Each is built field by field from its public layout and holds headers and silence, so no license of others applies.</summary>
    private static readonly (string Name, string Extension, string ContentType, Func<byte[]> Content)[] s_containers =
    [
        ("iso-base-media", "mp4", "video/mp4", static () => [.. ProbeFiles.FileType(), .. ProbeFiles.Movie()]),
        ("quicktime", "mov", "video/quicktime", static () => [.. ProbeFiles.Box("ftyp", ProbeFiles.Ascii("qt  "), ProbeFiles.B32(512), ProbeFiles.Ascii("qt  ")), .. ProbeFiles.Movie()]),
        ("wave", "wav", "audio/wav", Wave),
        ("avi", "avi", "video/avi", static () => ProbeFiles.Riff("AVI ", ProbeFiles.Chunk("LIST", ProbeFiles.Ascii("hdrl"), ProbeFiles.Chunk("avih", ProbeFiles.U32(40000), new byte[52])))),
        ("asf", "wmv", "video/x-ms-wmv", static () => ProbeFiles.AsfObject(new Guid("75B22630-668E-11CF-A6D9-00AA0062CE6C"), ProbeFiles.U32(0), [1, 2])),
        ("mpeg-audio", "mp3", "audio/mpeg", static () => ProbeFiles.Join(ProbeFiles.Mp3Frame(), ProbeFiles.Mp3Frame())),
        ("mpeg-program-stream", "mpg", "video/mpeg", static () => [0, 0, 1, 0xBA, 0x44, 0, 4, 0, 4, 1, 0, 0, 3, 0xF8, 0, 0, 1, 0xB9]),
        ("ogg", "ogg", "audio/ogg", static () => [.. ProbeFiles.Ascii("OggS"), 0, 2, .. new byte[20], 1, 30, 1, .. ProbeFiles.Ascii("vorbis"), .. new byte[23]]),
        ("flac", "flac", "audio/flac", static () => [.. ProbeFiles.Ascii("fLaC"), 0x80, 0, 0, 34, .. new byte[34]]),
        ("aiff", "aiff", "audio/aiff", static () => [.. ProbeFiles.Ascii("FORM"), .. ProbeFiles.B32(30), .. ProbeFiles.Ascii("AIFFCOMM"), .. ProbeFiles.B32(18), .. new byte[18]]),
        ("midi", "mid", "audio/midi", static () => [.. ProbeFiles.Ascii("MThd"), .. ProbeFiles.B32(6), 0, 0, 0, 1, 0, 96, .. ProbeFiles.Ascii("MTrk"), .. ProbeFiles.B32(4), 0, 0xFF, 0x2F, 0]),
    ];

    /// <summary>Gets the corpus.</summary>
    public static FeatureCorpus Corpus { get; } = new FeatureCorpus
    {
        Area = "media",
        Generator = "tests/PowerSharp.Conformance/Corpora/MediaDecks.cs",
        Cases =
        [
            "media:embedded", "media:linked", "a:audioCd", "a:wavAudioFile@r:embed", "a:quickTimeFile", "a:videoFile", "a:audioFile", "p14:trim@st", "p14:trim@end", "p14:fade@in", "p14:fade@out", "p14:bmkLst/p14:bmk", "p173:tracksInfo", "p173:track@lang",
            "am3d:model3d@r:embed", "am3d:ambientLight", "am3d:ptLight", "am3d:spotLight", "am3d:dirLight", "am3d:unkLight", "am3d:perspective", "am3d:orthographic", "am3d:scale", "am3d:rot", "am3d:raster", "camera-feed:placeholder", "recording:narration",
            "recording:laser", "recording:events", .. s_containers.Select(static container => "container:" + container.Name), "container:glb",
        ],
        Scan = Scan,
        ScanPackage = ScanPackage,
    }
        .With("media-camera-feed", CameraFeed)
        .With("media-containers", Containers)
        .With("media-forms", Forms)
        .With("media-models", Models)
        .With("media-recording", Recording);

    private static void Scan(string part, XElement root, HashSet<string> tokens)
    {
        if (tokens.Contains("p14:media@r:embed"))
        {
            tokens.Add("media:embedded");
        }

        if (tokens.Contains("p14:media@r:link"))
        {
            tokens.Add("media:linked");
        }

        if (tokens.Contains("p232:type/p232:cameo") || tokens.Contains("p:ph@type=cameo"))
        {
            tokens.Add("camera-feed:placeholder");
        }

        if (tokens.Contains("p15:isNarration@val=1"))
        {
            tokens.Add("recording:narration");
        }

        if (tokens.Contains("p14:laserTraceLst"))
        {
            tokens.Add("recording:laser");
        }

        if (tokens.Contains("p14:showEvtLst"))
        {
            tokens.Add("recording:events");
        }
    }

    private static void ScanPackage(byte[] package, HashSet<string> tokens)
    {
        foreach ((string _, byte[] data) in PackageParts.Under(package, "ppt/media/"))
        {
            if (Container(data) is { } container)
            {
                tokens.Add("container:" + container);
            }
        }
    }

    // The signatures of spec 15 sections 6.1 and 6.12, read without the library.
    private static string? Container(byte[] data)
    {
        static bool At(byte[] data, int offset, string text)
        {
            return data.AsSpan().Length >= offset + text.Length && data.AsSpan(offset, text.Length).SequenceEqual(Encoding.Latin1.GetBytes(text));
        }

        return data switch
        {
            _ when At(data, 4, "ftypqt  ") => "quicktime",
            _ when At(data, 4, "ftyp") => "iso-base-media",
            _ when At(data, 0, "RIFF") && At(data, 8, "WAVE") => "wave",
            _ when At(data, 0, "RIFF") && At(data, 8, "AVI ") => "avi",
            _ when At(data, 0, "\u0030\u0026\u00B2\u0075\u008E\u0066\u00CF\u0011") => "asf",
            _ when At(data, 0, "ID3") || (data.Length > 1 && data[0] == 0xFF && (data[1] & 0xE6) == 0xE2) => "mpeg-audio",
            _ when At(data, 0, "\0\0\u0001\u00BA") => "mpeg-program-stream",
            _ when At(data, 0, "OggS") => "ogg",
            _ when At(data, 0, "fLaC") => "flac",
            _ when At(data, 0, "FORM") && (At(data, 8, "AIFF") || At(data, 8, "AIFC")) => "aiff",
            _ when At(data, 0, "MThd") => "midi",
            _ when At(data, 0, "glTF") => "glb",
            _ => null,
        };
    }

    private static byte[] Wave()
    {
        return ProbeFiles.Riff("WAVE", ProbeFiles.Chunk("fmt ", ProbeFiles.WaveFormat(1, 2, 44100, 176400)), ProbeFiles.Chunk("data", new byte[1764]));
    }

    // One picture frame with the media elements of its non-visual properties.
    private static string Frame(int id, string media)
    {
        return PictureDecks.Picture(id, Poster, "<p:cNvPicPr><a:picLocks noChangeAspect=\"1\"/></p:cNvPicPr>", application: "<p:nvPr>" + media + "</p:nvPr>")
            .Replace("name=\"Picture " + FixtureDeck.Text(id) + "\"/>", "name=\"Media " + FixtureDeck.Text(id) + "\"><a:hlinkClick r:id=\"\" action=\"ppaction://media\"/></p:cNvPr>", StringComparison.Ordinal);
    }

    private static string Office(string attributes, string content = "")
    {
        return "<p:extLst><p:ext uri=\"{DAA4B4D4-6D71-4841-9C94-3DE7FCFB9230}\"><p14:media xmlns:p14=\"" + P14 + "\" " + attributes + ">" + content + "</p14:media></p:ext></p:extLst>";
    }

    private static byte[] Containers()
    {
        var deck = new FixtureDeck();
        OpcPart slide = deck.Slide(string.Concat(s_containers.Select(static (container, i) => Frame(
            2 + i,
            "<a:" + Element(container.ContentType) + " r:link=\"rIdLegacy" + FixtureDeck.Text(i) + "\"/>" + Office("r:embed=\"rIdMedia" + FixtureDeck.Text(i) + "\"")))));
        for (int i = 0; i < s_containers.Length; i++)
        {
            (string _, string extension, string contentType, Func<byte[]> content) = s_containers[i];
            string name = "/ppt/media/media" + FixtureDeck.Text(i + 1) + "." + extension;
            deck.Attach(slide, "rIdMedia" + FixtureDeck.Text(i), MediaType, name, contentType, content());
            slide.AddRelationship(FixtureDeck.OfficeRelationship + (Element(contentType) == "videoFile" ? "video" : "audio"), "../media/media" + FixtureDeck.Text(i + 1) + "." + extension, id: "rIdLegacy" + FixtureDeck.Text(i));
        }

        return deck.Build();
    }

    private static string Element(string contentType)
    {
        return contentType.StartsWith("video/", StringComparison.Ordinal) ? "videoFile" : "audioFile";
    }

    // Every element that names media, and an embedded film with all that p14:media can say.
    private static byte[] Forms()
    {
        const string Tracks = "<p14:extLst><p:ext uri=\"{3AFAAA56-56D3-431D-BCD4-E75A35582382}\"><p173:tracksInfo xmlns:p173=\"http://schemas.microsoft.com/office/powerpoint/2017/3/main\" displayLoc=\"media\"><p173:trackLst>"
            + "<p173:track id=\"{00000000-0000-4000-8000-000000000001}\" label=\"English\" lang=\"en-US\" r:embed=\"rIdTrack\"/></p173:trackLst></p173:tracksInfo></p:ext></p14:extLst>";
        string shapes = Frame(2, "<a:videoFile r:link=\"rIdFilm\"/>" + Office("r:embed=\"rIdFilmData\"", "<p14:trim st=\"500\" end=\"750.5\"/><p14:fade in=\"250\" out=\"1000\"/><p14:bmkLst><p14:bmk name=\"Start\" time=\"600\"/><p14:bmk name=\"End\" time=\"2000\"/></p14:bmkLst>" + Tracks))
            + Frame(3, "<a:videoFile r:link=\"rIdOutside\" contentType=\"video/mp4\"/>" + Office("r:link=\"rIdOutsideData\""))
            + Frame(4, "<a:audioCd><a:st track=\"2\" time=\"5\"/><a:end track=\"4\"/></a:audioCd>")
            + Frame(5, "<a:wavAudioFile r:embed=\"rIdWave\" name=\"silence.wav\"/>")
            + Frame(6, "<a:quickTimeFile r:link=\"rIdOutside\"/>")
            + Frame(7, "<a:audioFile r:link=\"rIdOutsideSound\"/>");
        var deck = new FixtureDeck();
        OpcPart slide = deck.Slide(shapes);
        deck.Attach(slide, "rIdFilmData", MediaType, "/ppt/media/media1.mp4", "video/mp4", [.. ProbeFiles.FileType(), .. ProbeFiles.Movie()]);
        slide.AddRelationship(FixtureDeck.OfficeRelationship + "video", "../media/media1.mp4", id: "rIdFilm");
        deck.Attach(slide, "rIdTrack", "http://schemas.microsoft.com/office/2017/04/relationships/track", "/ppt/media/track1.vtt", "text/vtt", Encoding.UTF8.GetBytes("WEBVTT\n\n00:00.000 --> 00:02.000\n" + Silence + "\n"));
        deck.Attach(slide, "rIdWave", FixtureDeck.OfficeRelationship + "audio", "/ppt/media/audio1.wav", "audio/wav", Wave());
        slide.AddRelationship(FixtureDeck.OfficeRelationship + "video", "https://example.com/film.mp4", OpcTargetMode.External, "rIdOutside");
        slide.AddRelationship(MediaType, "https://example.com/film.mp4", OpcTargetMode.External, "rIdOutsideData");
        slide.AddRelationship(FixtureDeck.OfficeRelationship + "audio", "file:///C:/Sounds/bell.mp3", OpcTargetMode.External, "rIdOutsideSound");
        return deck.Build();
    }

    // The marker of [MS-PPTX] section 2.22 for a camera feed in a placeholder; no camera feed outside one is published.
    private static byte[] CameraFeed()
    {
        const string Marker = "<p:nvPr><p:ph type=\"body\" idx=\"10\"><p:extLst><p:ext uri=\"{00000000-0000-0000-0000-000000000232}\"><p232:phTypeExt xmlns:p232=\"http://schemas.microsoft.com/office/powerpoint/2023/02/main\"><p232:type><p232:cameo/></p232:type></p232:phTypeExt></p:ext></p:extLst></p:ph></p:nvPr>";
        var deck = new FixtureDeck();
        deck.Slide(PictureDecks.Picture(2, Poster, application: Marker));
        return deck.Build();
    }

    // Narration, the trace of the laser pointer and the events of a recorded slide show.
    private static byte[] Recording()
    {
        const string Events = "<p:extLst><p:ext uri=\"{3A86A75C-4F4B-4683-9AE1-C65F6400EC91}\"><p14:laserTraceLst xmlns:p14=\"" + P14 + "\"><p14:tracePtLst><p14:tracePt t=\"100\" x=\"10\" y=\"20\"/><p14:tracePt t=\"140\" x=\"30\" y=\"40\"/></p14:tracePtLst></p14:laserTraceLst></p:ext>"
            + "<p:ext uri=\"{E180D4A7-C9FB-4DFB-919C-405C955672EB}\"><p14:showEvtLst xmlns:p14=\"" + P14 + "\"><p14:playEvt time=\"0\" objId=\"2\"/><p14:pauseEvt time=\"400\" objId=\"2\"/><p14:resumeEvt time=\"500\" objId=\"2\"/><p14:stopEvt time=\"900\" objId=\"2\"/></p14:showEvtLst></p:ext></p:extLst>";
        const string Narration = "<p:extLst><p:ext uri=\"{42D2F446-02D8-4167-A562-619A0277C38B}\"><p15:isNarration xmlns:p15=\"http://schemas.microsoft.com/office/powerpoint/2012/main\" val=\"1\"/></p:ext></p:extLst>";
        string media = Office("r:embed=\"rIdSoundData\"").Replace("</p:extLst>", Narration["<p:extLst>".Length..], StringComparison.Ordinal);
        var deck = new FixtureDeck();
        OpcPart slide = deck.Slide(Frame(2, "<a:audioFile r:link=\"rIdSound\"/>" + media), timing: Events);
        deck.Attach(slide, "rIdSoundData", MediaType, "/ppt/media/media1.wav", "audio/wav", Wave());
        slide.AddRelationship(FixtureDeck.OfficeRelationship + "audio", "../media/media1.wav", id: "rIdSound");
        return deck.Build();
    }

    // A model without a mesh is a valid binary glTF file; the view and the lights are those of [MS-ODRAWXML] section 5.29.
    private static byte[] Models()
    {
        const string Am3d = "http://schemas.microsoft.com/office/drawing/2017/model3d";
        const string Color = "<am3d:clr><a:srgbClr val=\"FF8000\"/></am3d:clr>";
        const string Lights = "<am3d:ambientLight>" + Color + "<am3d:illuminance n=\"500000\" d=\"1000000\"/></am3d:ambientLight>"
            + "<am3d:ptLight rad=\"3\">" + Color + "<am3d:intensity n=\"9765625\" d=\"1000000\"/><am3d:pos x=\"21\" y=\"22\" z=\"23\"/></am3d:ptLight>"
            + "<am3d:spotLight enabled=\"0\" rad=\"4\" spotAng=\"1200000\">" + Color + "<am3d:intensity n=\"2\" d=\"1\"/><am3d:pos x=\"31\" y=\"32\" z=\"33\"/><am3d:lookAt x=\"34\" y=\"35\" z=\"36\"/></am3d:spotLight>"
            + "<am3d:dirLight angularRad=\"5\">" + Color + "<am3d:illuminance n=\"2\" d=\"1\"/><am3d:pos x=\"41\" y=\"42\" z=\"43\"/><am3d:lookAt x=\"44\" y=\"45\" z=\"46\"/></am3d:dirLight><am3d:unkLight/>";
        string[] cameras = ["<am3d:perspective fov=\"2700000\"/>", "<am3d:orthographic><am3d:sz n=\"3000000\" d=\"1000000\"/></am3d:orthographic>"];
        string shapes = string.Concat(cameras.Select((camera, i) =>
        {
            string id = FixtureDeck.Text(2 + i);
            string transform = FixtureDeck.Transform(2 + i);
            string model = "<am3d:model3d r:embed=\"rIdModel\"><am3d:spPr>" + transform + "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></am3d:spPr><am3d:camera><am3d:pos x=\"0\" y=\"0\" z=\"81469202\"/><am3d:up dx=\"0\" dy=\"36000000\" dz=\"0\"/><am3d:lookAt x=\"0\" y=\"0\" z=\"0\"/>"
                + camera + "</am3d:camera><am3d:trans><am3d:meterPerModelUnit n=\"250000\" d=\"1000000\"/><am3d:preTrans dx=\"11\" dy=\"-12\" dz=\"13\"/><am3d:scale><am3d:sx n=\"1500000\" d=\"1000000\"/><am3d:sy n=\"1000000\" d=\"1000000\"/><am3d:sz n=\"1000000\" d=\"1000000\"/></am3d:scale>"
                + "<am3d:rot ax=\"1800000\" ay=\"2400000\" az=\"-600000\"/><am3d:postTrans dx=\"0\" dy=\"0\" dz=\"0\"/></am3d:trans><am3d:raster rName=\"Office3DRenderer\" rVer=\"16.0.8326\"><am3d:blip r:embed=\"" + FixtureDeck.Picture + "\"/></am3d:raster><am3d:objViewport viewportSz=\"900000\"/>"
                + Lights + "</am3d:model3d>";
            return "<mc:AlternateContent xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"><mc:Choice xmlns:am3d=\"" + Am3d + "\" Requires=\"am3d\"><p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"" + id + "\" name=\"Model " + id + "\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>" + transform.Replace("a:xfrm", "p:xfrm", StringComparison.Ordinal)
                + "<a:graphic><a:graphicData uri=\"" + Am3d + "\">" + model + "</a:graphicData></a:graphic></p:graphicFrame></mc:Choice><mc:Fallback>" + PictureDecks.Picture(2 + i, Poster).Replace("Picture " + id, "Model " + id, StringComparison.Ordinal) + "</mc:Fallback></mc:AlternateContent>";
        }));
        const string Json = "{\"asset\":{\"version\":\"2.0\"}} ";
        byte[] glb = ProbeFiles.Join(ProbeFiles.Ascii("glTF"), ProbeFiles.U32(2), ProbeFiles.U32(20 + Json.Length), ProbeFiles.U32(Json.Length), ProbeFiles.Ascii("JSON"), ProbeFiles.Ascii(Json));
        var deck = new FixtureDeck();
        OpcPart slide = deck.Slide(shapes);
        deck.Attach(slide, "rIdModel", "http://schemas.microsoft.com/office/2017/06/relationships/model3d", "/ppt/media/model3d1.glb", "model/gltf.binary", glb);
        return deck.Build();
    }
}
