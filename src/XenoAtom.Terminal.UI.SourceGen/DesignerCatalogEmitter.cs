// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace XenoAtom.Terminal.UI.SourceGen;

internal static class DesignerCatalogEmitter
{
    private static readonly SymbolDisplayFormat Qualified = SymbolDisplayFormat.FullyQualifiedFormat;

    public static string? Build(Compilation compilation, System.Threading.CancellationToken cancellationToken)
    {
        if (compilation.AssemblyName != "XenoAtom.Terminal.UI"
            || compilation.GetTypeByMetadataName("XenoAtom.Terminal.UI.Visual") is not { } visual)
        {
            return null;
        }

        var controls = compilation.GlobalNamespace.GetNamespaceMembers().Single(n => n.Name == "XenoAtom")
            .GetNamespaceMembers().Single(n => n.Name == "Terminal")
            .GetNamespaceMembers().Single(n => n.Name == "UI")
            .GetNamespaceMembers().Single(n => n.Name == "Controls");
        var types = new List<INamedTypeSymbol> { visual };
        foreach (var type in controls.GetTypeMembers().OrderBy(t => t.Name, System.StringComparer.Ordinal))
        {
            if (type.IsAbstract || type.DeclaredAccessibility != Accessibility.Public ||
                !CanUse(type) || !Inherits(type, visual))
            {
                continue;
            }

            if (type.Arity == 0)
            {
                types.Add(type);
            }
            else if (type.Arity == 1)
            {
                switch (type.Name)
                {
                    case "EnumSelect":
                        foreach (var enumeration in Enums(compilation.Assembly.GlobalNamespace))
                        {
                            types.Add(type.Construct(enumeration));
                        }
                        foreach (var name in new[] { "System.DayOfWeek", "System.ConsoleColor" })
                        {
                            if (compilation.GetTypeByMetadataName(name) is { } systemEnum)
                            {
                                types.Add(type.Construct(systemEnum));
                            }
                        }
                        break;
                    case "NumberBox" or "Slider":
                        types.Add(type.Construct(compilation.GetSpecialType(SpecialType.System_Double)));
                        break;
                    case "DataPresenter":
                        types.Add(type.Construct(compilation.GetSpecialType(SpecialType.System_Object)));
                        break;
                    case "Select" or "ListBox" or "OptionList" or "RadioButtonList" or "SelectionList":
                        types.Add(type.Construct(compilation.GetSpecialType(SpecialType.System_String)));
                        break;
                }
            }
        }

        var source = new StringBuilder("#nullable enable\nnamespace XenoAtom.Terminal.UI.Design;\n\npublic static partial class DesignerControlCatalog\n{\n");
        source.AppendLine("    private static partial DesignerControl? FindGenerated(global::System.Type type)");
        source.AppendLine("    {");
        for (var index = 0; index < types.Count; index++)
        {
            source.Append("        if (type == typeof(").Append(types[index].ToDisplayString(Qualified))
                .Append(")) return Entry").Append(index).AppendLine(".Value;");
        }
        source.AppendLine("        return null;").AppendLine("    }");

        for (var index = 0; index < types.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            EmitDescriptor(source, types[index], visual, index);
        }
        source.AppendLine("}");
        return source.ToString();
    }

    private static void EmitDescriptor(StringBuilder source, INamedTypeSymbol type, INamedTypeSymbol visual, int index)
    {
        var name = type.ToDisplayString(Qualified);
        var properties = Properties(type).ToArray();
        source.Append("    private static class Entry").Append(index).AppendLine().AppendLine("    {");
        source.Append("        internal static readonly DesignerControl Value = new(typeof(").Append(name).AppendLine("),");
        if (!type.IsAbstract && type.InstanceConstructors.Any(c => c.DeclaredAccessibility == Accessibility.Public && c.Parameters.Length == 0 &&
            !type.GetMembers().OfType<IPropertySymbol>().Any(p => p.IsRequired)))
        {
            source.Append("            static () => new ").Append(name).AppendLine("(),");
        }
        else
        {
            source.AppendLine("            null,");
        }

        source.AppendLine("            global::System.Array.AsReadOnly(new DesignerProperty[]");
        source.AppendLine("            {");
        foreach (var prop in properties.Where(p => p.SetMethod?.DeclaredAccessibility == Accessibility.Public &&
            p.SetMethod.IsInitOnly == false && IsDataType(p.Type)))
        {
            var valueType = prop.Type.ToDisplayString(Qualified.WithMiscellaneousOptions(
                Qualified.MiscellaneousOptions | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier));
            source.Append("                new(\"").Append(prop.Name)
                .Append("\", typeof(").Append(prop.Type.ToDisplayString(Qualified)).Append("), static v => ((")
                .Append(name).Append(")v).@").Append(prop.Name)
                .Append(", static (v, value) => ((").Append(name).Append(")v).@").Append(prop.Name)
                .Append(" = (").Append(valueType).AppendLine(")value!),");
        }
        source.Append("            })");
        var children = properties.FirstOrDefault(p => p.Name == "Children" &&
            p.Type.AllInterfaces.Any(i => i.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_ICollection_T &&
                SymbolEqualityComparer.Default.Equals(i.TypeArguments[0], visual)));
        var content = properties.FirstOrDefault(p => p.Name == "Content" && p.SetMethod?.DeclaredAccessibility == Accessibility.Public &&
            SymbolEqualityComparer.Default.Equals(p.Type, visual));
        if (children is not null)
        {
            source.Append(", \"Children\", static (v, child) => ((global::System.Collections.Generic.ICollection<global::XenoAtom.Terminal.UI.Visual>)((")
                .Append(name).Append(")v).Children).Add(child)");
        }
        else if (content is not null)
        {
            source.Append(", \"Content\", static (v, child) => ((").Append(name).Append(")v).Content = child");
        }
        source.Append(')');
        var namedSlots = properties.Where(p => p.SetMethod?.DeclaredAccessibility == Accessibility.Public &&
            p.SetMethod.IsInitOnly == false && SymbolEqualityComparer.Default.Equals(p.Type, visual) &&
            IsNamedChildSlot(type.Name, p.Name)).ToArray();
        if (namedSlots.Length != 0)
        {
            source.AppendLine().AppendLine("        {")
                .AppendLine("            NamedSlots = global::System.Array.AsReadOnly(new DesignerChildSlot[]")
                .AppendLine("            {");
            foreach (var slot in namedSlots)
            {
                source.Append("                new(\"").Append(slot.Name).Append("\", static (v, child) => ((")
                    .Append(name).Append(")v).@").Append(slot.Name).Append(" = child");
                if (slot.NullableAnnotation != NullableAnnotation.Annotated)
                {
                    source.Append(" ?? throw new global::System.ArgumentNullException(nameof(child))");
                }
                source.AppendLine("),");
            }
            source.AppendLine("            })").Append("        }");
        }
        source.AppendLine(";").AppendLine("    }");
    }

    private static IEnumerable<IPropertySymbol> Properties(INamedTypeSymbol type)
    {
        var names = new HashSet<string>(System.StringComparer.Ordinal);
        for (var current = type; current is not null; current = current.BaseType)
        {
            foreach (var property in current.GetMembers().OfType<IPropertySymbol>().OrderBy(p => p.Name, System.StringComparer.Ordinal))
            {
                if (!property.IsStatic && !property.IsIndexer && property.GetMethod?.DeclaredAccessibility == Accessibility.Public &&
                    names.Add(property.Name) && CanUse(property))
                {
                    yield return property;
                }
            }
        }
    }

    private static bool IsNamedChildSlot(string type, string property) => (type, property) switch
    {
        (_, "Content") => true,
        ("DockLayout", "Top" or "Bottom") => true,
        ("Header" or "Footer", "Left" or "Center" or "Right") => true,
        ("StatusBar", "LeftText" or "RightText") => true,
        ("Collapsible", "Header") => true,
        ("Toast" or "Dialog", "Title") => true,
        ("Dialog" or "Group", "TopLeftText" or "TopRightText" or "BottomLeftText" or "BottomRightText") => true,
        ("Spinner", "Label") => true,
        ("TooltipHost", "TooltipContent") => true,
        _ => false
    };

    private static bool IsDataType(ITypeSymbol type)
    {
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
        {
            type = nullable.TypeArguments[0];
        }
        return type.TypeKind == TypeKind.Enum || type.SpecialType is SpecialType.System_Object or SpecialType.System_String
            or SpecialType.System_Boolean or SpecialType.System_Int32 or SpecialType.System_Int64
            or SpecialType.System_Single or SpecialType.System_Double or SpecialType.System_Decimal
            || type.ToDisplayString() is "System.TimeSpan" or "XenoAtom.Terminal.UI.Color"
                or "XenoAtom.Terminal.UI.Geometry.Thickness" or "XenoAtom.Terminal.UI.Controls.ValidationMessage";
    }

    private static bool CanUse(ISymbol symbol) =>
        !symbol.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "System.ObsoleteAttribute");

    private static bool Inherits(INamedTypeSymbol type, INamedTypeSymbol visual)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, visual)) return true;
        }
        return false;
    }

    private static IEnumerable<INamedTypeSymbol> Enums(INamespaceSymbol ns) =>
        ns.GetTypeMembers().Where(t => t.TypeKind == TypeKind.Enum && t.DeclaredAccessibility == Accessibility.Public && CanUse(t))
            .Concat(ns.GetNamespaceMembers().OrderBy(n => n.Name, System.StringComparer.Ordinal).SelectMany(Enums));
}
