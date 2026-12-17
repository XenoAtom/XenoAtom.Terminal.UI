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

    internal readonly record struct Entry(string Type, string Source);

    public static ImmutableArray<Entry> Describe(GeneratorSyntaxContext context, System.Threading.CancellationToken cancellationToken)
    {
        var compilation = context.SemanticModel.Compilation;
        if (compilation.AssemblyName != "XenoAtom.Terminal.UI" ||
            context.SemanticModel.GetDeclaredSymbol(context.Node, cancellationToken) is not INamedTypeSymbol type ||
            compilation.GetTypeByMetadataName("XenoAtom.Terminal.UI.Visual") is not { } visual)
        {
            return [];
        }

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
            type.IsAbstract || type.DeclaredAccessibility != Accessibility.Public || !CanUse(type) || !Inherits(type, visual))
        {
            return [];
        }

        if (type.Arity == 0)
        {
            return [DescribeEntry(type, visual)];
        }

        if (type.Arity != 1)
        {
            return [];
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

        var argument = type.Name switch
        {
            "NumberBox" or "Slider" => SpecialType.System_Double,
            "DataPresenter" => SpecialType.System_Object,
            "Select" or "ListBox" or "OptionList" or "RadioButtonList" or "SelectionList" => SpecialType.System_String,
            _ => SpecialType.None
        };
        return argument == SpecialType.None
            ? []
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

        var types = entries.Distinct().OrderBy(entry => entry.Type, System.StringComparer.Ordinal).ToArray();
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
        var editableProperties = properties.Where(p => p.SetMethod?.DeclaredAccessibility == Accessibility.Public &&
            p.SetMethod.IsInitOnly == false && IsDataType(p.Type)).ToArray();
        foreach (var prop in editableProperties)
        {
            var valueType = prop.Type.ToDisplayString(Qualified.WithMiscellaneousOptions(
                Qualified.MiscellaneousOptions | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier));
            var read = "static v => ((" + name + ")v).@" + prop.Name;
            var write = "static (v, value) => ((" + name + ")v).@" + prop.Name + " = (" + valueType + ")value!";
            if (prop.Type.IsValueType)
            {
                source.Append("                new Property_").Append(prop.Name).AppendLine("(),");
            }
            else
            {
                source.Append("                new DesignerProperty(\"").Append(prop.Name)
                    .Append("\", typeof(").Append(prop.Type.ToDisplayString(Qualified)).Append("), ")
                    .Append(read).Append(", ").Append(write).AppendLine("),");
            }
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
        source.AppendLine(";");
        foreach (var prop in editableProperties.Where(static property => property.Type.IsValueType))
        {
            var valueType = prop.Type.ToDisplayString(Qualified);
            var access = "((" + name + ")visual).@" + prop.Name;
            source.AppendLine()
                .Append("        private sealed class Property_").Append(prop.Name)
                .Append("() : DesignerValueProperty<").Append(valueType).Append(">(\"").Append(prop.Name)
                .AppendLine("\", ReadBoxed, WriteBoxed)")
                .AppendLine("        {")
                .Append("            private static object? ReadBoxed(Visual visual) => ").Append(access).AppendLine(";")
                .Append("            private static void WriteBoxed(Visual visual, object? value) => ").Append(access)
                .Append(" = (").Append(valueType).AppendLine(")value!;")
                .Append("            public override ").Append(valueType).Append(" GetTypedValue(Visual visual) => ").Append(access).AppendLine(";")
                .Append("            public override void SetTypedValue(Visual visual, ").Append(valueType).Append(" value) => ").Append(access).AppendLine(" = value;")
                .AppendLine("        }");
        }
        source.AppendLine("    }");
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


}
