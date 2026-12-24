// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using XenoAtom.Terminal.UI.SourceGen;

namespace XenoAtom.Terminal.UI.Tests;

[TestClass]
public sealed class TerminalUiGeneratorTests
{
    [TestMethod]
    public void Generates_Bindings_And_RoutedEvents()
    {
        const string source = """
                              using XenoAtom.Terminal.UI;
                              
                              namespace Demo;
                              
                              public partial class MyControl : Visual
                              {
                                  [Bindable]
                                  public partial int Count { get; set; }

                                  [Bindable]
                                  public partial Visual? Content { get; set; }

                                  private string _title;

                                  [Bindable]
                                  public string Title
                                  {
                                      get => _title;
                                      set => _title = value;
                                  }
                              
                                  [RoutedEvent(RoutingStrategy.Preview | RoutingStrategy.Bubble)]
                                  protected virtual void OnPointerPressed(PointerPressedEventArgs e)
                                  {
                                  }
                              }
                              
                              public sealed class PointerPressedEventArgs : RoutedEventArgs
                              {
                              }
                              """;

        var parseOptions = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Preview);
        var compilation = CreateCompilation(source, parseOptions);
        var generator = new TerminalUiGenerator();

        GeneratorDriver driver = CSharpGeneratorDriver.Create([generator.AsSourceGenerator()], parseOptions: parseOptions);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var generatorDiagnostics);

        var compilationDiagnostics = outputCompilation.GetDiagnostics();
        var errors = generatorDiagnostics
            .Concat(compilationDiagnostics)
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToArray();

        Assert.IsEmpty(errors, string.Join(Environment.NewLine, errors.Select(x => x.ToString())));

        var runResult = driver.GetRunResult();
        var generatedSources = runResult.Results
            .SelectMany(r => r.GeneratedSources)
            .Select(s => s.SourceText.ToString())
            .ToList();

        Assert.IsTrue(generatedSources.Any(s => s.Contains("MyControl", StringComparison.Ordinal)), "Expected generated sources for MyControl.");
        Assert.IsTrue(generatedSources.Any(s => s.Contains("IBindings", StringComparison.Ordinal)), "Expected generated IBindings interface.");
        Assert.IsTrue(generatedSources.Any(s => s.Contains("BindingManager.Current.GetValue(this", StringComparison.Ordinal)), "Expected generated binding accessors.");
        Assert.IsTrue(generatedSources.Any(s => s.Contains("return global::XenoAtom.Terminal.UI.BindingManager.Current.GetValue(this, ref _content, __Content__BindingAccessor.Instance);", StringComparison.Ordinal)), "Expected generated Visual bindable getter tracking.");
        Assert.IsFalse(generatedSources.Any(s => s.Contains("IPullBindingSource", StringComparison.Ordinal)), "Did not expect generated pull-on-read checks.");
        Assert.IsTrue(generatedSources.Any(s => s.Contains("ReplaceChild(ref _content, updated, __Content__BindingAccessor.Instance)", StringComparison.Ordinal)), "Expected generated Visual bindable setter child replacement.");
        Assert.IsTrue(generatedSources.Any(s => s.Contains("public void BindCount(", StringComparison.Ordinal)), "Expected generated Bind* method for bidirectional bindings.");
        Assert.IsTrue(generatedSources.Any(s => s.Contains("RegisterBoundValue(this, __Count__BindingAccessor.Instance, binding", StringComparison.Ordinal)), "Expected generated binding synchronization registration.");
        Assert.IsTrue(generatedSources.Any(s => s.Contains("__ApplyBoundCount(binding.GetValue())", StringComparison.Ordinal)), "Expected generated bind attach to synchronize the local value immediately.");
        Assert.IsTrue(generatedSources.Any(s => s.Contains("_countBound.SetValue(updated);", StringComparison.Ordinal) && s.Contains("updated = _countBound.GetValue();", StringComparison.Ordinal)), "Expected generated bound setters to reapply the source value through the local setter path after forwarding target writes.");
        Assert.IsTrue(generatedSources.Any(s => s.Contains("__Title__BindingAccessor", StringComparison.Ordinal)), "Expected generated accessor for custom bindable property.");
        Assert.IsFalse(generatedSources.Any(s => s.Contains("private global::System.String _title", StringComparison.Ordinal)), "Did not expect generated backing field for custom bindable property.");
        Assert.IsTrue(generatedSources.Any(s => s.Contains("PointerPressedEvent", StringComparison.Ordinal)), "Expected generated routed event field.");
        Assert.IsTrue(generatedSources.Any(s => s.Contains("Count<T>(this T obj, global::XenoAtom.Terminal.UI.Binding<int>", StringComparison.Ordinal)), "Expected generated fluent overloads for Binding<T>.");
        Assert.IsFalse(generatedSources.Any(s => s.Contains("Count<T>(this T obj, global::XenoAtom.Terminal.UI.State<", StringComparison.Ordinal)), "Did not expect generated fluent overloads for State<T>.");
    }

    [TestMethod]
    public void Generates_Public_Accessor_Class_For_Bindable_Models()
    {
        const string source = """
                              using XenoAtom.Terminal.UI;
                              
                              namespace Demo;
                              
                              public partial class BaseRow
                              {
                                  [Bindable]
                                  public partial int Id { get; set; }
                              }
                              
                              public partial class DerivedRow : BaseRow
                              {
                                  [Bindable]
                                  public partial string Name { get; set; }
                              }
                              """;

        var parseOptions = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Preview);
        var compilation = CreateCompilation(source, parseOptions);
        var generator = new TerminalUiGenerator();

        GeneratorDriver driver = CSharpGeneratorDriver.Create([generator.AsSourceGenerator()], parseOptions: parseOptions);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var generatorDiagnostics);

        var compilationDiagnostics = outputCompilation.GetDiagnostics();
        var errors = generatorDiagnostics
            .Concat(compilationDiagnostics)
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToArray();

        Assert.IsEmpty(errors, string.Join(Environment.NewLine, errors.Select(x => x.ToString())));

        var runResult = driver.GetRunResult();
        var generatedSources = runResult.Results
            .SelectMany(r => r.GeneratedSources)
            .Select(s => s.SourceText.ToString())
            .ToList();

        Assert.IsTrue(
            generatedSources.Any(s => s.Contains("public class Accessor", StringComparison.Ordinal) &&
                                      s.Contains("public static global::XenoAtom.Terminal.UI.BindingAccessor<int> Id => __Id__BindingAccessor.Instance;", StringComparison.Ordinal)),
            "Expected generated model Accessor for BaseRow.");

        Assert.IsTrue(
            generatedSources.Any(s => s.Contains("public new class Accessor : global::Demo.BaseRow.Accessor", StringComparison.Ordinal) &&
                                      s.Contains("public static global::XenoAtom.Terminal.UI.BindingAccessor<string> Name => __Name__BindingAccessor.Instance;", StringComparison.Ordinal)),
            "Expected generated model Accessor for DerivedRow with correct inheritance.");
    }

    [TestMethod]
    public void Generates_New_Accessor_And_IBindings_For_Derived_Types_From_Referenced_Assemblies()
    {
        const string source = """
                              using XenoAtom.Terminal.UI;

                              namespace Demo;

                              public partial class DerivedVisual : Visual
                              {
                                  [Bindable]
                                  public partial int Count { get; set; }
                              }
                              """;

        var parseOptions = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Preview);
        var compilation = CreateCompilation(source, parseOptions);
        var generator = new TerminalUiGenerator();

        GeneratorDriver driver = CSharpGeneratorDriver.Create([generator.AsSourceGenerator()], parseOptions: parseOptions);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var generatorDiagnostics);

        var diagnostics = generatorDiagnostics.Concat(outputCompilation.GetDiagnostics()).ToArray();
        var errors = diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
        Assert.IsEmpty(errors, string.Join(Environment.NewLine, errors.Select(x => x.ToString())));

        var warnings = diagnostics.Where(d => d.Severity == DiagnosticSeverity.Warning).ToArray();
        Assert.IsFalse(
            warnings.Any(d => d.Id == "CS0108"),
            "Did not expect generated members to hide Visual.Accessor or Visual.IBindings without the new keyword.");

        var generatedSources = driver.GetRunResult().Results
            .SelectMany(r => r.GeneratedSources)
            .Select(s => s.SourceText.ToString())
            .ToList();

        Assert.IsTrue(
            generatedSources.Any(s => s.Contains("public new class Accessor : global::XenoAtom.Terminal.UI.Visual.Accessor", StringComparison.Ordinal)),
            "Expected derived generated Accessor to hide Visual.Accessor with the new keyword.");

        Assert.IsTrue(
            generatedSources.Any(s => s.Contains("public new interface IBindings : global::XenoAtom.Terminal.UI.Visual.IBindings", StringComparison.Ordinal)),
            "Expected derived generated IBindings to hide Visual.IBindings with the new keyword.");
    }

    [TestMethod]
    public void Generates_Func_Overloads_With_Computed_Visual_And_One_Shot_Model_Semantics()
    {
        const string source = """
                              using XenoAtom.Terminal.UI;

                              namespace Demo;

                              public partial class DerivedVisual : Visual
                              {
                                  [Bindable]
                                  public partial int Count { get; set; }
                              }

                              public partial class RowModel
                              {
                                  [Bindable]
                                  public partial int Count { get; set; }
                              }
                              """;

        var parseOptions = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Preview);
        var compilation = CreateCompilation(source, parseOptions);
        var generator = new TerminalUiGenerator();

        GeneratorDriver driver = CSharpGeneratorDriver.Create([generator.AsSourceGenerator()], parseOptions: parseOptions);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var generatorDiagnostics);

        var diagnostics = generatorDiagnostics.Concat(outputCompilation.GetDiagnostics()).ToArray();
        var errors = diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
        Assert.IsEmpty(errors, string.Join(Environment.NewLine, errors.Select(x => x.ToString())));

        var generatedSources = driver.GetRunResult().Results
            .SelectMany(r => r.GeneratedSources)
            .Select(s => s.SourceText.ToString())
            .ToList();

        Assert.IsFalse(generatedSources.Any(s => s.Contains("FuncState<", StringComparison.Ordinal)), "Did not expect FuncState-based generation.");
        Assert.IsFalse(generatedSources.Any(s => s.Contains("IPullBindingSource", StringComparison.Ordinal)), "Did not expect pull-binding generation.");
        Assert.IsTrue(generatedSources.Any(s => s.Contains("obj.ClearComputedProperty(global::Demo.DerivedVisual.Accessor.Count);", StringComparison.Ordinal)), "Expected direct visual assignments to clear computed recipes.");
        Assert.IsTrue(generatedSources.Any(s => s.Contains("obj.BindCount(default);", StringComparison.Ordinal) && s.Contains("obj.SetComputedProperty(global::Demo.DerivedVisual.Accessor.Count,", StringComparison.Ordinal)), "Expected visual Func<T> overloads to install computed-property recipes.");
        Assert.IsTrue(generatedSources.Any(s => s.Contains("ClearComputedProperty(__Count__BindingAccessor.Instance);", StringComparison.Ordinal)), "Expected visual bind methods to clear computed recipes.");
        Assert.IsTrue(generatedSources.Any(s => s.Contains("obj.Count = count();", StringComparison.Ordinal) && s.Contains("RowModel", StringComparison.Ordinal)), "Expected non-visual Func<T> overloads to evaluate once.");
    }

    [TestMethod]
    public void Generates_Accessor_That_Allows_Read_Then_Write()
    {
        const string source = """
                              using XenoAtom.Terminal.UI;

                              namespace Demo;

                              public partial class MyControl : Visual
                              {
                                  [Bindable(AllowReadThenWrite = true)]
                                  public partial int Offset { get; set; }

                                  [Bindable]
                                  public partial int Count { get; set; }

                                  [Bindable]
                                  public partial Visual? Child { get; set; }

                                  [Bindable(NoVisualAttach = true)]
                                  public partial Visual? Target { get; set; }
                              }
                              """;

        var accessors = CompileWithGenerator(source).GetType("Demo.MyControl+Accessor", throwOnError: true)!;
        Assert.IsTrue(GetAccessor("Offset").AllowReadThenWrite);
        Assert.IsFalse(GetAccessor("Count").AllowReadThenWrite);
        Assert.IsTrue(GetAccessor("Child").AllowReadThenWrite, "A child that a run replaces is laid out again.");
        Assert.IsFalse(GetAccessor("Target").AllowReadThenWrite);

        BindingAccessor GetAccessor(string name) => (BindingAccessor)accessors.GetProperty(name)!.GetValue(null)!;
    }

    [TestMethod]
    public void Generates_Code_For_A_Type_With_Bindable_And_Fluent_Properties()
    {
        const string source = """
                              using XenoAtom.Terminal.UI;

                              namespace Demo;

                              public partial class MyModel
                              {
                                  [Bindable]
                                  public partial int Count { get; set; }

                                  [Fluent]
                                  public string? Label { get; set; }

                                  public static MyModel Create() => new MyModel().Count(2).Label("two");
                              }
                              """;

        dynamic model = CompileWithGenerator(source).GetType("Demo.MyModel", throwOnError: true)!.GetMethod("Create")!.Invoke(null, null)!;
        Assert.AreEqual(2, (int)model.Count);
        Assert.AreEqual("two", (string)model.Label);
    }

    [TestMethod]
    public void Generates_Code_For_Types_In_The_Global_Namespace()
    {
        const string source = """
                              using XenoAtom.Terminal.UI;

                              public partial class MyControl : Visual
                              {
                                  [Bindable]
                                  public partial int Count { get; set; }

                                  [Fluent]
                                  public string? Label { get; set; }

                                  [RoutedEvent(RoutingStrategy.Bubble)]
                                  protected virtual void OnPressed(PressedEventArgs e)
                                  {
                                  }
                              }

                              public sealed class PressedEventArgs : RoutedEventArgs
                              {
                              }

                              public static class Usage
                              {
                                  public static MyControl Create() => new MyControl().Count(2).Label("two").Pressed(() => { });
                              }
                              """;

        dynamic control = CompileWithGenerator(source).GetType("Usage", throwOnError: true)!.GetMethod("Create")!.Invoke(null, null)!;
        Assert.AreEqual(2, (int)control.Count);
        Assert.AreEqual("two", (string)control.Label);
    }

    [TestMethod]
    [DataRow("public", "public", "public")]
    [DataRow("protected", "protected", "public")]
    [DataRow("protected internal", "protected internal", "public")]
    [DataRow("internal", "internal", "internal")]
    [DataRow("private protected", "private protected", "internal")]
    [DataRow("private", "private", "internal")]
    public void Generates_Members_That_Are_Not_More_Visible_Than_Their_Property(string property, string bindMethod, string accessorAndBinding)
    {
        var source = $$"""
                       using XenoAtom.Terminal.UI;

                       namespace Demo;

                       public partial class MyControl : Visual
                       {
                           [Bindable]
                           {{property}} partial int Count { get; set; }

                           public int CountFromBinding => ((IBindings)this).Count.GetValue();

                           public BindingAccessor CountAccessor => Accessor.Count;
                       }
                       """;

        const System.Reflection.BindingFlags anyMember = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
            | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static;
        var control = CompileWithGenerator(source).GetType("Demo.MyControl", throwOnError: true)!;
        Assert.AreEqual(bindMethod, Describe(control.GetMethod("BindCount", anyMember)!));
        Assert.AreEqual(accessorAndBinding, Describe(control.GetNestedType("Accessor")!.GetProperty("Count", anyMember)!.GetMethod!));
        Assert.AreEqual(accessorAndBinding, Describe(control.GetNestedType("IBindings")!.GetProperty("Count", anyMember)!.GetMethod!));

        static string Describe(System.Reflection.MethodBase method) => method switch
        {
            { IsPublic: true } => "public",
            { IsFamily: true } => "protected",
            { IsFamilyOrAssembly: true } => "protected internal",
            { IsAssembly: true } => "internal",
            { IsFamilyAndAssembly: true } => "private protected",
            _ => "private",
        };
    }

    [TestMethod]
    public void Generates_Bindings_For_A_Control_Whose_Base_In_Another_Assembly_Has_Internal_Ones()
    {
        // Button.IsPressedInside is internal.
        const string source = """
                              using XenoAtom.Terminal.UI;
                              using XenoAtom.Terminal.UI.Controls;

                              namespace Demo;

                              public partial class CountButton : Button
                              {
                                  [Bindable]
                                  public partial int Count { get; set; }

                                  public static string Read()
                                  {
                                      var button = new CountButton { Count = 2, IsEnabled = false };
                                      return $"{button.Bind.Count.GetValue()} {button.Bind.IsEnabled.GetValue()}";
                                  }
                              }
                              """;

        Assert.AreEqual("2 False", CompileWithGenerator(source).GetType("Demo.CountButton", throwOnError: true)!.GetMethod("Read")!.Invoke(null, null));
    }

    private static System.Reflection.Assembly CompileWithGenerator(string source)
    {
        var parseOptions = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Preview);
        GeneratorDriver driver = CSharpGeneratorDriver.Create([new TerminalUiGenerator().AsSourceGenerator()], parseOptions: parseOptions);
        driver.RunGeneratorsAndUpdateCompilation(CreateCompilation(source, parseOptions), out var outputCompilation, out _);

        using var assembly = new MemoryStream();
        var result = outputCompilation.Emit(assembly);
        Assert.IsTrue(result.Success, string.Join(Environment.NewLine, result.Diagnostics));
        return System.Reflection.Assembly.Load(assembly.ToArray());
    }

    internal static CSharpCompilation CreateCompilation(string source, CSharpParseOptions parseOptions)
    {
        var syntaxTree = CSharpSyntaxTree.ParseText(source, parseOptions);

        var references = new List<MetadataReference>();
        references.AddRange(GetTrustedPlatformAssembliesReferences());
        references.Add(MetadataReference.CreateFromFile(typeof(BindableAttribute).Assembly.Location));

        return CSharpCompilation.Create(
            "TerminalUiGeneratorTests.DynamicCompilation",
            new[] { syntaxTree },
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
    }

    internal static IEnumerable<MetadataReference> GetTrustedPlatformAssembliesReferences()
    {
        var tpa = (string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES");
        Assert.IsNotNull(tpa, "TRUSTED_PLATFORM_ASSEMBLIES is required to build the Roslyn test compilation.");

        return tpa
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(static path => MetadataReference.CreateFromFile(path));
    }
}
