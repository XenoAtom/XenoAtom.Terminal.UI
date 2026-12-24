// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Terminal.UI;

/// <summary>
/// Names properties, visuals and their phases in messages for a developer.
/// </summary>
internal static class DiagnosticText
{
    /// <summary>
    /// Describes a property of an object, such as <c>TextBlock.Text</c>.
    /// </summary>
    public static string Describe(Binding binding)
        => binding.Owner is LayoutTrigger trigger
            ? $"{nameof(LayoutTrigger)} {trigger.Name}"
            : $"{GetName(binding.Owner)}.{binding.Accessor.Name}";

    /// <summary>
    /// Describes a phase of a visual, such as <c>Measure of TextBlock</c>.
    /// </summary>
    public static string Describe(TerminalApp.DependencyKind phase, Visual visual) => $"{phase} of {GetName(visual)}";

    /// <summary>
    /// Gets the name of the type of an object as it is written in C#, such as <c>State&lt;Int32&gt;</c>.
    /// </summary>
    public static string GetName(object value) => GetName(value.GetType());

    private static string GetName(Type type)
    {
        var name = type.Name;
        var arityIndex = name.IndexOf('`');
        if (arityIndex < 0 || !type.IsGenericType)
        {
            return name;
        }

        // The arguments of the containing types come first.
        var arguments = type.GetGenericArguments();
        var arity = int.Parse(name.AsSpan(arityIndex + 1), global::System.Globalization.CultureInfo.InvariantCulture);
        return $"{name.AsSpan(0, arityIndex)}<{string.Join(", ", arguments[^arity..].Select(GetName))}>";
    }
}
