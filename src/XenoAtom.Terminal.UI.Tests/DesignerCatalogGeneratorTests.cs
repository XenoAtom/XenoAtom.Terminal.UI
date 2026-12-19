// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using XenoAtom.Terminal.UI.SourceGen;

namespace XenoAtom.Terminal.UI.Tests;

/// <summary>
/// Tests the generator of the designer catalog on a small stand-in for the library.
/// </summary>
[TestClass]
public sealed class DesignerCatalogGeneratorTests
{
    private const string CatalogHintName = "DesignerControlCatalog.g.cs";

    // The contract the generated source is written against, and controls that cover each rule of the catalog.
    private const string Library = """
        using System;
        using System.Collections.Generic;
        using XenoAtom.Terminal.UI.Controls;
        using XenoAtom.Terminal.UI.Design;

        [assembly: DesignerCatalogControl(typeof(Registered<int>))]
        [assembly: DesignerCatalogEnumEditor(typeof(EnumEditor<>))]
        [assembly: DesignerCatalogExclude(typeof(Base), "Hidden")]

        namespace XenoAtom.Terminal.UI
        {
            public abstract class Visual { public bool IsEnabled { get; set; } }

            namespace Collections
            {
                public sealed class VisualList<T> : List<T> where T : Visual { }
            }

            namespace Design
            {
                [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
                internal sealed class DesignerCatalogControlAttribute(Type controlType) : Attribute;

                [AttributeUsage(AttributeTargets.Assembly)]
                internal sealed class DesignerCatalogEnumEditorAttribute(Type controlType) : Attribute;

                [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
                internal sealed class DesignerCatalogExcludeAttribute(Type controlType, string memberName) : Attribute;

                public abstract class DesignerProperty;

                public abstract class DesignerProperty<T> : DesignerProperty
                {
                    protected DesignerProperty(string name, Type declaringType, bool acceptsNull) { }
                    public abstract T GetTypedValue(Visual visual);
                    public abstract void SetTypedValue(Visual visual, T value);
                }

                public sealed class DesignerChildSlot
                {
                    public DesignerChildSlot(string name, Type declaringType, Func<Visual, Visual?> getChild, Action<Visual, Visual?> setChild, bool acceptsNull) { }
                    public DesignerChildSlot(string name, Type declaringType, Func<Visual, IList<Visual>> getChildren) { }
                }

                public sealed class DesignerControl
                {
                    public DesignerControl(Type visualType, Func<Visual>? create, IEnumerable<DesignerProperty> properties, IEnumerable<DesignerChildSlot> slots, DesignerChildSlot? defaultSlot) { }
                }

                public static partial class DesignerControlCatalog
                {
                    private static partial IReadOnlyList<DesignerControl> GetGeneratedControls();
                    private static partial DesignerControl? FindGenerated(Type type);
                }
            }

            namespace Controls
            {
                public enum Mode { First, Second }

                public abstract class Base : Visual
                {
                    public virtual int Value { get; set; }
                    public int Hidden { get; set; }
                    public Collections.VisualList<Visual> Children { get; } = new();
                }

                public sealed class OptionalConstructor : Base
                {
                    public OptionalConstructor(bool flag = true) { }
                    public Mode Mode { get; set; }
                    public string? Text { get; set; }
                    public string Name { get; set; } = "";
                }

                public sealed class RequiredMember : Base
                {
                    public required int RequiredField;
                    public override int Value => base.Value;
                }

                public sealed class Hiding : Base
                {
                    public new string Value { private get; set; } = "";
                }

                public sealed class Registered<T> : Visual where T : struct { public T Item { get; set; } }

                public sealed class Unregistered<T> : Visual { }

                public sealed class EnumEditor<TEnum> : Visual where TEnum : struct, Enum { public TEnum Value { get; set; } }
            }
        }
        """;

    [TestMethod]
    public void Catalog_CompilesAndFollowsTheRulesOfTheLibrary()
    {
        var compilation = CreateLibrary(out _, out _);
        GeneratorDriver driver = CSharpGeneratorDriver.Create([new TerminalUiGenerator().AsSourceGenerator()], parseOptions: ParseOptions);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var generatorDiagnostics);

        var errors = output.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ToArray();
        Assert.IsEmpty(errors, string.Join(Environment.NewLine, errors.Select(error => error.ToString())));

        var catalog = GetCatalog(driver);
        const string controls = "global::XenoAtom.Terminal.UI.Controls.";

        // An inherited property is written once, for the type that declares it.
        Assert.AreEqual(1, Count(catalog, "// global::XenoAtom.Terminal.UI.Visual.IsEnabled"));
        Assert.Contains("typeof(global::XenoAtom.Terminal.UI.Visual), false)", catalog);

        // A getter-only override reads the override and writes the setter of the base, on a visual of its own type.
        Assert.Contains($"(({controls}RequiredMember)visual).@Value;", catalog);
        Assert.Contains($"(({controls}Base)({controls}RequiredMember)visual).@Value = value;", catalog);

        // A public property that hides an editable one and cannot be read leaves nothing of that name.
        var hiding = catalog.Substring(catalog.IndexOf($"typeof({controls}Hiding),", StringComparison.Ordinal));
        hiding = hiding.Substring(0, hiding.IndexOf("new DesignerChildSlot[]", StringComparison.Ordinal));
        Assert.AreEqual(1, Count(hiding, ".Instance,"));

        // new T() compiles with optional parameters, and not with a required member left unset.
        Assert.Contains($"new {controls}OptionalConstructor();", catalog);
        Assert.DoesNotContain($"new {controls}RequiredMember()", catalog);

        // The manifest registers closed generic controls, the enum editor and what is left out.
        Assert.Contains($"typeof({controls}Registered<int>)", catalog);
        Assert.Contains($"typeof({controls}EnumEditor<{controls}Mode>)", catalog);
        Assert.DoesNotContain("Hidden", catalog);

        // Nullability comes from the declaration.
        Assert.Contains($"base(\"Text\", typeof({controls}OptionalConstructor), true)", catalog);
        Assert.Contains($"base(\"Name\", typeof({controls}OptionalConstructor), false)", catalog);

        // The list of children is a collection slot, shared by the controls that inherit it.
        Assert.AreEqual(1, Count(catalog, $"new(\"Children\", typeof({controls}Base), static visual => (({controls}Base)visual).@Children);"));

        // A generic control without registration is reported where it is declared.
        var diagnostic = generatorDiagnostics.Single(diagnostic => diagnostic.Id == "XATUI009");
        Assert.Contains("Unregistered<T>", diagnostic.GetMessage());
        Assert.Contains("DesignerCatalogManifest.cs", diagnostic.GetMessage());
        Assert.IsTrue(diagnostic.Location.IsInSource || diagnostic.Location.Kind == LocationKind.ExternalFile);
        var line = diagnostic.Location.GetLineSpan().StartLinePosition.Line;
        Assert.Contains("class Unregistered<T>", Library.Split('\n')[line]);
    }

    [TestMethod]
    public void Catalog_IsNotGeneratedForAnotherAssembly()
    {
        var compilation = CreateLibrary(out _, out _).WithAssemblyName("Consumer");
        GeneratorDriver driver = CSharpGeneratorDriver.Create([new TerminalUiGenerator().AsSourceGenerator()], parseOptions: ParseOptions);
        driver = driver.RunGenerators(compilation);

        Assert.IsFalse(driver.GetRunResult().Results.Single().GeneratedSources.Any(source => source.HintName == CatalogHintName));
    }

    [TestMethod]
    public void Catalog_IsWrittenAgainOnlyWhenItsModelChanges()
    {
        var compilation = CreateLibrary(out var library, out var unrelated);
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [new TerminalUiGenerator().AsSourceGenerator()],
            parseOptions: ParseOptions,
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));
        driver = driver.RunGenerators(compilation);
        var initial = GetCatalog(driver);

        // An edit that changes no control: the model is rebuilt and found equal, and no source is written.
        var changedUnrelated = CSharpSyntaxTree.ParseText("internal class Helper { int M() => 2; }", ParseOptions);
        compilation = compilation.ReplaceSyntaxTree(unrelated, changedUnrelated);
        driver = driver.RunGenerators(compilation);
        var result = driver.GetRunResult().Results.Single();
        Assert.IsTrue(result.TrackedSteps["DesignerCatalogModel"].SelectMany(step => step.Outputs).All(output => output.Reason == IncrementalStepRunReason.Unchanged));
        Assert.IsTrue(result.TrackedOutputSteps.SelectMany(steps => steps.Value).SelectMany(step => step.Outputs).All(output => output.Reason == IncrementalStepRunReason.Cached));
        Assert.AreEqual(initial, GetCatalog(driver));

        // An edit that changes a property: the model differs and the source follows.
        var changedLibrary = CSharpSyntaxTree.ParseText(Library.Replace("public Mode Mode { get; set; }", "public long Mode { get; set; }"), ParseOptions);
        driver = driver.RunGenerators(compilation.ReplaceSyntaxTree(library, changedLibrary));
        result = driver.GetRunResult().Results.Single();
        Assert.IsTrue(result.TrackedSteps["DesignerCatalogModel"].SelectMany(step => step.Outputs).All(output => output.Reason == IncrementalStepRunReason.Modified));
        var changed = GetCatalog(driver);
        Assert.Contains("DesignerProperty<long>", changed);
        Assert.DoesNotContain("EnumEditor<", changed);
    }

    private static CSharpParseOptions ParseOptions => CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Preview);

    private static CSharpCompilation CreateLibrary(out SyntaxTree library, out SyntaxTree unrelated)
    {
        library = CSharpSyntaxTree.ParseText(Library, ParseOptions, path: "Library.cs");
        unrelated = CSharpSyntaxTree.ParseText("internal class Helper { int M() => 1; }", ParseOptions, path: "Helper.cs");
        return CSharpCompilation.Create(
            "XenoAtom.Terminal.UI",
            [library, unrelated],
            TerminalUiGeneratorTests.GetTrustedPlatformAssembliesReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    }

    private static string GetCatalog(GeneratorDriver driver) =>
        driver.GetRunResult().Results.Single().GeneratedSources.Single(source => source.HintName == CatalogHintName).SourceText.ToString();

    private static int Count(string text, string value)
    {
        var count = 0;
        for (var index = text.IndexOf(value, StringComparison.Ordinal); index >= 0; index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }
}
