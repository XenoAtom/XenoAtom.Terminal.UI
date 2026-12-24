// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Terminal.UI.Threading;

namespace XenoAtom.Terminal.UI;

/// <summary>
/// The elements that the visuals of an app depend on, and still would if the elements left the app.
/// </summary>
/// <remarks>
/// Only the thread of the app changes them. Another thread that wants to use an element asks whether the app needs it.
/// </remarks>
internal sealed class OutsideDependencies
{
    private readonly Dictionary<(Visual Reader, TerminalApp.DependencyKind Phase), List<ITrackedElement>> _elements = [];

    // How many times each element is in the lists. A part, such as a node of a tree, is no dispatcher object: it belongs to the one that
    // holds it, which can change at any time.
    private readonly Lock _lock = new();
    private readonly Dictionary<DispatcherObject, int> _objects = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<ITrackedElement, int> _parts = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// Sets the elements that a phase of a visual depends on, in the place of the previous ones.
    /// </summary>
    public void Set(Visual reader, TerminalApp.DependencyKind phase, List<ITrackedElement>? elements)
    {
        List<ITrackedElement>? previous = null;
        if (_elements.Count > 0)
        {
            _elements.Remove((reader, phase), out previous);
        }

        if (elements is not null)
        {
            _elements.Add((reader, phase), elements);
        }
        else if (previous is null)
        {
            return;
        }

        lock (_lock)
        {
            Count(elements, 1);
            Count(previous, -1);
        }
    }

    /// <summary>
    /// Removes everything that a visual depends on.
    /// </summary>
    public void Remove(Visual reader)
    {
        for (var phase = TerminalApp.DependencyKind.DynamicUpdate; phase <= TerminalApp.DependencyKind.GraphicsRender; phase++)
        {
            Set(reader, phase, null);
        }
    }

    /// <summary>
    /// Gets a value indicating whether a visual depends on an object or on a part of it. Any thread can call this method.
    /// </summary>
    public bool Contains(DispatcherObject element)
    {
        lock (_lock)
        {
            if (_objects.ContainsKey(element))
            {
                return true;
            }

            foreach (var part in _parts.Keys)
            {
                if (ReferenceEquals(part.FindNearest<DispatcherObject>(), element))
                {
                    return true;
                }
            }

            return false;
        }
    }

    private void Count(List<ITrackedElement>? elements, int change)
    {
        if (elements is null)
        {
            return;
        }

        foreach (var element in elements)
        {
            if (element is DispatcherObject dispatcherObject)
            {
                Count(_objects, dispatcherObject, change);
            }
            else
            {
                Count(_parts, element, change);
            }
        }
    }

    private static void Count<T>(Dictionary<T, int> counts, T element, int change) where T : notnull
    {
        var count = counts.GetValueOrDefault(element) + change;
        if (count == 0)
        {
            counts.Remove(element);
        }
        else
        {
            counts[element] = count;
        }
    }
}
