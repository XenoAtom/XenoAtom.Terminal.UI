// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace XenoAtom.Terminal.UI.SourceGen;

/// <summary>
/// An editable property of a control. The value is the same for every control that inherits the property, so the
/// emitter writes one accessor for it.
/// </summary>
/// <param name="Name">The property name.</param>
/// <param name="ValueType">The property type, with its nullable annotation.</param>
/// <param name="GetterType">The type that declares the getter read.</param>
/// <param name="SetterType">The type that declares the setter written.</param>
/// <param name="AcceptsNull">Whether the property accepts null.</param>
internal readonly record struct DesignerPropertyModel(string Name, string ValueType, string GetterType, string SetterType, bool AcceptsNull);

/// <summary>
/// A child slot of a control, shared like <see cref="DesignerPropertyModel"/>.
/// </summary>
/// <param name="Name">The property name.</param>
/// <param name="GetterType">The type that declares the getter read.</param>
/// <param name="SetterType">The type that declares the setter written; empty for a collection.</param>
/// <param name="IsCollection">Whether the slot is a list of children.</param>
/// <param name="AcceptsNull">Whether a single-child slot can be cleared.</param>
internal readonly record struct DesignerSlotModel(string Name, string GetterType, string SetterType, bool IsCollection, bool AcceptsNull);

/// <summary>
/// A control of the catalog.
/// </summary>
/// <param name="Type">The fully qualified type, closed when generic.</param>
/// <param name="CanCreate">Whether <c>new T()</c> compiles.</param>
/// <param name="Properties">The editable properties, inherited ones included.</param>
/// <param name="Slots">The child slots, inherited ones included.</param>
/// <param name="DefaultSlot">The index of the default slot in <paramref name="Slots"/>, or -1.</param>
internal sealed record DesignerControlModel(string Type, bool CanCreate, EquatableArray<DesignerPropertyModel> Properties, EquatableArray<DesignerSlotModel> Slots, int DefaultSlot);

/// <summary>
/// A public generic control that the manifest of the library does not register.
/// </summary>
internal readonly record struct DesignerUnregisteredControlModel(string Type, string FilePath, TextSpan Span, LinePositionSpan LineSpan);

/// <summary>
/// What the designer catalog is generated from. Building it needs symbols (inherited members, closed generic types),
/// so it is rebuilt when the compilation of the library changes; it holds only strings, and the source is written again
/// only when it differs.
/// </summary>
internal sealed record DesignerCatalogModel(EquatableArray<DesignerControlModel> Controls, EquatableArray<DesignerUnregisteredControlModel> UnregisteredControls)
{
    private const string LibraryAssemblyName = "XenoAtom.Terminal.UI";
    private const string ControlsNamespace = "XenoAtom.Terminal.UI.Controls";
    private const string ManifestNamespace = "XenoAtom.Terminal.UI.Design.";

    private static readonly SymbolDisplayFormat Qualified = SymbolDisplayFormat.FullyQualifiedFormat;

    private static readonly SymbolDisplayFormat QualifiedWithNullability = Qualified.WithMiscellaneousOptions(
        Qualified.MiscellaneousOptions | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    /// <summary>
    /// Builds the model of the library, or returns null for any other assembly.
    /// </summary>
    public static DesignerCatalogModel? Create(Compilation compilation, CancellationToken cancellationToken)
    {
        if (compilation.AssemblyName != LibraryAssemblyName ||
            compilation.GetTypeByMetadataName(TerminalUiGenerator.VisualMetadataName) is not { } visual)
        {
            return null;
        }

        var builder = new Builder(compilation, visual);
        builder.ReadManifest();
        builder.AddControl(visual);
        builder.AddConventionControls(compilation.Assembly.GlobalNamespace, cancellationToken);
        builder.AddRegisteredControls();
        builder.AddEnumEditors(cancellationToken);
        return builder.Build();
    }

    private sealed class Builder(Compilation compilation, INamedTypeSymbol visual)
    {
        private readonly INamedTypeSymbol? _visualList = compilation.GetTypeByMetadataName("XenoAtom.Terminal.UI.Collections.VisualList`1");
        private readonly INamedTypeSymbol? _bindable = compilation.GetTypeByMetadataName(TerminalUiGenerator.BindableAttributeMetadataName);
        private readonly List<INamedTypeSymbol> _registered = [];
        private readonly List<(INamedTypeSymbol Type, string Member)> _excluded = [];
        private readonly Dictionary<string, DesignerControlModel> _controls = new(StringComparer.Ordinal);
        private readonly List<DesignerUnregisteredControlModel> _unregistered = [];
        private readonly HashSet<INamedTypeSymbol> _enums = new(SymbolEqualityComparer.Default);
        private INamedTypeSymbol? _enumEditor;

        public void ReadManifest()
        {
            foreach (var attribute in compilation.Assembly.GetAttributes())
            {
                var name = attribute.AttributeClass?.ToDisplayString();
                if (name is null || !name.StartsWith(ManifestNamespace, StringComparison.Ordinal) ||
                    attribute.ConstructorArguments.Length == 0 || attribute.ConstructorArguments[0].Value is not INamedTypeSymbol type)
                {
                    continue;
                }

                switch (name.Substring(ManifestNamespace.Length))
                {
                    case "DesignerCatalogControlAttribute" when !type.IsUnboundGenericType:
                        _registered.Add(type);
                        break;
                    case "DesignerCatalogEnumEditorAttribute" when type.Arity == 1:
                        _enumEditor = type.OriginalDefinition;
                        break;
                    case "DesignerCatalogExcludeAttribute" when attribute.ConstructorArguments.Length == 2 && attribute.ConstructorArguments[1].Value is string member:
                        _excluded.Add((type.OriginalDefinition, member));
                        break;
                }
            }
        }

        public void AddConventionControls(INamespaceSymbol ns, CancellationToken cancellationToken)
        {
            foreach (var child in ns.GetNamespaceMembers())
            {
                AddConventionControls(child, cancellationToken);
            }

            if (ns.ToDisplayString() != ControlsNamespace)
            {
                return;
            }

            foreach (var type in ns.GetTypeMembers())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!IsControl(type))
                {
                    continue;
                }

                if (type.Arity == 0)
                {
                    AddControl(type);
                }
                else if (!SymbolEqualityComparer.Default.Equals(type, _enumEditor) &&
                         !_registered.Any(registered => SymbolEqualityComparer.Default.Equals(registered.OriginalDefinition, type)))
                {
                    var location = type.Locations.FirstOrDefault(static location => location.IsInSource);
                    var lineSpan = location?.GetLineSpan();
                    _unregistered.Add(new(type.ToDisplayString(Qualified), lineSpan?.Path ?? string.Empty, location?.SourceSpan ?? default, lineSpan?.Span ?? default));
                }
            }
        }

        public void AddRegisteredControls()
        {
            foreach (var type in _registered)
            {
                if (IsControl(type))
                {
                    AddControl(type);
                }
            }
        }

        /// <summary>
        /// Describes the enum editor closed over each enum type an editable property uses. An editor has enum
        /// properties of its own, so this runs until no new enum type appears.
        /// </summary>
        public void AddEnumEditors(CancellationToken cancellationToken)
        {
            if (_enumEditor is null || !IsControl(_enumEditor))
            {
                return;
            }

            var described = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var pending = _enums.Where(type => !described.Contains(type)).ToArray();
                if (pending.Length == 0)
                {
                    return;
                }

                foreach (var type in pending)
                {
                    described.Add(type);
                    AddControl(_enumEditor.Construct(type));
                }
            }
        }

        public DesignerCatalogModel Build()
        {
            var controls = _controls.Values.OrderBy(static control => control.Type, StringComparer.Ordinal).ToArray();
            var unregistered = _unregistered.OrderBy(static control => control.Type, StringComparer.Ordinal).ToArray();
            return new(new(controls), new(unregistered));
        }

        public void AddControl(INamedTypeSymbol type)
        {
            var name = type.ToDisplayString(Qualified);
            if (_controls.ContainsKey(name))
            {
                return;
            }

            var properties = new List<DesignerPropertyModel>();
            var slots = new List<DesignerSlotModel>();
            var defaultSlot = -1;
            foreach (var property in GetProperties(type))
            {
                var setter = GetSetter(property);
                var writable = setter is { DeclaredAccessibility: Accessibility.Public, IsInitOnly: false };
                var getterType = property.ContainingType.ToDisplayString(Qualified);
                if (IsChildList(property.Type))
                {
                    if (property.Name == "Children")
                    {
                        defaultSlot = slots.Count;
                    }

                    slots.Add(new(property.Name, getterType, string.Empty, IsCollection: true, AcceptsNull: false));
                }
                else if (!writable)
                {
                    continue;
                }
                else if (SymbolEqualityComparer.Default.Equals(property.Type, visual))
                {
                    // A writable visual property is a slot when it is bindable; a plain one refers to a visual that
                    // lives elsewhere (the anchor of a popup).
                    if (!IsBindable(property))
                    {
                        continue;
                    }

                    if (property.Name == "Content" && defaultSlot < 0)
                    {
                        defaultSlot = slots.Count;
                    }

                    slots.Add(new(property.Name, getterType, setter!.ContainingType.ToDisplayString(Qualified), IsCollection: false, AcceptsNull(property)));
                }
                else if (IsEditableType(property.Type))
                {
                    properties.Add(new(property.Name, property.Type.ToDisplayString(QualifiedWithNullability), getterType, setter!.ContainingType.ToDisplayString(Qualified), AcceptsNull(property)));
                }
            }

            _controls.Add(name, new(name, CanCreate(type), new(properties.ToArray()), new(slots.ToArray()), defaultSlot));
        }

        /// <summary>
        /// A control of the catalog: a public visual that is not abstract, not nested and not obsolete. A closed
        /// generic one also needs public type arguments.
        /// </summary>
        private bool IsControl(INamedTypeSymbol type) =>
            type.TypeKind == TypeKind.Class && type.ContainingType is null && !type.IsAbstract && !type.IsStatic &&
            type.DeclaredAccessibility == Accessibility.Public && !IsObsolete(type) &&
            type.TypeArguments.All(static argument => argument.TypeKind == TypeKind.TypeParameter || IsPublic(argument)) &&
            TerminalUiGenerator.IsOrInheritsFrom(type, visual);

        private static bool IsPublic(ITypeSymbol type)
        {
            if (type is IArrayTypeSymbol array)
            {
                return IsPublic(array.ElementType);
            }

            for (ISymbol? current = type; current is INamedTypeSymbol named; current = named.ContainingType)
            {
                if (named.DeclaredAccessibility != Accessibility.Public || !named.TypeArguments.All(IsPublic))
                {
                    return false;
                }
            }

            return type is INamedTypeSymbol;
        }

        /// <summary>
        /// The public readable instance properties of a type, without the ones the manifest excludes. The most derived
        /// public declaration of a name is the only one considered: it hides the others, also when it cannot be read.
        /// </summary>
        private IEnumerable<IPropertySymbol> GetProperties(INamedTypeSymbol type)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            for (var current = type; current is not null; current = current.BaseType)
            {
                foreach (var property in current.GetMembers().OfType<IPropertySymbol>().OrderBy(static property => property.Name, StringComparer.Ordinal))
                {
                    if (property.IsStatic || property.IsIndexer || property.DeclaredAccessibility != Accessibility.Public || !names.Add(property.Name))
                    {
                        continue;
                    }

                    if (property.GetMethod?.DeclaredAccessibility == Accessibility.Public && !IsObsolete(property) && !IsExcluded(type, property.Name))
                    {
                        yield return property;
                    }
                }
            }
        }

        private bool IsExcluded(INamedTypeSymbol type, string member)
        {
            foreach (var (excludedType, excludedMember) in _excluded)
            {
                if (excludedMember != member)
                {
                    continue;
                }

                for (var current = type; current is not null; current = current.BaseType)
                {
                    if (SymbolEqualityComparer.Default.Equals(current.OriginalDefinition, excludedType))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private bool IsChildList(ITypeSymbol type) =>
            type is INamedTypeSymbol { Arity: 1 } list && SymbolEqualityComparer.Default.Equals(list.OriginalDefinition, _visualList) &&
            SymbolEqualityComparer.Default.Equals(list.TypeArguments[0], visual);

        private bool IsBindable(IPropertySymbol property)
        {
            for (var current = property; current is not null; current = current.OverriddenProperty)
            {
                if (current.GetAttributes().Any(attribute => SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, _bindable)))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The types an authoring tool edits as a value: enums, primitives, and the value types of the library that
        /// have a text form. The enum types met are recorded for <see cref="AddEnumEditors"/>.
        /// </summary>
        private bool IsEditableType(ITypeSymbol type)
        {
            if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
            {
                type = nullable.TypeArguments[0];
            }

            if (type.TypeKind == TypeKind.Enum)
            {
                if (type is INamedTypeSymbol enumType && IsPublic(enumType))
                {
                    _enums.Add(enumType);
                }

                return true;
            }

            return type.SpecialType is SpecialType.System_Object or SpecialType.System_String or SpecialType.System_Boolean or SpecialType.System_Char
                    or SpecialType.System_Int32 or SpecialType.System_Int64 or SpecialType.System_Single or SpecialType.System_Double or SpecialType.System_Decimal ||
                type.ToDisplayString() is "System.TimeSpan" or "XenoAtom.Terminal.UI.Color" or "XenoAtom.Terminal.UI.Geometry.Thickness" or "XenoAtom.Terminal.UI.Controls.ValidationMessage";
        }

        private static bool AcceptsNull(IPropertySymbol property) =>
            property.Type.IsValueType
                ? property.Type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T
                : property.Type.NullableAnnotation != NullableAnnotation.NotAnnotated;

        /// <summary>
        /// Whether <c>new T()</c> compiles: a public constructor without parameters, or a single public constructor
        /// whose parameters are all optional, that leaves no required member unset.
        /// </summary>
        private static bool CanCreate(INamedTypeSymbol type)
        {
            var constructors = type.InstanceConstructors.Where(static constructor => constructor.DeclaredAccessibility == Accessibility.Public && !IsObsolete(constructor)).ToArray();
            var constructor = constructors.FirstOrDefault(static constructor => constructor.Parameters.Length == 0);
            if (constructor is null)
            {
                var optional = constructors.Where(static constructor => constructor.Parameters.All(static parameter => parameter.IsOptional || parameter.IsParams)).ToArray();
                if (optional.Length != 1)
                {
                    return false;
                }

                constructor = optional[0];
            }

            return !HasRequiredMembers(type) ||
                constructor.GetAttributes().Any(static attribute => attribute.AttributeClass?.ToDisplayString() == "System.Diagnostics.CodeAnalysis.SetsRequiredMembersAttribute");
        }

        private static bool HasRequiredMembers(INamedTypeSymbol type)
        {
            for (var current = type; current is not null; current = current.BaseType)
            {
                if (current.GetMembers().Any(static member => member is IPropertySymbol { IsRequired: true } or IFieldSymbol { IsRequired: true }))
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

        private static bool IsObsolete(ISymbol symbol) =>
            symbol.GetAttributes().Any(static attribute => attribute.AttributeClass?.ToDisplayString() == "System.ObsoleteAttribute");
    }
}
