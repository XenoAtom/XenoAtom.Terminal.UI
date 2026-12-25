// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Terminal.UI;

/// <summary>
/// An element that knows where it comes from, so that a run can tell the elements it depends on from those it has made.
/// </summary>
internal interface ITrackedElement
{
    /// <summary>Gets the tracking scope in which this element was created.</summary>
    CreationScope CreatedIn { get; }

    /// <summary>Gets the element that holds this one, or <see langword="null"/> when there is none.</summary>
    ITrackedElement? Container => null;

    /// <summary>
    /// Gets a value indicating whether this element is where it was put, or not there yet. One that was taken out can keep its values,
    /// such as the content of a tab page that is closed.
    /// </summary>
    bool IsInPlace => Container is not null;

    /// <summary>
    /// Gets the app that shows the control that holds this element, or <see langword="null"/> when there is none.
    /// </summary>
    TerminalApp? ContainerApp => this.FindNearest<Visual>()?.App;

    /// <summary>
    /// Gets a value indicating whether this element is the container of others, or can be without knowing it.
    /// </summary>
    bool HasParts => true;
}

/// <summary>
/// Extensions to look for the container of an <see cref="ITrackedElement"/>.
/// </summary>
internal static class TrackedElementExtensions
{
    /// <summary>
    /// Enumerates an element, then what holds it, up to the outermost container.
    /// </summary>
    public static ContainerChain WithContainers(this ITrackedElement? element) => new(element);

    /// <summary>
    /// Gets the nearest element of a type: the element itself or one that holds it.
    /// </summary>
    public static T? FindNearest<T>(this ITrackedElement? element) where T : class
    {
        foreach (var current in element.WithContainers())
        {
            if (current is T nearest)
            {
                return nearest;
            }
        }

        return null;
    }

    /// <summary>
    /// Gets a value indicating whether an element is another one or is held by it.
    /// </summary>
    public static bool IsInside(this ITrackedElement element, ITrackedElement container)
    {
        foreach (var current in element.WithContainers())
        {
            if (ReferenceEquals(current, container))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// The enumeration of an element and of its containers.
/// </summary>
/// <remarks>
/// Nothing prevents a menu item or a tree node from being added to itself. The enumeration ends then as well, after it may have
/// returned an element more than once: it compares each element with an earlier one, which it replaces at growing intervals.
/// </remarks>
internal struct ContainerChain(ITrackedElement? first)
{
    private ITrackedElement? _next = first;
    private ITrackedElement? _earlier;
    private int _interval;
    private int _steps;

    public ITrackedElement Current { get; private set; } = null!;

    public readonly ContainerChain GetEnumerator() => this;

    public bool MoveNext()
    {
        if (_next is null || ReferenceEquals(_next, _earlier))
        {
            return false;
        }

        Current = _next;
        _next = Current.Container;
        if (++_steps > _interval)
        {
            _earlier = Current;
            _interval = _interval * 2 + 1;
            _steps = 0;
        }

        return true;
    }
}
