#nullable enable

using System;
using Godot;

namespace Beaver3D.UI;

/// <summary>Utilidad compartida de búsqueda de nodos UI por nombre para evitar código duplicado.</summary>
internal static class UiNodeLookup
{
    public static T? FindNode<T>(Node root, string targetName) where T : Node
    {
        foreach (Node child in root.GetChildren())
        {
            if (child is T match && string.Equals(child.Name.ToString(), targetName, StringComparison.Ordinal))
            {
                return match;
            }

            T? nested = FindNode<T>(child, targetName);
            if (nested != null)
            {
                return nested;
            }
        }

        return null;
    }
}
