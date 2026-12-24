// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;

namespace PowerSharp.Animation;

// The typed view of the behaviors among the child nodes (T20.05.06, FR-ANI-073).
public sealed partial class CommonTimeNode
{
    /// <summary>
    /// Gets the behaviors among the child nodes of the node, with the methods that create them (FR-ANI-073). The view is never
    /// <see langword="null"/>; it is the same object on every call and follows the child nodes. Only a time container accepts
    /// behaviors: the creation methods of the view of a leaf node throw <see cref="System.InvalidOperationException"/>.
    /// </summary>
    public BehaviorList Behaviors
    {
        get
        {
            // Allocated on first use: a view holds only the node, so that the one instance can be handed out for the life of the node.
            Rare rare = GetRare();
            BehaviorList? existing = Volatile.Read(ref rare.Behaviors);
            if (existing is not null)
            {
                return existing;
            }

            var created = new BehaviorList(Node);
            return Interlocked.CompareExchange(ref rare.Behaviors, created, null) ?? created;
        }
    }
}
