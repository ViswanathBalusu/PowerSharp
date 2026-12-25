// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Mcp.Tool;

/// <summary>The words of the settings on the command line and in the configuration file.</summary>
internal static class Names
{
    internal static TransportKind? TransportOf(string name)
    {
        return name switch { "stdio" => TransportKind.Stdio, "http" => TransportKind.Http, _ => null };
    }

    internal static string Of(TransportKind transport)
    {
        return transport == TransportKind.Http ? "http" : "stdio";
    }

    internal static ApprovalMode? ApprovalOf(string name)
    {
        return name switch { "ask" => ApprovalMode.Ask, "allow" => ApprovalMode.Allow, "deny" => ApprovalMode.Deny, _ => null };
    }

    internal static string Of(ApprovalMode approval)
    {
        return approval switch { ApprovalMode.Allow => "allow", ApprovalMode.Deny => "deny", _ => "ask" };
    }

    internal static LimitsPreset? PresetOf(string name)
    {
        return name switch { "untrusted" => LimitsPreset.Untrusted, "server" => LimitsPreset.Server, "trusted-desktop" => LimitsPreset.TrustedDesktop, _ => null };
    }

    internal static string Of(LimitsPreset preset)
    {
        return preset switch { LimitsPreset.Server => "server", LimitsPreset.TrustedDesktop => "trusted-desktop", _ => "untrusted" };
    }
}
