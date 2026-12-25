// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Terminal.UI.Threading;

namespace XenoAtom.Terminal.UI;

/// <summary>
/// Decides which visuals, and items of visuals, belong to a running app, so that no other thread changes what the app shows.
/// </summary>
/// <remarks>
/// Such an object belongs to the app while it is in the tree of the app, while a visual depends on it or on a part of it, and while the
/// run that has read or removed it goes on. The app does nothing when this ends. Another thread that uses the object asks for it: see
/// <see cref="TryRelease"/>. Only the thread of the app calls the other methods.
/// <para>
/// The answer and all that it depends on share a lock. No other app is asked for an object under this lock: it could be waiting for it.
/// </para>
/// </remarks>
internal sealed class AppOwnership(TerminalApp app)
{
    private readonly Lock _lock = new();

    // The binding manager of the thread that the app runs on.
    private BindingManager? _bindingManager;

    // What each phase of a reader depends on, and still would if it left the app. A reader is a visual or a part of one.
    private readonly Dictionary<object, List<ITrackedElement>?[]> _dependencies = [];

    // How many times each element is in the lists. A part, such as a node of a tree, is no dispatcher object: it belongs to the one that
    // holds it, which can change at any time.
    private readonly Dictionary<DispatcherObject, int> _objects = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<ITrackedElement, int> _parts = new(ReferenceEqualityComparer.Instance);

    // The objects that hold the parts, as long as these are the same and none of them moves.
    private readonly HashSet<DispatcherObject> _partOwners = new(ReferenceEqualityComparer.Instance);
    private int? _partOwnersVersion;

    /// <summary>
    /// Prepares a run of the app on the current thread. Until then the app owns nothing: it may only draw a visual.
    /// </summary>
    public void Start() => _bindingManager = BindingManager.Current;

    /// <summary>
    /// Puts a visual in the tree of the app.
    /// </summary>
    /// <exception cref="InvalidOperationException">The visual belongs to a running app on another thread.</exception>
    public void Attach(Visual visual)
    {
        visual.ReleaseFromPreviousApp();
        lock (_lock)
        {
            Acquire(visual);
            visual.App = app;
        }
    }

    /// <summary>
    /// Takes a visual out of the tree of the app.
    /// </summary>
    public void Detach(Visual visual)
    {
        lock (_lock)
        {
            visual.LastRun = BindingManager.Current.CurrentRun;
            visual.App = null;
        }
    }

    /// <summary>
    /// Keeps an object that the run in progress has read, until the dependencies of the run are known.
    /// </summary>
    /// <exception cref="InvalidOperationException">The object belongs to a running app on another thread.</exception>
    public void KeepForCurrentRun(DispatcherObject element)
    {
        element.ReleaseFromPreviousApp();
        lock (_lock)
        {
            Acquire(element);
            element.LastRun = BindingManager.Current.CurrentRun;
        }
    }

    /// <summary>
    /// Gets the object that is about to hold a part, when a visual depends on this part or can depend on one inside it.
    /// </summary>
    public DispatcherObject? FindOwnerOfPart(ITrackedElement? container, ITrackedElement part)
        => _parts.Count != 0 && (part.HasParts || _parts.ContainsKey(part)) ? container.FindNearest<DispatcherObject>() : null;

    /// <summary>
    /// Keeps an object that can hold a part that a visual depends on. <see cref="TryRelease"/> finds out whether it does.
    /// </summary>
    /// <exception cref="InvalidOperationException">The object belongs to a running app on another thread.</exception>
    public void Keep(DispatcherObject element)
    {
        element.ReleaseFromPreviousApp();
        lock (_lock)
        {
            Acquire(element);
        }
    }

    /// <summary>
    /// Sets the elements that a phase of a reader depends on, in the place of the previous ones.
    /// </summary>
    /// <exception cref="InvalidOperationException">An element belongs to a running app on another thread.</exception>
    public void SetDependencies(object reader, TerminalApp.DependencyKind phase, List<ITrackedElement>? elements)
    {
        if (!_dependencies.TryGetValue(reader, out var phases))
        {
            if (elements is null)
            {
                return;
            }

            phases = new List<ITrackedElement>?[(int)TerminalApp.DependencyKind.GraphicsRender + 1];
        }

        if (elements is not null)
        {
            foreach (var element in elements)
            {
                element.FindNearest<DispatcherObject>()?.ReleaseFromPreviousApp();
            }
        }

        lock (_lock)
        {
            if (elements is not null)
            {
                foreach (var element in elements)
                {
                    if (element.FindNearest<DispatcherObject>() is { } owner)
                    {
                        Acquire(owner);
                    }
                }

                Count(elements, 1);
            }

            Count(phases[(int)phase], -1);
        }

        phases[(int)phase] = elements;
        _dependencies[reader] = phases;
    }

    /// <summary>
    /// Removes everything that a reader depends on.
    /// </summary>
    public void RemoveDependencies(object reader)
    {
        if (_dependencies.Remove(reader, out var phases))
        {
            lock (_lock)
            {
                foreach (var elements in phases)
                {
                    Count(elements, -1);
                }
            }
        }
    }

    /// <summary>
    /// Forgets which objects hold the parts that the visuals depend on, so that they can be collected once they hold none.
    /// </summary>
    public void ForgetPartOwners()
    {
        lock (_lock)
        {
            _partOwners.Clear();
            _partOwnersVersion = null;
        }
    }

    /// <summary>
    /// Frees an object that belongs to the app, unless the app still needs it. Any thread can call this method.
    /// </summary>
    /// <returns><see langword="true"/> when the object does not belong to the app any more.</returns>
    public bool TryRelease(DispatcherObject element, Dispatcher.Ownership ownership)
    {
        lock (_lock)
        {
            // Not through IVisualElement.App, which a derived class can implement again: no code of the user may run under the lock.
            if (ReferenceEquals(element.FindNearest<Visual>()?.App, app)
                || (element.LastRun != 0 && element.LastRun == _bindingManager?.CurrentRun)
                || _objects.ContainsKey(element)
                || HoldsPart(element))
            {
                return false;
            }

            element.Release(ownership);
            return true;
        }
    }

    private void Acquire(DispatcherObject element)
    {
        if (app.OwnerDispatcher?.CurrentOwnership is { } ownership && !element.TryAcquire(ownership))
        {
            Dispatcher.ThrowInvalidThreadAccess();
        }
    }

    private bool HoldsPart(DispatcherObject element)
    {
        if (_parts.Count == 0)
        {
            return false;
        }

        var version = _bindingManager!.PartsVersion;
        if (_partOwnersVersion != version)
        {
            _partOwners.Clear();
            foreach (var part in _parts.Keys)
            {
                if (part.FindNearest<DispatcherObject>() is { } owner)
                {
                    _partOwners.Add(owner);
                }
            }

            _partOwnersVersion = version;
        }

        return _partOwners.Contains(element);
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
                _partOwnersVersion = null;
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
