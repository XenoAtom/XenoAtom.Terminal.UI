// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Terminal.UI.Threading;

namespace XenoAtom.Terminal.UI;

/// <summary>
/// What a run has created, together with what it has read of elements that were not attached yet.
/// </summary>
/// <remarks>
/// The run does not depend on such an element once it is part of what the run has created: to run again would place it a second time.
/// This is decided when the element changes and not when the run ends, because a control can attach its content later.
/// </remarks>
/// <param name="scope">The scope of the run.</param>
/// <param name="unattachedReads">What the run has read of elements that were not attached.</param>
/// <param name="placements">Where the run has put visuals that it has not created.</param>
internal sealed class RunProducts(CreationScope scope, HashSet<Binding> unattachedReads, VisualPlacement[] placements)
{
    /// <summary>
    /// Gets a value indicating whether the owner of a value that the run has read is now part of what the run has created.
    /// </summary>
    public bool Contains(Binding binding)
    {
        if (!unattachedReads.Contains(binding))
        {
            return false;
        }

        foreach (var element in (binding.Owner as ITrackedElement).WithContainers())
        {
            if (scope.HasCreated(element) || IsPlaced(element))
            {
                return true;
            }
        }

        return false;
    }

    private bool IsPlaced(object element)
    {
        foreach (var placement in placements)
        {
            if (placement.Holds(element))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// A visual that a run has stored in a property of what it has created. It may have no parent there, such as the content of a tab page
/// that is not selected.
/// </summary>
internal readonly struct VisualPlacement(object visual, Binding property)
{
    // The run may have thrown both of them away.
    private readonly WeakReference<object> _visual = new(visual);
    private readonly WeakReference<object> _owner = new(property.Owner);
    private readonly BindingAccessor _accessor = property.Accessor;

    /// <summary>
    /// Gets a value indicating whether this is the place of an element, and the element is still there.
    /// </summary>
    public bool Holds(object element)
    {
        if (!_visual.TryGetTarget(out var visual) || !ReferenceEquals(visual, element)
            || !_owner.TryGetTarget(out var owner) || owner is not ITrackedElement { IsInPlace: true })
        {
            return false;
        }

        // An owner that has moved to an app on another thread has left without the element, which would have moved with it.
        if (owner is DispatcherObject dispatcherObject && !dispatcherObject.CheckAccess())
        {
            return false;
        }

        using var _ = BindingManager.Current.SuppressReadTracking();
        return ReferenceEquals(_accessor.GetValueAsObject(owner), element);
    }
}
