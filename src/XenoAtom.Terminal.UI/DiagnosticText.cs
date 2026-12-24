// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Globalization;

namespace XenoAtom.Terminal.UI;

/// <summary>
/// Names properties, visuals and their phases in messages for a developer.
/// </summary>
internal static class DiagnosticText
{
    /// <summary>
    /// Describes a property of an object, such as <c>TextBlock.Text</c>.
    /// </summary>
    public static string Describe(Binding binding) => $"{GetName(binding.Owner)}.{binding.Accessor.Name}";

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
        if (type.IsArray)
        {
            return $"{GetName(type.GetElementType()!)}[{new string(',', type.GetArrayRank() - 1)}]";
        }

        // A compiler ends the name of a generic type with the number of its own arguments. The runtime accepts other names.
        var name = type.Name;
        var arityIndex = name.IndexOf('`');
        var arguments = type.GetGenericArguments();
        if (arityIndex < 0
            || !int.TryParse(name.AsSpan(arityIndex + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var arity)
            || arity < 1
            || arity > arguments.Length)
        {
            return name;
        }

        // The arguments of the containing types come first.
        return $"{name.AsSpan(0, arityIndex)}<{string.Join(", ", arguments[^arity..].Select(GetName))}>";
    }
}
