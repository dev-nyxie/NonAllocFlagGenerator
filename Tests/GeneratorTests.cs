using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NonAllocFlags.Generator;
using Xunit;

public class GeneratorTests
{
    // Runs the generator, compiles the result with the source and returns the generated code.
    // Any warning or error in the whole compilation fails the test.
    private static string Generate(string source)
    {
        var options = new CSharpParseOptions(LanguageVersion.CSharp9);
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("Sample", new[] { CSharpSyntaxTree.ParseText(source, options) }, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable,
                warningLevel: 4));

        CSharpGeneratorDriver.Create(new ISourceGenerator[] { new FlagExtensionsIncrementalGenerator().AsSourceGenerator() },
                parseOptions: options)
            .RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);

        Assert.Empty(diagnostics);
        Assert.Empty(output.GetDiagnostics().Where(x => x.Severity >= DiagnosticSeverity.Warning));
        return string.Concat(output.SyntaxTrees.Skip(1).Select(x => x.ToString()));
    }

    [Fact]
    public void GeneratesBothMethods()
    {
        var code = Generate("[System.Flags] public enum A { X = 1 }");
        Assert.Contains("public static bool HasFlagNonAlloc(this global::A value", code);
        Assert.Contains("public static bool HasAnyFlag(this global::A value", code);
    }

    [Theory]
    [InlineData("[System.Obsolete]")]
    [InlineData("[System.Obsolete(\"use \\\"B\\\"\")]")]
    [InlineData("[System.Obsolete(\"gone\", true)]")]
    public void ObsoleteEnumGetsObsoleteMethods(string attribute)
    {
        var code = Generate("using System; " + attribute + " [Flags] public enum A { X = 1 }");
        Assert.Equal(2, code.Split("[global::System.Obsolete").Length - 1);
    }

    [Fact]
    public void ObsoleteContainingTypeCounts()
    {
        var code = Generate("[System.Obsolete(\"old\")] public class C { [System.Flags] public enum A { X = 1 } }");
        Assert.Contains("[global::System.Obsolete(\"old\")]", code);
    }

    [Theory]
    [InlineData("public class C { [System.Flags] private enum A { X = 1 } }")]
    [InlineData("public class C<T> { [System.Flags] public enum A { X = 1 } }")]
    [InlineData("public enum A { X = 1 }")]
    public void SkipsWhatCannotBeExtended(string source) => Assert.Equal("", Generate(source));

    [Fact]
    public void InternalContainerMakesInternalMethods()
    {
        var code = Generate("internal class C { [System.Flags] public enum A { X = 1 } }");
        Assert.Contains("internal static bool HasAnyFlag(this global::C.A value", code);
    }
}
