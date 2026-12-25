// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Layout;

namespace XenoAtom.Terminal.UI;

/// <summary>
/// Measures visuals that a control does not show, such as the hidden blocks of a document flow, and tells when a size is out of date.
/// </summary>
/// <remarks>
/// An app runs a visual of its tree again when a value changes that the visual has read. It does nothing for a visual outside the tree,
/// so a control that keeps the size of one has to watch what the size depends on.
/// </remarks>
/// <typeparam name="TKey">What the control keeps a size for.</typeparam>
/// <param name="owner">The control.</param>
/// <param name="onOutdated">
/// Called when a value changes that a size depends on. It must not call the watcher.
/// </param>
internal sealed class DetachedSizeWatcher<TKey>(Visual owner, Action<TKey> onOutdated) where TKey : class
{
    private readonly BindingDependencyIndex<TKey> _index = new();
    private readonly ConditionalWeakTable<Visual, RecyclableVisual> _recyclableVisuals = new();
    private readonly HashSet<Binding> _reads = new(BindingReferenceComparer.Instance);

    // The visuals that are on their way out of the tree, without the recyclable ones that have changed since.
    private readonly List<Visual> _leavingVisuals = [];
    private TKey? _measuredKey;
    private TerminalApp? _app;

    /// <summary>
    /// Starts to watch the changes that are made on the current thread, on which an app runs.
    /// </summary>
    public void Start(TerminalApp app)
    {
        _app = app;
        BindingManager.Current.ValueChanged += OnValueChanged;
    }

    /// <summary>
    /// Stops and forgets every size.
    /// </summary>
    public void Stop()
    {
        BindingManager.Current.ValueChanged -= OnValueChanged;
        foreach (var key in _index.Readers.ToArray())
        {
            Forget(key);
        }

        _app = null;
    }

    /// <summary>
    /// Tells that the control has a visual of its own, which it can throw away or use for another key at any time.
    /// </summary>
    /// <remarks>
    /// The watcher does not keep such a visual alive, and a key that uses another visual does not depend on it any more.
    /// </remarks>
    public void AddRecyclable(Visual visual) => _recyclableVisuals.TryAdd(visual, new RecyclableVisual());

    /// <summary>
    /// Tells that a visual is about to be changed for a key. The size of the key that has used it before stays as it is.
    /// </summary>
    public void Reuse(TKey key, Visual visual)
    {
        if (_recyclableVisuals.TryGetValue(visual, out var recyclable))
        {
            recyclable.SetKey(key);
        }
    }

    /// <summary>
    /// Measures a visual that the control does not show and watches the result. A visual without a parent has the styles that it would
    /// have as a child of the control. One that something else holds has the styles of that place until it leaves it.
    /// </summary>
    public Size Measure(TKey key, Visual visual, in LayoutConstraints constraints)
    {
        // The visual can hold another control that measures hidden visuals.
        var outerReads = BindingManager.Current.CollectDetachedReads(_reads);
        _measuredKey = key;
        try
        {
            if (visual.App is null)
            {
                visual.MeasuringControl = owner;
                visual.ResetPhasesOfTree();
            }

            visual.Measure(constraints);
        }
        finally
        {
            _measuredKey = null;
            visual.MeasuringControl = null;
            BindingManager.Current.CollectDetachedReads(outerReads);
        }

        if (visual.App is not null)
        {
            // The app that shows the visual runs its phases, and knows what they have read.
            visual.CollectSizeReads(_reads);
        }

        AddPlaces(visual);
        AddReads(key, visual);
        KeepOutsideElements(key);
        outerReads?.UnionWith(_reads);
        _reads.Clear();
        return visual.DesiredSize;
    }

    /// <summary>
    /// Watches the size that a visual had in the tree, which it is about to leave.
    /// </summary>
    /// <param name="key">The key of the size.</param>
    /// <param name="visual">The visual.</param>
    /// <param name="remove">Removes the visual from the tree.</param>
    /// <returns><see langword="false"/> when the size is out of date already.</returns>
    public bool TakeOver(TKey key, Visual visual, Action<TKey> remove)
    {
        var isUpToDate = _app is null || !_app.HasPendingSizeChange(visual);
        visual.CollectSizeReads(_reads);
        AddReads(key, visual);
        _reads.Clear();

        // The visual, or what it contains, can change when it leaves the tree. The app does not handle this any more.
        _leavingVisuals.Add(visual);
        bool isUnchanged;
        try
        {
            remove(key);
        }
        finally
        {
            isUnchanged = _leavingVisuals.Remove(visual);
        }

        AddPlaces(visual);
        if (_app is not null && _reads.Count > 0)
        {
            _index.AddReads(key, _reads);
        }

        _reads.Clear();
        KeepOutsideElements(key);
        return isUpToDate && isUnchanged;
    }

    /// <summary>
    /// Forgets the size of a key.
    /// </summary>
    public void Forget(TKey key)
    {
        _index.Remove(key);
        _app?.Ownership.RemoveDependencies(key);
    }

    /// <summary>
    /// Adds what all sizes depend on.
    /// </summary>
    public void CollectReads(HashSet<Binding> reads) => reads.UnionWith(_index.Bindings);

    /// <summary>
    /// Adds what decides about the styles that a visual inherits. Nothing else shows a visual that only the control has.
    /// </summary>
    private void AddPlaces(Visual visual)
    {
        if (visual.Parent is null && _recyclableVisuals.TryGetValue(visual, out _))
        {
            return;
        }

        // An app announces the place of everything that it takes in or lets go.
        for (var current = visual; current is not null; current = current.App is null ? current.Parent : null)
        {
            _reads.Add(current.WatchPlace());
        }
    }

    /// <summary>
    /// Adds the reads of the last run. Those that remain in the set concern more than a visual that can be thrown away.
    /// </summary>
    private void AddReads(TKey key, Visual visual)
    {
        AddInheritedReads(visual);
        _reads.Add(visual.WatchSize());
        if (_recyclableVisuals.TryGetValue(visual, out var recyclable))
        {
            recyclable.SetKey(key);
            _reads.RemoveWhere(binding =>
            {
                var isInside = binding.Owner is ITrackedElement element && element.IsInside(visual);
                if (isInside)
                {
                    recyclable.Reads.Add(binding);
                }

                return isInside;
            });
        }

        if (_app is not null && _reads.Count > 0)
        {
            _index.AddReads(key, _reads);
        }
    }

    private void KeepOutsideElements(TKey key)
        => _app?.KeepOutsideElements(key, owner, TerminalApp.DependencyKind.Measure, _index.GetReads(key));

    /// <summary>
    /// Adds the styles of the visual itself for those that it inherits from the control or from what holds the control.
    /// </summary>
    /// <remarks>
    /// Outside the tree, a style that is set on the visual, or on something in it, is announced for the visual only.
    /// </remarks>
    private void AddInheritedReads(Visual visual)
    {
        List<Binding>? inheritedReads = null;
        foreach (var binding in _reads)
        {
            if (binding.Owner is not Visual source || ReferenceEquals(source, visual))
            {
                continue;
            }

            for (var container = owner; container is not null; container = container.Parent ?? container.MeasuringControl)
            {
                if (ReferenceEquals(container, source))
                {
                    (inheritedReads ??= []).Add(binding with { Owner = visual });
                    break;
                }
            }
        }

        if (inheritedReads is not null)
        {
            _reads.UnionWith(inheritedReads);
        }
    }

    private void OnValueChanged(Binding binding)
    {
        if (_index.TryGetReaders(binding, out var keys))
        {
            foreach (var key in keys)
            {
                MarkOutdated(key, binding);
            }
        }

        for (var i = 0; i < _leavingVisuals.Count; i++)
        {
            if (FindReader(_leavingVisuals[i], binding) is not null)
            {
                _leavingVisuals.RemoveAt(i);
                return;
            }
        }

        if (binding.Owner is not IVisualElement { App: not null }
            && GetOutermostVisual(binding.Owner) is { } visual
            && FindReader(visual, binding)?.Key is { } recyclableKey)
        {
            MarkOutdated(recyclableKey, binding);
        }
    }

    private void MarkOutdated(TKey key, Binding binding)
    {
        // What a visual changes in itself while it is measured is a part of the result.
        if (!ReferenceEquals(key, _measuredKey) || !Visual.IsSize(binding))
        {
            onOutdated(key);
        }
    }

    /// <summary>
    /// Gets the entry of a recyclable visual when its size depends on a value of its own.
    /// </summary>
    private RecyclableVisual? FindReader(Visual visual, Binding binding)
        => _recyclableVisuals.TryGetValue(visual, out var recyclable) && recyclable.Reads.Contains(binding) ? recyclable : null;

    private static Visual? GetOutermostVisual(object element)
    {
        Visual? visual = null;
        foreach (var container in (element as ITrackedElement).WithContainers())
        {
            visual = container as Visual ?? visual;
        }

        return visual;
    }

    /// <summary>
    /// A visual that the control can throw away, with the key it was last measured for and what it has read of itself meanwhile.
    /// </summary>
    /// <remarks>
    /// It can outlive the key, which it must not keep alive.
    /// </remarks>
    private sealed class RecyclableVisual
    {
        private readonly WeakReference<TKey?> _key = new(null);

        public TKey? Key => _key.TryGetTarget(out var key) ? key : null;

        public HashSet<Binding> Reads { get; } = new(BindingReferenceComparer.Instance);

        public void SetKey(TKey key)
        {
            if (!ReferenceEquals(Key, key))
            {
                _key.SetTarget(key);
                Reads.Clear();
            }
        }
    }
}
