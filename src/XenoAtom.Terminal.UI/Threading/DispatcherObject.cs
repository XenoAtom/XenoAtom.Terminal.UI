// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Terminal.UI.Threading;

/// <summary>
/// Base type for objects that are associated with the UI dispatcher thread.
/// </summary>
/// <remarks>
/// Thread affinity follows ownership, not construction: an object belongs to the dispatcher of the <see cref="TerminalApp"/>
/// that uses it. A <see cref="Visual"/> is owned by the app it is attached to, a <see cref="TerminalApp"/> by the thread it runs on,
/// and other objects (for example <see cref="State{T}"/>, or a <see cref="Visual"/> that is not attached) by the running app that
/// first reads them while tracking dependencies.
/// A visual that is not attached, or no longer, belongs to an app only as long as something in the app depends on it.
/// An object without a running owner can be accessed from any thread, so a tree can be built on one thread and run on another.
/// </remarks>
public abstract class DispatcherObject : ITrackedElement
{
    private readonly CreationScope _createdIn = CreationScope.Current;

    // Owner marker for visual elements that are not visuals (ProgressTask, BarChartItem, BreakdownSegment): they follow the app
    // of their owner visual, resolved through IVisualElement.App on the slow path. Its thread id never matches a managed thread.
    private static readonly Dispatcher.Ownership VisualElementOwner = new(Dispatcher.CreateUnbound());
    private static readonly Dispatcher InactiveAppDispatcher = Dispatcher.CreateUnbound();

    private readonly bool _followsOwnerVisual;
    private Dispatcher.Ownership? _dispatcher;
    private int _outsideReaders;

    /// <summary>
    /// Initializes a new instance of the <see cref="DispatcherObject"/> class.
    /// </summary>
    protected DispatcherObject()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DispatcherObject"/> class for a visual element that is not a <see cref="Visual"/>
    /// (for example <see cref="Controls.ProgressTask"/>) and follows the app of its owner visual through <see cref="IVisualElement.App"/>.
    /// </summary>
    /// <param name="followsOwnerVisual">Must be <see langword="true"/>; the object resolves its dispatcher through <see cref="IVisualElement.App"/>.</param>
    private protected DispatcherObject(bool followsOwnerVisual)
    {
        _followsOwnerVisual = followsOwnerVisual;
        _dispatcher = Unowned;
    }

    /// <summary>
    /// Gets the dispatcher this object is associated with.
    /// </summary>
    /// <remarks>
    /// Returns the dispatcher of the owning app (for a <see cref="TerminalApp"/>, its own dispatcher while it runs).
    /// A <see cref="TerminalApp"/> that is not running returns an unbound dispatcher, which rejects posted work.
    /// Other objects without an owner return <see cref="Threading.Dispatcher.Current"/>, the dispatcher of the calling thread.
    /// </remarks>
    public Dispatcher Dispatcher
    {
        get
        {
            var dispatcher = OwnerDispatcher;
            if (ReferenceEquals(dispatcher, VisualElementOwner.Dispatcher))
            {
                dispatcher = GetVisualElementDispatcher();
            }

            return dispatcher ?? (this is TerminalApp ? InactiveAppDispatcher : Dispatcher.Current);
        }
    }

    /// <summary>
    /// Gets the active owner of this object (a marker for visual elements that follow the app of their owner visual).
    /// </summary>
    internal Dispatcher? OwnerDispatcher
    {
        get
        {
            var ownership = _dispatcher;
            if (ownership is null)
            {
                return null;
            }

            if (!ReferenceEquals(ownership, VisualElementOwner) && !ownership.IsRunning)
            {
                Interlocked.CompareExchange(ref _dispatcher, Unowned, ownership);
                return Unowned?.Dispatcher;
            }

            return ownership.Dispatcher;
        }
    }

    /// <summary>
    /// Gets a value indicating whether a run has read this object before it was attached.
    /// </summary>
    internal bool HasBeenReadUnattached { get; private set; }

    /// <summary>
    /// Gets a value indicating whether a visual that is not part of the same tree depends on this object.
    /// </summary>
    internal bool HasOutsideReaders => _outsideReaders != 0;

    /// <summary>
    /// Gets or sets a value indicating whether another value has been bound to one of this object.
    /// </summary>
    internal bool IsBindingSource { get; set; }

    private Dispatcher.Ownership? Unowned => _followsOwnerVisual ? VisualElementOwner : null;

    /// <summary>
    /// Checks whether the current thread has access to this object.
    /// </summary>
    /// <returns><see langword="true"/> if the object has no running owner or the caller runs on the owner's thread; otherwise <see langword="false"/>.</returns>
    public bool CheckAccess()
    {
        var dispatcher = _dispatcher;
        return dispatcher is null || dispatcher.ThreadId == Environment.CurrentManagedThreadId || CheckAccessFromOtherThread(dispatcher);
    }

    /// <summary>
    /// Verifies that the current thread has access to this object.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when the object is owned by a running app on another thread.</exception>
    public void VerifyAccess()
    {
        if (!CheckAccess())
        {
            Dispatcher.ThrowInvalidThreadAccess();
        }
    }

    CreationScope ITrackedElement.CreatedIn => _createdIn;

    internal void SetDispatcher(Dispatcher? dispatcher) => _dispatcher = dispatcher?.CurrentOwnership;

    internal void ClearDispatcher() => _dispatcher = null;

    internal void TryAcquireDispatcher(Dispatcher dispatcher)
    {
        var ownership = dispatcher.CurrentOwnership ?? throw new InvalidOperationException(Dispatcher.NotRunningMessage);
        Interlocked.CompareExchange(ref _dispatcher, ownership, Unowned);
        // Another running app may have won the first-read race after RegisterRead checked access.
        VerifyAccess();
    }

    /// <summary>
    /// Records that the run of the calling thread has read this object, which is not attached.
    /// </summary>
    /// <param name="isReaderAttached">Whether the app of the calling thread follows that run, and thus this object.</param>
    internal void AddReadUnattached(bool isReaderAttached)
    {
        HasBeenReadUnattached = true;
        if (isReaderAttached)
        {
            AcquireCurrentDispatcher();
        }
    }

    /// <summary>
    /// Records that a visual of the calling thread that is not part of the same tree depends on this object. The object belongs to
    /// the app of that visual until <see cref="RemoveOutsideReader"/>, attached or not, so that no other thread changes it unnoticed.
    /// </summary>
    internal void AddOutsideReader()
    {
        _outsideReaders++;
        AcquireCurrentDispatcher();
    }

    /// <summary>
    /// Records that such a visual no longer depends on this object. After the last one, the object is free again when it is not attached.
    /// </summary>
    internal void RemoveOutsideReader()
    {
        // An item of a control always follows the control again.
        var isFree = _followsOwnerVisual || this is not IVisualElement { App: not null };
        if (--_outsideReaders == 0 && isFree && Dispatcher.Current.CurrentOwnership is { } ownership)
        {
            Interlocked.CompareExchange(ref _dispatcher, Unowned, ownership);
        }
    }

    private void AcquireCurrentDispatcher()
    {
        var dispatcher = Dispatcher.Current;
        if (dispatcher.IsRunning && !ReferenceEquals(_dispatcher, dispatcher.CurrentOwnership))
        {
            // Forgets an app that has stopped, so that this one can take its place.
            _ = OwnerDispatcher;
            TryAcquireDispatcher(dispatcher);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool CheckAccessFromOtherThread(Dispatcher.Ownership dispatcher)
    {
        if (ReferenceEquals(dispatcher, VisualElementOwner))
        {
            var owner = GetVisualElementDispatcher();
            return owner is null || owner.ThreadId == Environment.CurrentManagedThreadId || !owner.IsRunning;
        }

        if (dispatcher.IsRunning)
        {
            return false;
        }

        // The owning app is no longer running: drop the stale owner so that the next app using this object can acquire it.
        Interlocked.CompareExchange(ref _dispatcher, Unowned, dispatcher);
        return !_followsOwnerVisual || CheckAccessFromOtherThread(VisualElementOwner);
    }

    private Dispatcher? GetVisualElementDispatcher() => (this as IVisualElement)?.App?.OwnerDispatcher;
}

