// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text;

namespace PowerSharp.Export.Web.Html5;

/// <summary>The player: one script of the parts in <c>Assets/player</c>, without what only people read (FR-WEB-178, D-078). It is the same for every deck.</summary>
internal static class PlayerScript
{
    /// <summary>The version of the player. A change of the script needs a new one.</summary>
    public const string Version = "1.0.0";

    /// <summary>The path of the script beside a page.</summary>
    public const string FileName = "assets/powersharp-player-" + Version + ".js";

    /// <summary>The parts in the order in which they are joined. They share one scope, and the last one starts the show.</summary>
    internal static readonly string[] s_parts = ["motion.js", "transitions.js", "animations.js", "media.js", "steps.js", "a11y.js", "viewport.js", "presenter.js", "controls.js", "player.js"];

    private static readonly Lazy<string> s_text = new(static () =>
        "/*! PowerSharp player " + Version + ", MIT license */\n(()=>{\"use strict\";\n" + ScriptMinifier.Minify(string.Concat(s_parts.Select(HtmlAssets.Read))) + "})();\n");

    /// <summary>Gets the script.</summary>
    public static string Text => s_text.Value;

    /// <summary>Gets the script as a file.</summary>
    public static byte[] Utf8 => Encoding.UTF8.GetBytes(Text);
}
