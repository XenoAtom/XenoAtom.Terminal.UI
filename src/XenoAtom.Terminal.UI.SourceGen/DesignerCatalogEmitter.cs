// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace XenoAtom.Terminal.UI.SourceGen;

internal static class DesignerCatalogEmitter
{
    private static readonly SymbolDisplayFormat Qualified = SymbolDisplayFormat.FullyQualifiedFormat;

    internal readonly record struct Entry(string Type, string Source, bool MissingRegistration = false);

    private static readonly DiagnosticDescriptor MissingGenericRegistration = new(
        "XATUI009", "Missing designer generic registration",
        "The generic control '{0}' has no designer registration. Add a representative type argument in DesignerCatalogEmitter.DescribeType.", "XenoAtom.Terminal.UI.SourceGen",
        DiagnosticSeverity.Warning, isEnabledByDefault: true);

    public static ImmutableArray<Entry> Describe(Compilation compilation, System.Threading.CancellationToken cancellationToken)
    {
        if (compilation.AssemblyName != "XenoAtom.Terminal.UI" ||
            compilation.GetTypeByMetadataName("XenoAtom.Terminal.UI.Visual") is not { } visual)
        {
            return [];
        }

        var entries = ImmutableArray.CreateBuilder<Entry>();
        foreach (var type in GetTypes(compilation.Assembly.GlobalNamespace))
        {
            cancellationToken.ThrowIfCancellationRequested();
            entries.AddRange(DescribeType(compilation, type, visual));
        }
        return entries.ToImmutable();
    }

    private static IEnumerable<INamedTypeSymbol> GetTypes(INamespaceSymbol ns)
    {
        foreach (var type in ns.GetTypeMembers())
        {
            yield return type;
        }
        foreach (var child in ns.GetNamespaceMembers())
        {
            foreach (var type in GetTypes(child))
            {
                yield return type;
            }
        }
    }

    private static ImmutableArray<Entry> DescribeType(Compilation compilation, INamedTypeSymbol type, INamedTypeSymbol visual)
    {
        if (type.TypeKind == TypeKind.Enum)
        {
            return type.ContainingType is null && type.DeclaredAccessibility == Accessibility.Public && CanUse(type) &&
                compilation.GetTypeByMetadataName("XenoAtom.Terminal.UI.Controls.EnumSelect`1") is { } enumSelect
                ? [DescribeEntry(enumSelect.Construct(type), visual)]
                : [];
        }

        if (SymbolEqualityComparer.Default.Equals(type, visual))
        {
            return [DescribeEntry(visual, visual)];
        }

        if (type.ContainingType is not null || type.ContainingNamespace.ToDisplayString() != "XenoAtom.Terminal.UI.Controls" ||
            type.IsAbstract || type.DeclaredAccessibility != Accessibility.Public || !CanUse(type) || !TerminalUiGenerator.IsOrInheritsFrom(type, visual))
        {
            return [];
        }

        if (type.Arity == 0)
        {
            return [DescribeEntry(type, visual)];
        }

        if (type.Arity != 1)
        {
            return [new Entry(type.ToDisplayString(Qualified), string.Empty, true)];
        }

        if (type.Name == "EnumSelect")
        {
            var entries = ImmutableArray.CreateBuilder<Entry>();
            foreach (var name in new[] { "System.DayOfWeek", "System.ConsoleColor" })
            {
                if (compilation.GetTypeByMetadataName(name) is { } systemEnum)
                {
                    entries.Add(DescribeEntry(type.Construct(systemEnum), visual));
                }
            }

            return entries.ToImmutable();
        }

        // Register a representative closed type when introducing a new generic control.
        var argument = type.Name switch
        {
            "NumberBox" or "Slider" => SpecialType.System_Double,
            "DataPresenter" => SpecialType.System_Object,
            "Select" or "ListBox" or "OptionList" or "RadioButtonList" or "SelectionList" => SpecialType.System_String,
            _ => SpecialType.None
        };
        return argument == SpecialType.None
            ? [new Entry(type.ToDisplayString(Qualified), string.Empty, true)]
            : [DescribeEntry(type.Construct(compilation.GetSpecialType(argument)), visual)];
    }

    private static Entry DescribeEntry(INamedTypeSymbol type, INamedTypeSymbol visual)
    {
        var source = new StringBuilder();
        EmitDescriptor(source, type, visual);
        return new Entry(type.ToDisplayString(Qualified), source.ToString());
    }

    public static void Emit(SourceProductionContext context, ImmutableArray<Entry> entries)
    {
        if (entries.IsDefaultOrEmpty)
        {
            return;
        }

        foreach (var entry in entries.Where(entry => entry.MissingRegistration).Distinct())
        {
            context.ReportDiagnostic(Diagnostic.Create(MissingGenericRegistration, Location.None, entry.Type));
        }
        var types = entries.Where(entry => !entry.MissingRegistration).Distinct().OrderBy(entry => entry.Type, System.StringComparer.Ordinal).ToArray();
        var source = new StringBuilder("#nullable enable\nnamespace XenoAtom.Terminal.UI.Design;\n\npublic static partial class DesignerControlCatalog\n{\n");
        source.AppendLine("    private static partial DesignerControl? FindGenerated(global::System.Type type)");
        source.AppendLine("    {");
        for (var index = 0; index < types.Length; index++)
        {
            source.Append("        if (type == typeof(").Append(types[index].Type)
                .Append(")) return Entry").Append(index).AppendLine(".Value;");
        }
        source.AppendLine("        return null;").AppendLine("    }");

        for (var index = 0; index < types.Length; index++)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            source.Append("    private static class Entry").Append(index).AppendLine();
            source.Append(types[index].Source);
        }
        source.AppendLine("}");
        context.AddSource("DesignerControlCatalog.g.cs", SourceText.From(source.ToString(), Encoding.UTF8));
    }
    private static void EmitDescriptor(StringBuilder source, INamedTypeSymbol type, INamedTypeSymbol visual)
    {
        var name = type.ToDisplayString(Qualified);
        var properties = Properties(type).ToArray();
        source.AppendLine("    {");
        source.Append("        internal static readonly DesignerControl Value = new(typeof(").Append(name).AppendLine("),");
        if (!type.IsAbstract && type.InstanceConstructors.Any(c => c.DeclaredAccessibility == Accessibility.Public && c.Parameters.Length == 0 &&
            (!HasRequiredMembers(type) || c.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() == "System.Diagnostics.CodeAnalysis.SetsRequiredMembersAttribute"))))
        {
            source.Append("            static () => new ").Append(name).AppendLine("(),");
        }
        else
        {
            source.AppendLine("            null,");
        }

        source.AppendLine("            global::System.Array.AsReadOnly(new DesignerProperty[]");
        source.AppendLine("            {");
        var editableProperties = properties.Where(p => GetSetter(p) is { DeclaredAccessibility: Accessibility.Public, IsInitOnly: false } && IsDataType(p.Type)).ToArray();
        foreach (var prop in editableProperties)
        {
            source.Append("                new Property_").Append(prop.Name).AppendLine("(),");
        }
        source.Append("            })");
        var children = properties.FirstOrDefault(p => p.Name == "Children" &&
            p.Type is INamedTypeSymbol list && list.OriginalDefinition.ToDisplayString() == "XenoAtom.Terminal.UI.Collections.VisualList<T>" &&
            SymbolEqualityComparer.Default.Equals(list.TypeArguments[0], visual));
        var content = properties.FirstOrDefault(p => p.Name == "Content" && GetSetter(p) is { DeclaredAccessibility: Accessibility.Public, IsInitOnly: false } &&
            SymbolEqualityComparer.Default.Equals(p.Type, visual));
        if (children is not null)
        {
            source.Append(", \"Children\", static (v, child) => ((")
                .Append(children.ContainingType.ToDisplayString(Qualified)).Append(")v).Children.Add(child)");
        }
        else if (content is not null)
        {
            source.Append(", \"Content\", static (v, child) => ((").Append(name).Append(")v).Content = child");
        }
        source.Append(')');
        var namedSlots = properties.Where(p => GetSetter(p) is { DeclaredAccessibility: Accessibility.Public, IsInitOnly: false } && SymbolEqualityComparer.Default.Equals(p.Type, visual) &&
            IsNamedChildSlot(type, p)).ToArray();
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
        source.AppendLine(";");
        foreach (var prop in editableProperties)
        {
            var valueType = prop.Type.ToDisplayString(Qualified.WithMiscellaneousOptions(Qualified.MiscellaneousOptions | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier));
            var access = "((" + prop.ContainingType.ToDisplayString(Qualified) + ")visual).@" + prop.Name;
            var writeAccess = "((" + GetSetter(prop)!.ContainingType.ToDisplayString(Qualified) + ")visual).@" + prop.Name;
            source.AppendLine()
                .Append("        private sealed class Property_").Append(prop.Name)
                .Append("() : DesignerProperty<").Append(valueType).Append(">(\"").Append(prop.Name)
                .AppendLine("\")")
                .AppendLine("        {")
                .Append("            public override ").Append(valueType).Append(" GetTypedValue(Visual visual) => ").Append(access).AppendLine(";")
                .Append("            public override void SetTypedValue(Visual visual, ").Append(valueType).Append(" value) => ").Append(writeAccess).AppendLine(" = value;")
                .AppendLine("        }");
        }
        source.AppendLine("    }");
    }

    private static bool HasRequiredMembers(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current.GetMembers().Any(member => member is IPropertySymbol { IsRequired: true } or IFieldSymbol { IsRequired: true }))
            {
                return true;
            }
        }
        return false;
    }

    private static IMethodSymbol? GetSetter(IPropertySymbol property)
    {
        for (var current = property; current is not null; current = current.OverriddenProperty)
        {
            if (current.SetMethod is { } setter)
            {
                return setter;
            }
        }
        return null;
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

    private static bool IsNamedChildSlot(INamedTypeSymbol type, IPropertySymbol property)
    {
        // Content and TooltipContent are authoring slots whose owners may manage attachment themselves.
        if (property.Name == "Content" || (type.Name == "TooltipHost" && property.Name == "TooltipContent") ||
            (type.Name == "Toast" && property.Name == "Title"))
        {
            return true;
        }

        for (var current = property; current is not null; current = current.OverriddenProperty)
        {
            foreach (var attribute in current.GetAttributes())
            {
                if (attribute.AttributeClass?.ToDisplayString() == "XenoAtom.Terminal.UI.BindableAttribute")
                {
                    return !TerminalUiGenerator.HasNoVisualAttach(attribute);
                }
            }
        }
        return false;
    }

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
}
