// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading;

namespace XenoAtom.Terminal.UI;

/// <summary>
/// Central binding manager used by generated bindable property accessors.
/// </summary>
/// <remarks>
/// There is one binding manager per thread (see <see cref="Current"/>): dependency tracking, deferred actions, read/write suppression
/// and <see cref="ValueChanged"/> are local to the calling thread, which is the UI thread of the app running on it.
/// </remarks>
public sealed class BindingManager
{
    [ThreadStatic]
    private static BindingManager? _current;

    // Two-way binding synchronizations are keyed by source owner, not by thread, so they are shared by all threads.
    private static readonly ConditionalWeakTable<object, SourceOwnerSubscriptions> _boundSubscriptions = new();

    /// <summary>
    /// Gets the binding manager of the calling thread, creating it on first access.
    /// </summary>
    public static BindingManager Current
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _current ?? CreateForCurrentThread();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static BindingManager CreateForCurrentThread() => _current = new BindingManager();

    private BindingManager()
    {
        EnableDependencyLoopCheck = true; // On by default for now
    }

    /// <summary>
    /// Raised when a bindable value has changed and UI invalidation needs to be performed.
    /// </summary>
    /// <remarks>Only changes made on the thread of this binding manager are raised.</remarks>
    public event Action<Binding>? ValueChanged;


    /// <summary>
    /// Gets or sets a value indicating whether dependency loop checks are enabled during dependency tracking.
    /// </summary>
    /// <remarks>
    /// When enabled, writing a value that an outer scope has read throws. When disabled, the outer scope runs again instead.
    /// This setting applies to the binding manager of the thread it is set on.
    /// </remarks>
    public bool EnableDependencyLoopCheck { get; set; }

    private TrackingContext? _tracking;
    private TrackingContext? _freeList;
    private Queue<Action>? _deferredActions;
    private bool _isFlushingDeferredActions;

    // Set while a control measures visuals that are not in the tree of an app.
    private HashSet<Binding>? _detachedReads;

    private long _clock;

    private static int _lastRun;

    private int _currentRun;
    private int _partsVersion;

    private int _suppressWriteTrackingCount;

    // The bound value that is being synchronized with its source.
    private object? _synchronizedOwner;
    private BindingAccessor? _synchronizedAccessor;

    // The bound values that the check of a write has been through.
    private HashSet<Binding>? _verifiedBoundValues;

    /// <summary>
    /// Gets the number of changes noticed so far on this thread. It orders the writes and the runs that read them.
    /// </summary>
    internal long Clock => _clock;

    /// <summary>
    /// Counts a change that is not the write of a value, such as one of the visual tree.
    /// </summary>
    internal void AdvanceClock() => _clock++;

    /// <summary>
    /// Gets the stamp of the tracking scope that is about to end: the last value of <see cref="Clock"/> at which everything that
    /// the scope has read was up to date.
    /// </summary>
    internal long GetRunStamp() => GetRunStamp(out _);

    /// <summary>
    /// Gets the stamp of the tracking scope that is about to end, as <see cref="GetRunStamp()"/>.
    /// </summary>
    /// <param name="hasOnlyMissedLists">
    /// Set to <see langword="true"/> when the scope is out of date for no other reason than a list that it has read and changed.
    /// </param>
    internal long GetRunStamp(out bool hasOnlyMissedLists)
    {
        if (_tracking is not null)
        {
            return _tracking.GetRunStamp(out hasOnlyMissedLists);
        }

        hasOnlyMissedLists = false;
        return _clock;
    }

    /// <summary>
    /// Gets the number of the outermost tracking scope that is active, or 0 when there is none. No scope of another thread has the same.
    /// Any thread can read it.
    /// </summary>
    internal int CurrentRun => Volatile.Read(ref _currentRun);

    /// <summary>
    /// Gets a number that differs once a part of a control has moved on this thread, which only happens through a list. Any thread can
    /// read it.
    /// </summary>
    internal int PartsVersion => Volatile.Read(ref _partsVersion);

    /// <summary>
    /// Gets a value indicating whether a dependency-tracking scope is currently active.
    /// </summary>
    public bool IsTracking => _tracking is not null;

    /// <summary>
    /// Gets the current value of a bindable property.
    /// </summary>
    /// <typeparam name="T">The property type.</typeparam>
    /// <param name="owner">The owner instance.</param>
    /// <param name="backingField">A reference to the generated backing field.</param>
    /// <param name="accessor">The accessor describing the property.</param>
    /// <returns>The current value.</returns>
    public T GetValue<T>(object owner, ref T backingField, BindingAccessor<T> accessor)
    {
        RegisterRead(owner, accessor);
        return backingField;
    }

    /// <summary>
    /// Sets the current value of a bindable property.
    /// </summary>
    /// <typeparam name="T">The property type.</typeparam>
    /// <param name="owner">The owner instance.</param>
    /// <param name="backingField">A reference to the generated backing field.</param>
    /// <param name="value">The new value.</param>
    /// <param name="accessor">The accessor describing the property.</param>
    /// <returns><see langword="true"/> when the value changed; otherwise <see langword="false"/>.</returns>
    public bool SetValue<T>(object owner, ref T backingField, T value, BindingAccessor<T> accessor)
    {
        _ = accessor;
        if (EqualityComparer<T>.Default.Equals(backingField, value))
        {
            return false;
        }

        VerifyWriteAccess(owner, accessor);

        var binding = new Binding(owner, accessor);
        var tracking = _tracking;
        var isSuppressed = Volatile.Read(ref _suppressWriteTrackingCount) != 0;
        var isTracked = !isSuppressed && !IsUnattached(owner);

        // The source of a bound value has changed already, and its write was refused if this one had to be.
        var boundValues = GetBoundValues(owner);
        if (!IsSynchronized(owner, accessor) && ((isTracked && tracking is not null) || boundValues is not null))
        {
            VerifyWrite(isSuppressed ? null : tracking, binding, boundValues);
        }

        // A value of another type, such as the data of a tab page, is no place for a visual.
        if (tracking is not null && value is Visual && typeof(Visual).IsAssignableFrom(typeof(T)))
        {
            tracking.RegisterPlacement(binding, value);
        }

        backingField = value;
        if (isTracked)
        {
            tracking?.RegisterWrite(binding);
            RaiseValueChanged(binding, boundValues);
        }
        else
        {
            NotifyUntrackedWrite(binding, boundValues);
        }

        return true;
    }

    /// <summary>
    /// Gets a value indicating whether a value is being set to the one it is bound to. The write of the source was checked with it.
    /// </summary>
    private bool IsSynchronized(object owner, BindingAccessor accessor)
        => ReferenceEquals(owner, _synchronizedOwner) && ReferenceEquals(accessor, _synchronizedAccessor);

    /// <summary>
    /// Checks a write before the value changes: one that is refused leaves the property, and all that is bound to it, as they were.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The running scope may not write the value or one that is bound to it, or a bound one belongs to another thread.
    /// </exception>
    private void VerifyWrite(TrackingContext? tracking, Binding binding, SourceOwnerSubscriptions? boundValues)
    {
        VerifyWriteOfValue(tracking, binding);
        if (boundValues is null)
        {
            return;
        }

        try
        {
            VerifyWriteOfBoundValues(tracking, binding, boundValues);
        }
        finally
        {
            _verifiedBoundValues?.Clear();
        }
    }

    // A run may change an element that is not attached, also after it has read it: it runs again.
    private static void VerifyWriteOfValue(TrackingContext? tracking, Binding binding)
    {
        if (tracking is not null && !IsUnattached(binding.Owner))
        {
            tracking.VerifyWrite(binding);
        }
    }

    private static bool IsUnattached(object owner) => owner is IVisualElement { App: null };

    private void VerifyWriteOfBoundValues(TrackingContext? tracking, Binding source, SourceOwnerSubscriptions subscriptions)
    {
        for (var i = 0; subscriptions.TryGetTarget(source.Accessor, i, out var target); i++)
        {
            if (target.Owner is not { } targetOwner)
            {
                continue;
            }

            VerifyWriteAccess(targetOwner, target.Accessor);
            var binding = new Binding(targetOwner, target.Accessor);
            VerifyWriteOfValue(tracking, binding);

            // Values can be bound in a circle.
            if (GetBoundValues(targetOwner) is { } nested && (_verifiedBoundValues ??= new(BindingReferenceComparer.Instance)).Add(binding))
            {
                VerifyWriteOfBoundValues(tracking, binding, nested);
            }
        }
    }

    /// <summary>
    /// Checks a write that its owner is about to make and to notify, for an owner that changes more than one backing field.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The running scope may not write the value or one that is bound to it, or one of them belongs to another thread.
    /// </exception>
    internal void VerifyWrite(object owner, BindingAccessor accessor)
    {
        VerifyWriteAccess(owner, accessor);
        if (!IsSynchronized(owner, accessor))
        {
            VerifyWrite(Volatile.Read(ref _suppressWriteTrackingCount) == 0 ? _tracking : null, new Binding(owner, accessor), GetBoundValues(owner));
        }
    }

    /// <summary>
    /// Gets a value indicating whether another value follows a bindable value.
    /// </summary>
    internal static bool HasBoundValues(object owner, BindingAccessor accessor)
        => GetBoundValues(owner) is { } boundValues && boundValues.TryGetTarget(accessor, 0, out _);

    private static SourceOwnerSubscriptions? GetBoundValues(object owner)
        => owner is not Threading.DispatcherObject { IsBindingSource: false } && _boundSubscriptions.TryGetValue(owner, out var boundValues)
            ? boundValues
            : null;

    /// <summary>
    /// Gets the scope of an element that is being created.
    /// </summary>
    internal CreationScope GetCreationScope() => _tracking?.GetCreationScope() ?? default;

    /// <summary>
    /// Starts a dependency tracking scope for binding reads.
    /// </summary>
    /// <remarks>
    /// Tracking is thread-local and is typically used by <see cref="TerminalApp"/> to record which bindings were read
    /// during dynamic updates, layout and rendering.
    /// </remarks>
    /// <returns>A disposable session that restores the previous tracking context on dispose.</returns>
    public TrackingSession StartTracking([CallerMemberName] string? name = null)
    {
        var previous = _tracking;
        var current = NewTrackingContext();
        current.Name = name;
        current.Next = previous;
        _tracking = current;
        if (previous is null)
        {
            Volatile.Write(ref _currentRun, Interlocked.Increment(ref _lastRun));
        }

        return new TrackingSession(current);
    }

    /// <summary>
    /// Starts the tracking scope of a phase of a visual.
    /// </summary>
    internal TrackingSession StartTracking(Visual visual, TerminalApp.DependencyKind phase)
    {
        var session = StartTracking(name: null);
        _tracking!.Visual = visual;
        _tracking.Phase = phase;
        return session;
    }

    /// <summary>
    /// Gets a value indicating whether the innermost tracking scope is a phase of a visual.
    /// </summary>
    internal bool IsRunning(Visual visual, TerminalApp.DependencyKind phase)
        => _tracking is { } tracking && ReferenceEquals(tracking.Visual, visual) && tracking.Phase == phase;

    /// <summary>
    /// Gets a value indicating whether the innermost tracking scope is a phase of any visual.
    /// </summary>
    internal bool IsRunning(TerminalApp.DependencyKind phase) => _tracking is { Visual: not null } tracking && tracking.Phase == phase;

    /// <summary>
    /// Gets a value indicating whether a tracking scope, the innermost or an outer one, is a phase of a visual.
    /// </summary>
    internal bool IsRunningOrWaiting(Visual visual, TerminalApp.DependencyKind phase)
    {
        for (var context = _tracking; context is not null; context = context.Next)
        {
            if (ReferenceEquals(context.Visual, visual) && context.Phase == phase)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gets a value indicating whether a tracking scope, the innermost or an outer one, is a phase of the layout of a visual.
    /// </summary>
    internal bool IsLayingOut(Visual visual)
    {
        for (var context = _tracking; context is not null; context = context.Next)
        {
            if (ReferenceEquals(context.Visual, visual) && context.Phase <= TerminalApp.DependencyKind.Arrange)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Sets where to add what visuals read that are not in the tree of an app. No app depends on them: whoever runs them has to know.
    /// </summary>
    /// <param name="reads">The set to add to, or <see langword="null"/> for none.</param>
    /// <returns>The previous one, to set again at the end.</returns>
    internal HashSet<Binding>? CollectDetachedReads(HashSet<Binding>? reads)
    {
        var previous = _detachedReads;
        _detachedReads = reads;
        return previous;
    }

    private TrackingContext NewTrackingContext()
    {
        if (_freeList is null)
        {
            return new TrackingContext(this);
        }
        var context = _freeList;
        _freeList = _freeList.Next;
        context.Next = null;
        return context;
    }

    private void ReleaseTrackingContext(TrackingContext? context)
    {
        if (context is null)
        {
            return;
        }
        if (_detachedReads is not null && context.Visual is { App: null })
        {
            _detachedReads.UnionWith(context.Reads);
        }

        var previous = context.Next;
        context.Reset();
        context.Next = _freeList;
        _freeList = context;
        _tracking = previous;

        if (_tracking is null)
        {
            Volatile.Write(ref _currentRun, 0);
            FlushDeferredActions();
        }
    }

    /// <summary>
    /// Runs an action immediately when no tracking scope is active, or defers it until the outermost tracking scope completes.
    /// </summary>
    /// <param name="action">The action to run.</param>
    public void RunAfterTracking(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        if (!IsTracking)
        {
            action();
            return;
        }

        (_deferredActions ??= new Queue<Action>()).Enqueue(action);
    }

    /// <summary>
    /// Suppresses dependency read tracking for the duration of the session.
    /// </summary>
    /// <remarks>
    /// This concerns the tracking scope that is running. A scope that starts meanwhile, such as the measure of a visual, tracks its
    /// own reads.
    /// </remarks>
    /// <returns>A disposable session that restores read tracking on dispose.</returns>
    public SuppressReadTrackingSession SuppressReadTracking() => new(_tracking);

    /// <summary>
    /// Enables or disables dependency read tracking.
    /// </summary>
    /// <param name="readTracking"><see langword="true"/> to enable read tracking; <see langword="false"/> to disable it.</param>
    /// <remarks>
    /// Use <see cref="SuppressReadTracking"/> for scoped suppression.
    /// </remarks>
    [Obsolete("Use SuppressReadTracking() in a using scope instead.", error: false)]
    public void SetReadTracking(bool readTracking)
    {
        if (readTracking)
        {
            _tracking?.ResumeReads();
        }
        else
        {
            _tracking?.SuppressReads();
        }
    }

    /// <summary>
    /// Suppresses write tracking notifications for the duration of the session.
    /// </summary>
    /// <remarks>This method increments the internal counter for suppressed notifications. It is important to
    /// ensure that the corresponding session is disposed of to re-enable notifications. A bound target still follows a value
    /// written meanwhile, but no visual that has read either of them is updated.</remarks>
    /// <returns>A new instance of <see cref="SuppressWriteTrackingSession"/> that manages the suppression of write tracking
    /// notifications.</returns>
    public SuppressWriteTrackingSession SuppressWriteTracking()
    {
        Interlocked.Increment(ref _suppressWriteTrackingCount);
        return new SuppressWriteTrackingSession(this);
    }

    /// <summary>
    /// Represents a session that suppresses dependency read tracking until disposed.
    /// </summary>
    public readonly struct SuppressReadTrackingSession : IDisposable
    {
        private readonly TrackingContext? _context;
        private readonly int _generation;

        internal SuppressReadTrackingSession(object? context)
        {
            _context = (TrackingContext?)context;
            _context?.SuppressReads();
            _generation = _context?.Generation ?? 0;
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            // The context serves another scope once its own has ended.
            if (_context is not null && _context.Generation == _generation)
            {
                _context.ResumeReads();
            }
        }
    }

    /// <summary>
    /// Represents a session that temporarily suppresses write tracking notifications, allowing batch updates or changes
    /// to occur without triggering notification events until the session is disposed.
    /// </summary>
    /// <remarks>This struct implements IDisposable. To ensure that write tracking notifications are properly
    /// managed, use SuppressWriteTrackingSession within a using statement or explicitly call Dispose when the session
    /// is complete. Failing to dispose the session may result in notifications remaining suppressed longer than
    /// intended.</remarks>
    public readonly struct SuppressWriteTrackingSession : IDisposable
    {
        private readonly BindingManager? _manager;

        internal SuppressWriteTrackingSession(BindingManager manager)
        {
            _manager = manager;
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            if (_manager is null)
            {
                return;
            }

            _manager.ReleaseWriteSuppression();
        }
    }

    /// <summary>
    /// Registers a binding read for dependency tracking.
    /// </summary>
    /// <param name="owner">The owner instance.</param>
    /// <param name="accessor">The accessor describing the property.</param>
    public void RegisterRead(object owner, BindingAccessor accessor)
    {
        ArgumentNullException.ThrowIfNull(accessor);
        var dispatcherObject = owner as Threading.DispatcherObject;
        dispatcherObject?.VerifyAccess();

        var tracking = _tracking;
        if (tracking is null || tracking.AreReadsSuppressed)
        {
            return;
        }

        if (IsUnattached(owner))
        {
            RegisterReadOfUnattached(tracking, owner, accessor);
            return;
        }

        if (dispatcherObject is not null && dispatcherObject.OwnerDispatcher is null)
        {
            AcquireDispatcherOwnership(dispatcherObject);
        }

        tracking.RegisterRead(owner, accessor);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void RegisterReadOfUnattached(TrackingContext tracking, object owner, BindingAccessor accessor)
    {
        if (!tracking.RegisterReadOfUnattached(owner, accessor))
        {
            return;
        }

        // An element that has no thread of its own, such as a scroll model, belongs to that of its container. No app depends on the
        // run of a visual that is not in its tree and that no control of it measures: the visual can still move to another app.
        if ((owner as ITrackedElement).FindNearest<Threading.DispatcherObject>() is not { } element)
        {
            return;
        }

        if (tracking.Visual?.IsRunByApp != false && Threading.Dispatcher.Current.AttachedApp is { } app)
        {
            app.Ownership.KeepForCurrentRun(element);
        }
        else
        {
            element.VerifyAccess();
            element.LastRun = CurrentRun;
        }
    }

    /// <summary>
    /// Tags a free-standing <see cref="Threading.DispatcherObject"/> (e.g. <see cref="State{T}"/>) with the dispatcher of the app that
    /// tracks a read of it, so that later accesses from other threads are rejected while that app runs.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AcquireDispatcherOwnership(Threading.DispatcherObject dispatcherObject)
    {
        // An attached element gets its dispatcher from its app.
        if (dispatcherObject is IVisualElement { App: not null })
        {
            return;
        }

        var dispatcher = Threading.Dispatcher.Current;
        if (dispatcher.IsRunning)
        {
            dispatcherObject.TryAcquireDispatcher(dispatcher);
        }
    }

    /// <summary>
    /// Notifies the UI that a value has changed without touching a generated backing field.
    /// </summary>
    /// <param name="owner">The owner instance.</param>
    /// <param name="accessor">The accessor describing the property.</param>
    public void NotifyValueChanged(object owner, BindingAccessor accessor) => NotifyValueChanged(owner, accessor, isList: false);

    /// <summary>
    /// Notifies the UI that the items of a list have changed.
    /// </summary>
    internal void NotifyListChanged(object owner, BindingAccessor accessor)
        => NotifyValueChanged(owner, accessor, isList: true);

    /// <summary>
    /// Tells that a part of a control, such as a node of a tree, has another container or none.
    /// </summary>
    internal void MarkPartMoved() => Volatile.Write(ref _partsVersion, _partsVersion + 1);

    private void NotifyValueChanged(object owner, BindingAccessor accessor, bool isList)
    {
        ArgumentNullException.ThrowIfNull(accessor);
        VerifyWriteAccess(owner, accessor);

        var binding = new Binding(owner, accessor);
        var boundValues = GetBoundValues(owner);
        if (Volatile.Read(ref _suppressWriteTrackingCount) != 0)
        {
            boundValues?.Propagate(binding);
            return;
        }

        _tracking?.MarkMissedWrite(binding, isList);
        RaiseValueChanged(binding, boundValues);
    }

    /// <summary>
    /// Completes a write that no run has to know about: under suppression, or of an element that is not attached and that no run
    /// has read. What is bound to the value follows it all the same.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void NotifyUntrackedWrite(Binding binding, SourceOwnerSubscriptions? boundValues)
    {
        if (Volatile.Read(ref _suppressWriteTrackingCount) != 0 || !MayHaveBeenRead(binding.Owner))
        {
            boundValues?.Propagate(binding);
            return;
        }

        _tracking?.MarkMissedWrite(binding);
        RaiseValueChanged(binding, boundValues);
    }

    /// <summary>
    /// Gets a value indicating whether a run may have read an element that is not attached.
    /// </summary>
    /// <remarks>
    /// This is a quick filter: almost every write of such an element concerns no run, because the element is being built.
    /// </remarks>
    internal static bool MayHaveBeenRead(object element) => element is not Visual { HasBeenAttached: false, LastRun: 0 };

    /// <summary>
    /// Gets a value indicating whether an active tracking scope has read a value.
    /// </summary>
    internal bool IsReadByRunningScope(Binding binding) => _tracking?.IsReadHereOrOutside(binding) ?? false;

    /// <summary>
    /// Registers a bound target so source writes synchronize the local bindable value before it is read again.
    /// </summary>
    /// <typeparam name="T">The property type.</typeparam>
    /// <param name="targetOwner">The target owner instance.</param>
    /// <param name="targetAccessor">The accessor describing the target property.</param>
    /// <param name="sourceBinding">The source binding to observe.</param>
    /// <param name="applyValue">The callback that applies a synchronized value to the target.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public void RegisterBoundValue<T>(object targetOwner, BindingAccessor<T> targetAccessor, Binding<T> sourceBinding, Action<object, T> applyValue)
    {
        ArgumentNullException.ThrowIfNull(targetOwner);
        ArgumentNullException.ThrowIfNull(targetAccessor);
        ArgumentNullException.ThrowIfNull(applyValue);

        if (sourceBinding.IsEmpty)
        {
            return;
        }

        if (sourceBinding.Owner is Threading.DispatcherObject source)
        {
            source.IsBindingSource = true;
        }

        var subscriptions = _boundSubscriptions.GetOrCreateValue(sourceBinding.Owner);
        subscriptions.Add(sourceBinding.Accessor, new BoundValueSubscription<T>(targetOwner, targetAccessor, sourceBinding.Accessor.Getter, applyValue));
    }

    /// <summary>
    /// Removes a previously registered bound target synchronization.
    /// </summary>
    /// <typeparam name="T">The property type.</typeparam>
    /// <param name="targetOwner">The target owner instance.</param>
    /// <param name="targetAccessor">The accessor describing the target property.</param>
    /// <param name="sourceBinding">The source binding to stop observing.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public void UnregisterBoundValue<T>(object targetOwner, BindingAccessor<T> targetAccessor, Binding<T> sourceBinding)
    {
        ArgumentNullException.ThrowIfNull(targetOwner);
        ArgumentNullException.ThrowIfNull(targetAccessor);

        if (sourceBinding.IsEmpty)
        {
            return;
        }

        if (!_boundSubscriptions.TryGetValue(sourceBinding.Owner, out var subscriptions))
        {
            return;
        }

        subscriptions.Remove(sourceBinding.Accessor, targetOwner, targetAccessor);
    }

    private void RaiseValueChanged(Binding binding, SourceOwnerSubscriptions? boundValues)
    {
        _clock++;
        boundValues?.Propagate(binding);
        ValueChanged?.Invoke(binding);
    }

    // Only DispatcherObject owners carry a thread affinity (see DispatcherObject). Plain owners cannot be checked:
    // with one dispatcher per thread there is no way to know which app, if any, observes them.
    internal static void VerifyWriteAccess(object owner, BindingAccessor accessor)
        => VerifyWriteAccess(owner, accessor, owner as Threading.DispatcherObject);

    /// <summary>
    /// Checks that the calling thread may change a value that belongs to the thread of an object.
    /// </summary>
    /// <exception cref="InvalidOperationException">The object belongs to another thread.</exception>
    internal static void VerifyWriteAccess(object owner, BindingAccessor accessor, Threading.DispatcherObject? threadOwner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(accessor);

        if (threadOwner is not null && !threadOwner.CheckAccess())
        {
            throw new InvalidOperationException(
                $"Invalid thread access for bindable update `{DiagnosticText.Describe(new Binding(owner, accessor))}`. " +
                "Use TerminalApp.Dispatcher.InvokeAsync(...) to update bound state on the UI thread.");
        }
    }

    private void ReleaseWriteSuppression()
    {
        while (true)
        {
            var current = Volatile.Read(ref _suppressWriteTrackingCount);
            if (current <= 0)
            {
                return;
            }

            if (Interlocked.CompareExchange(ref _suppressWriteTrackingCount, current - 1, current) == current)
            {
                return;
            }
        }
    }

    private void FlushDeferredActions()
    {
        if (_isFlushingDeferredActions || _deferredActions is null || _deferredActions.Count == 0)
        {
            return;
        }

        _isFlushingDeferredActions = true;
        try
        {
            while (_tracking is null && _deferredActions.Count > 0)
            {
                var action = _deferredActions.Dequeue();
                action();
            }
        }
        finally
        {
            _isFlushingDeferredActions = false;
            if (_deferredActions is not null && _deferredActions.Count == 0)
            {
                _deferredActions = null;
            }
        }
    }

    /// <summary>
    /// Represents a dependency tracking scope for binding reads.
    /// </summary>
    public readonly struct TrackingSession : IDisposable
    {
        private readonly TrackingContext? _context;

        internal TrackingSession(object? context)
        {
            _context = (TrackingContext?)context;
        }

        /// <summary>
        /// Gets the dependencies that were read during the tracking session.
        /// </summary>
        public IReadOnlySet<Binding> Reads => _context is null ? ReadOnlySet<Binding>.Empty : _context.Reads;

        /// <summary>
        /// Gets what a run that is about to end has created, or <see langword="null"/> when that changes none of its dependencies.
        /// </summary>
        internal RunProducts? GetProducts() => _context!.GetProducts();

        /// <summary>
        /// Gets the set of bindings that are written by this operation.
        /// </summary>
        public IReadOnlySet<Binding> Writes => _context is null ? ReadOnlySet<Binding>.Empty : _context.Writes;

        /// <summary>
        /// Restores the previous tracking context.
        /// </summary>
        public void Dispose()
        {
            _context?.Owner.ReleaseTrackingContext(_context);
        }
    }

    private sealed class TrackingContext
    {
        private readonly HashSet<Binding> _reads = new(BindingReferenceComparer.Instance);
        private readonly HashSet<Binding> _writes = new(BindingReferenceComparer.Instance);

        // The reads of elements that were not attached, also part of _reads.
        private HashSet<Binding>? _unattachedReads;

        // The existing visuals that this scope has stored in what it has created, with the property that holds each of them.
        private List<(object Visual, Binding Property)>? _placements;

        // Set when this scope creates its first element.
        private CreationScope _creationScope;

        // The writes that made a read of this scope out of date.
        private Dictionary<Binding, MissedWrite>? _missedWrites;

        private int _readSuppressions;

        public TrackingContext(BindingManager owner)
        {
            Owner = owner;
        }

        public BindingManager Owner { get; }

        public TrackingContext? Next { get; set; }

        public string? Name { get; set; }

        /// <summary>Gets or sets the visual whose phase this scope tracks, or <see langword="null"/> for any other scope.</summary>
        public Visual? Visual { get; set; }

        public TerminalApp.DependencyKind Phase { get; set; }

        /// <summary>Gets a number that changes when this context, which is used again, starts to serve another scope.</summary>
        public int Generation { get; private set; }

        public bool AreReadsSuppressed => _readSuppressions != 0;

        public IReadOnlySet<Binding> Reads => _reads;

        public IReadOnlySet<Binding> Writes => _writes;

        public string Description => Visual is null ? Name ?? "unnamed" : DiagnosticText.Describe(Phase, Visual);

        public void Reset()
        {
            Name = null;
            Visual = null;
            Next = null;
            _reads.Clear();
            _writes.Clear();
            _unattachedReads?.Clear();
            _placements?.Clear();
            _creationScope = default;
            _missedWrites?.Clear();
            _readSuppressions = 0;
            Generation++;
        }

        public void SuppressReads() => _readSuppressions++;

        public void ResumeReads()
        {
            if (_readSuppressions > 0)
            {
                _readSuppressions--;
            }
        }

        public long GetRunStamp(out bool hasOnlyMissedLists)
        {
            var stamp = Owner._clock;
            hasOnlyMissedLists = _missedWrites is { Count: > 0 };
            if (hasOnlyMissedLists)
            {
                foreach (var write in _missedWrites!.Values)
                {
                    stamp = Math.Min(stamp, write.ClockBefore);
                    hasOnlyMissedLists &= write.IsList;
                }
            }

            return stamp;
        }

        public bool IsReadHereOrOutside(Binding binding)
        {
            for (var context = this; context is not null; context = context.Next)
            {
                if (context._reads.Contains(binding))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Records a write that no rule forbids, such as the change of a list or of an element that is not attached, for this scope
        /// and the outer ones that have read the old value. Their run is out of date from its start.
        /// </summary>
        public void MarkMissedWrite(Binding binding, bool isList = false)
        {
            for (var context = this; context is not null; context = context.Next)
            {
                if (context._reads.Contains(binding))
                {
                    (context._missedWrites ??= new(BindingReferenceComparer.Instance)).TryAdd(binding, new MissedWrite(Owner._clock, isList));
                }
            }
        }

        /// <summary>
        /// Records a read of an element that is not attached, unless this scope has created the element.
        /// </summary>
        /// <returns><see langword="true"/> when this scope depends on the element.</returns>
        public bool RegisterReadOfUnattached(object owner, BindingAccessor accessor)
        {
            if (_creationScope.HasCreated(owner))
            {
                return false;
            }

            var binding = new Binding(owner, accessor);
            if (_reads.Add(binding))
            {
                (_unattachedReads ??= new(BindingReferenceComparer.Instance)).Add(binding);
            }
            else if (accessor.AllowReadThenWrite)
            {
                _missedWrites?.Remove(binding);
            }

            return true;
        }

        public CreationScope GetCreationScope()
        {
            if (_creationScope.IsNone)
            {
                _creationScope = CreationScope.Create();
            }

            return _creationScope;
        }

        /// <summary>
        /// Records that this scope stores a visual in a property, whose owner may give it a parent only later.
        /// </summary>
        public void RegisterPlacement(Binding property, object visual)
        {
            if (_creationScope.HasCreated(property.Owner) && !_creationScope.HasCreated(visual))
            {
                (_placements ??= []).Add((visual, property));
            }
        }

        public RunProducts? GetProducts()
        {
            if (_creationScope.IsNone || _unattachedReads is not { Count: > 0 })
            {
                return null;
            }

            return new RunProducts(
                _creationScope,
                new HashSet<Binding>(_unattachedReads, BindingReferenceComparer.Instance),
                _placements is { Count: > 0 } ? _placements.ConvertAll(static placement => new VisualPlacement(placement.Visual, placement.Property)).ToArray() : []);
        }

        private bool WasUnattachedWhenRead(Binding binding)
            => _unattachedReads is { Count: > 0 } && _unattachedReads.Contains(binding);

        // Not inlined on purpose: inlined (with the HashSet lookups) into a caller that already inlined BindingManager.RegisterRead,
        // the JIT ran out of inlining budget and called the comparer's GetHashCode through a stack copy of the Binding (~2.5x slower
        // tracked reads). Out of line, it compiles the same way for every caller, with the comparer inlined.
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void RegisterRead(object owner, BindingAccessor accessor)
        {
            var binding = new Binding(owner, accessor);
            // A value that this scope has written is its own, unless the property says that a run may correct it: then the run
            // depends on it like on any other value.
            if ((!accessor.AllowReadThenWrite && _writes.Contains(binding)) || _reads.Add(binding))
            {
                return;
            }

            if (accessor.AllowReadThenWrite)
            {
                // This scope goes on with the value that it, or an inner scope, has written.
                _missedWrites?.Remove(binding);
            }

            if (_unattachedReads is { Count: > 0 })
            {
                // Read before and after it was attached: this scope depends on it as on any attached element.
                _unattachedReads.Remove(binding);
            }
        }

        /// <summary>
        /// Checks that this scope may write a value.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// This scope or an outer one has read the value, and the property does not allow that.
        /// </exception>
        public void VerifyWrite(Binding binding)
        {
            if (binding.Accessor.AllowReadThenWrite)
            {
                return;
            }

            for (var context = this; context is not null; context = context.Next)
            {
                if (!context._reads.Contains(binding))
                {
                    continue;
                }

                // An element that was not attached when it was read may have been attached since, and is set up now.
                if (context.WasUnattachedWhenRead(binding))
                {
                    continue;
                }

                if (ReferenceEquals(context, this))
                {
                    throw new InvalidOperationException($"Cannot read and then write `{DiagnosticText.Describe(binding)}` within a same tracking context `{Description}`");
                }

                if (Owner.EnableDependencyLoopCheck)
                {
                    throw new InvalidOperationException($"Dependency loop detected: `{Description}` writes `{DiagnosticText.Describe(binding)}`, which was already read in the upper tracking context `{context.Description}`");
                }
            }
        }

        public void RegisterWrite(Binding binding)
        {
            MarkMissedWrite(binding);
            _writes.Add(binding);
        }

        /// <param name="ClockBefore">The value of <see cref="Clock"/> before the write.</param>
        /// <param name="IsList">Whether the items of a list have changed.</param>
        private readonly record struct MissedWrite(long ClockBefore, bool IsList);
    }

    private abstract class BoundValueSubscription
    {
        public abstract bool IsAlive { get; }

        public abstract BoundTarget Target { get; }

        public abstract bool Matches(object targetOwner, BindingAccessor targetAccessor);

        public abstract bool TryApply(object sourceOwner);
    }

    private sealed class BoundValueSubscription<T> : BoundValueSubscription
    {
        private readonly WeakReference<object> _targetOwner;
        private readonly BindingAccessor<T> _targetAccessor;
        private readonly Func<object, T> _getSourceValue;
        private readonly Action<object, T> _applyValue;

        public BoundValueSubscription(object targetOwner, BindingAccessor<T> targetAccessor, Func<object, T> getSourceValue, Action<object, T> applyValue)
        {
            _targetOwner = new WeakReference<object>(targetOwner);
            _targetAccessor = targetAccessor;
            _getSourceValue = getSourceValue;
            _applyValue = applyValue;
        }

        public override bool IsAlive => _targetOwner.TryGetTarget(out _);

        public override BoundTarget Target => new(_targetOwner.TryGetTarget(out var owner) ? owner : null, _targetAccessor);

        public override bool Matches(object targetOwner, BindingAccessor targetAccessor)
        {
            if (!_targetOwner.TryGetTarget(out var currentTargetOwner))
            {
                return false;
            }

            return ReferenceEquals(currentTargetOwner, targetOwner) && ReferenceEquals(_targetAccessor, targetAccessor);
        }

        public override bool TryApply(object sourceOwner)
        {
            if (!_targetOwner.TryGetTarget(out var targetOwner))
            {
                return false;
            }

            var manager = Current;
            T value;
            using (manager.SuppressReadTracking())
            {
                value = _getSourceValue(sourceOwner);
            }

            var (outerOwner, outerAccessor) = (manager._synchronizedOwner, manager._synchronizedAccessor);
            (manager._synchronizedOwner, manager._synchronizedAccessor) = (targetOwner, _targetAccessor);
            try
            {
                _applyValue(targetOwner, value);
            }
            finally
            {
                (manager._synchronizedOwner, manager._synchronizedAccessor) = (outerOwner, outerAccessor);
            }

            return true;
        }
    }

    /// <param name="Owner">The owner of a bound value, or <see langword="null"/> when it does not exist anymore.</param>
    /// <param name="Accessor">The accessor of the bound value.</param>
    private readonly record struct BoundTarget(object? Owner, BindingAccessor Accessor);

    private sealed class SourceOwnerSubscriptions
    {
        // Shared by all threads (see _boundSubscriptions): guard the dictionary and its lists, but apply values outside the lock.
        private readonly Lock _lock = new();
        private readonly Dictionary<BindingAccessor, List<BoundValueSubscription>> _subscriptionsByAccessor = new();

        public void Add(BindingAccessor accessor, BoundValueSubscription subscription)
        {
            ArgumentNullException.ThrowIfNull(accessor);
            ArgumentNullException.ThrowIfNull(subscription);

            lock (_lock)
            {
                if (!_subscriptionsByAccessor.TryGetValue(accessor, out var subscriptions))
                {
                    subscriptions = [];
                    _subscriptionsByAccessor.Add(accessor, subscriptions);
                }

                subscriptions.Add(subscription);
            }
        }

        public void Remove(BindingAccessor accessor, object targetOwner, BindingAccessor targetAccessor)
        {
            ArgumentNullException.ThrowIfNull(accessor);
            ArgumentNullException.ThrowIfNull(targetOwner);
            ArgumentNullException.ThrowIfNull(targetAccessor);

            lock (_lock)
            {
                if (!_subscriptionsByAccessor.TryGetValue(accessor, out var subscriptions))
                {
                    return;
                }

                CleanupSubscriptions(subscriptions, static (subscription, state) =>
                {
                    var (owner, accessor) = ((object Owner, BindingAccessor Accessor))state;
                    return !subscription.IsAlive || subscription.Matches(owner, accessor);
                }, (targetOwner, targetAccessor));

                if (subscriptions.Count == 0)
                {
                    _subscriptionsByAccessor.Remove(accessor);
                }
            }
        }

        /// <summary>
        /// Gets a target that is bound to a property. The targets are numbered from 0.
        /// </summary>
        /// <returns><see langword="false"/> when there is no such target.</returns>
        public bool TryGetTarget(BindingAccessor accessor, int index, out BoundTarget target)
        {
            lock (_lock)
            {
                if (_subscriptionsByAccessor.TryGetValue(accessor, out var subscriptions) && index < subscriptions.Count)
                {
                    target = subscriptions[index].Target;
                    return true;
                }
            }

            target = default;
            return false;
        }

        public void Propagate(Binding binding)
        {
            BoundValueSubscription[] snapshot;
            lock (_lock)
            {
                if (!_subscriptionsByAccessor.TryGetValue(binding.Accessor, out var subscriptions) || subscriptions.Count == 0)
                {
                    return;
                }

                snapshot = subscriptions.ToArray();
            }

            var requiresCleanup = false;

            foreach (var subscription in snapshot)
            {
                requiresCleanup |= !subscription.TryApply(binding.Owner);
            }

            if (!requiresCleanup)
            {
                return;
            }

            lock (_lock)
            {
                if (!_subscriptionsByAccessor.TryGetValue(binding.Accessor, out var subscriptions))
                {
                    return;
                }

                CleanupSubscriptions<object?>(subscriptions, static (subscription, _) => !subscription.IsAlive, null);
                if (subscriptions.Count == 0)
                {
                    _subscriptionsByAccessor.Remove(binding.Accessor);
                }
            }
        }

        private static void CleanupSubscriptions<TState>(
            List<BoundValueSubscription> subscriptions,
            Func<BoundValueSubscription, TState, bool> shouldRemove,
            TState state)
        {
            for (var i = subscriptions.Count - 1; i >= 0; i--)
            {
                if (shouldRemove(subscriptions[i], state))
                {
                    subscriptions.RemoveAt(i);
                }
            }
        }
    }
}
