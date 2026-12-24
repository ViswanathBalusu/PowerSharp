// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Agents.A2A;

/// <summary>The operations of A2A that the Agent Card does not offer (FR-AGT-252). They have an error of their own each, so that a client knows that the agent never has them.</summary>
internal static class UnsupportedOperations
{
    /// <summary>Makes the error of the four operations on push notifications.</summary>
    internal static A2AException PushNotifications()
    {
        return A2AError.PushNotificationNotSupported.Because();
    }

    /// <summary>Makes the error of the extended Agent Card.</summary>
    internal static A2AException ExtendedCard()
    {
        return A2AError.UnsupportedOperation.Because("This agent has no extended Agent Card.");
    }
}
