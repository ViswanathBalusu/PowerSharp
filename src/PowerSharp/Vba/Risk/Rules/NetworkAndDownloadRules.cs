// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Vba.Risk.Rules;

/// <summary>
/// The network and download rules VBAR012 to VBAR017 (FR-VBA-163): HTTP clients, downloads and sockets. <c>docs/vba/macro-rules.md</c>
/// documents them.
/// </summary>
internal static class NetworkAndDownloadRules
{
    /// <summary>The libraries whose declared functions VBAR017 reports: the spec's urlmon, wininet and ws2_32, and their siblings winhttp and wsock32.</summary>
    internal static readonly string[] NetworkLibraries = ["urlmon", "wininet", "ws2_32", "winhttp", "wsock32"];

    /// <summary>Appends the rules to <paramref name="rules"/>.</summary>
    /// <param name="rules">The list that receives the rules.</param>
    internal static void AddTo(List<MacroRule> rules)
    {
        rules.Add(new MacroRule(
            "VBAR012",
            MacroCategory.NetworkAndDownload,
            MacroSeverity.High,
            "HTTP client object",
            "An XMLHTTP, ServerXMLHTTP or WinHttpRequest object sends requests to servers and reads what they return.",
            [MacroPattern.ProgId("MSXML2.XMLHTTP*", "MSXML2.ServerXMLHTTP*", "Microsoft.XMLHTTP", "WinHttp.WinHttpRequest*")]));

        rules.Add(new MacroRule(
            "VBAR013",
            MacroCategory.NetworkAndDownload,
            MacroSeverity.Medium,
            "Internet Explorer automation",
            "An InternetExplorer.Application object opens web pages and can run script in them.",
            [MacroPattern.ProgId("InternetExplorer.Application*", "InternetExplorerMedium.Application*")]));

        rules.Add(new MacroRule(
            "VBAR014",
            MacroCategory.NetworkAndDownload,
            MacroSeverity.High,
            "URLDownloadToFile",
            "URLDownloadToFile saves the content of a URL to a file; a declaration of it and a call of it both match.",
            [
                MacroPattern.Identifier("URLDownloadToFile"),
                MacroPattern.Identifier("URLDownloadToFileA"),
                MacroPattern.Identifier("URLDownloadToFileW"),
            ]));

        rules.Add(new MacroRule(
            "VBAR015",
            MacroCategory.NetworkAndDownload,
            MacroSeverity.Medium,
            "ADODB.Stream object",
            "An ADODB.Stream object turns downloaded bytes into a file; it is the usual second half of a download.",
            [MacroPattern.ProgId("ADODB.Stream")]));

        rules.Add(new MacroRule(
            "VBAR016",
            MacroCategory.NetworkAndDownload,
            MacroSeverity.Medium,
            "Socket access",
            "A Winsock control or a call of WSAStartup opens raw network connections.",
            [MacroPattern.ProgId("MSWinsock.Winsock*", "Winsock.Winsock*"), MacroPattern.Identifier("WSAStartup")]));

        rules.Add(new MacroRule(
            "VBAR017",
            MacroCategory.NetworkAndDownload,
            MacroSeverity.High,
            "Network API declaration",
            "A Declare of a function in urlmon, wininet, winhttp, wsock32 or ws2_32 gives the macro direct access to downloads and sockets.",
            [MacroPattern.Declare(NetworkLibraries)]));
    }
}
