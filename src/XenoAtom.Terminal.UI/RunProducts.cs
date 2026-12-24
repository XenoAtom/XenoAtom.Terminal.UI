// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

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
/// <param name="placedElements">The elements that the run has stored in a property or a list of what it has created.</param>
internal sealed class RunProducts(CreationScope scope, HashSet<Binding> unattachedReads, HashSet<object>? placedElements)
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

        for (var element = binding.Owner as ITrackedElement; element is not null; element = element.Container)
        {
            if (scope.HasCreated(element) || (placedElements?.Contains(element) == true && !HasLeft(element)))
            {
                return true;
            }
        }

        return false;
    }

    // One that has yet to be attached is where the run has put it.
    private static bool HasLeft(ITrackedElement element) => element is Visual { HasBeenAttached: true, Parent: null };
}
