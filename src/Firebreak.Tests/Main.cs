using System;
using System.Linq;
using Firebreak;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

var failures = 0;

void Check(string label, bool condition)
{
    if (condition)
    {
        Console.WriteLine($"PASS: {label}");
    }
    else
    {
        failures++;
        Console.WriteLine($"FAIL: {label}");
    }
}

var descriptor = new DiagnosticDescriptor(
    "TEST001",
    "Test error",
    "Test failure: {0}",
    "Tests",
    DiagnosticSeverity.Error,
    isEnabledByDefault: true);

var tree = CSharpSyntaxTree.ParseText("class Test { void Foo() {} }");
var rootNode = tree.GetRoot();

Result<int> implicitValue = 42;
Check("implicit Ok conversion", implicitValue is Ok<int> ok && ok.Value == 42);

Result<int> implicitError = GenerationError.At(descriptor, "bad template", rootNode);
Check("implicit Err conversion", implicitError is Err<int>);

var selectorCalls = 0;
var mappedError = implicitError.Map(value =>
{
    selectorCalls++;
    return value;
});
Check("Err.Map does not execute selector", selectorCalls == 0);
Check("Err.Map preserves error payload", mappedError is Err<int>);

var mappedOk = implicitValue.Map(value => value + 1);
Check("Ok.Map transforms value", mappedOk is Ok<int> mapped && mapped.Value == 43);

var exceptionMapped = implicitValue.Map<int>(value =>
{
    throw new InvalidOperationException("boom");
}, _ => rootNode, descriptor);
Check("exception becomes Err", exceptionMapped is Err<int>);
if (exceptionMapped is Err<int> err)
{
    var diagnostic = err.ToDiagnostics().First();
    Check("diagnostic has id", diagnostic.Id == "TEST001");
    Check("diagnostic is located", diagnostic.Location != Location.None);
    Check("diagnostic message contains exception", diagnostic.GetMessage().Contains("boom"));
}

var left = FirebreakPipeline.Fail<int>(descriptor, "left failed", rootNode);
var right = FirebreakPipeline.Fail<int>(descriptor, "right failed", rootNode);
var zipped = FirebreakPipeline.Zip(left, right);
Check("Zip merges Err payloads", zipped is Err<(int, int)> zipErr && zipErr.Errors.Count == 2);

var okLeft = FirebreakPipeline.Zip<int, int>(1, 2);
Check("Zip combines Ok values", okLeft is Ok<(int, int)> pair && pair.Value == (1, 2));

var combined = FirebreakPipeline.Combine<int>(1, 2);
Check("Combine returns left Ok when both Ok", combined is Ok<int> combinedOk && combinedOk.Value == 1);

var firstArray = EquatableArray<GenerationError>.Create(GenerationError.At(descriptor, "same", rootNode));
var secondArray = EquatableArray<GenerationError>.Create(GenerationError.At(descriptor, "same", rootNode));
Check("EquatableArray is value-equatable", firstArray.Equals(secondArray) && firstArray.GetHashCode() == secondArray.GetHashCode());

var captured = FirebreakPipeline.Capture<int>(
    () => throw new InvalidOperationException("capture boom"),
    rootNode,
    descriptor);
Check("Capture turns exception into Err", captured is Err<int>);

var locatedCapture = FirebreakPipeline.Capture<int>(
    () => throw new LocatedFailureException(GenerationError.At(descriptor, "explicit located", rootNode)),
    rootNode,
    descriptor);
Check("Capture preserves LocatedFailureException", locatedCapture is Err<int> locatedErr && locatedErr.Errors.Count == 1);

var partitioned = FirebreakPipeline.Partition<int>(new[]
{
    FirebreakPipeline.Ok<int>(1),
    FirebreakPipeline.Fail<int>(descriptor, "bad", rootNode),
    FirebreakPipeline.Ok<int>(2)
});
Check("Partition keeps good values", partitioned.Values.Length == 2 && partitioned.Errors.Count == 1);

var combinedMany = FirebreakPipeline.CombineMany<int>(new[]
{
    FirebreakPipeline.Ok<int>(1),
    FirebreakPipeline.Fail<int>(descriptor, "bad", rootNode)
});
Check("CombineMany preserves errors", combinedMany is Err<int> combinedErr && combinedErr.Errors.Count == 1);

var helperTree = CSharpSyntaxTree.ParseText(@"
using System.Text;

class Foo
{
    [MyAttribute(""hello"")]
    public void Bar() {}
}
");

var helperCompilation = CSharpCompilation.Create(
    "helpers",
    new[] { helperTree },
    new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) });
var helperModel = helperCompilation.GetSemanticModel(helperTree);
var classDeclaration = helperTree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().First();
var attribute = helperTree.GetRoot().DescendantNodes().OfType<AttributeSyntax>().First();

var declaredSymbol = FirebreakSemanticHelpers.GetDeclaredSymbol<ITypeSymbol>(classDeclaration, helperModel, default);
Check("GetDeclaredSymbol resolves symbols", declaredSymbol is Ok<ITypeSymbol>);

var attributeFound = FirebreakAttributeHelpers.TryGetAttribute(helperTree.GetRoot(), "MyAttribute");
Check("TryGetAttribute finds attribute", attributeFound is Ok<AttributeSyntax>);

var missingAttribute = FirebreakAttributeHelpers.TryGetAttribute(helperTree.GetRoot(), "MissingAttribute");
Check("TryGetAttribute reports missing attribute", missingAttribute is Err<AttributeSyntax>);

var constantArgument = FirebreakAttributeHelpers.GetConstantStringArgument(attribute, 0, helperModel, default);
Check("GetConstantStringArgument reads literal", constantArgument is Ok<string> arg && arg.Value == "hello");

var badAttributeArgument = FirebreakAttributeHelpers.TryGetArgument(attribute, 1);
Check("TryGetArgument reports missing argument", badAttributeArgument is Err<AttributeArgumentSyntax>);

var unwrapped = FirebreakPipeline.Ok<int>(42).Unwrap();
Check("Unwrap returns Ok value", unwrapped == 42);

var fallback = FirebreakPipeline.Fail<int>(descriptor, "bad", rootNode).UnwrapOr(-1);
Check("UnwrapOr returns fallback", fallback == -1);

var fallbackFromError = FirebreakPipeline.Fail<int>(descriptor, "bad", rootNode).UnwrapOrElse(err => err.Errors.Count);
Check("UnwrapOrElse can inspect errors", fallbackFromError == 1);

var orElse = FirebreakPipeline.Fail<int>(descriptor, "bad", rootNode).OrElse(7);
Check("OrElse replaces Err with Ok", orElse is Ok<int> orElseOk && orElseOk.Value == 7);

var match = FirebreakPipeline.Fail<int>(descriptor, "bad", rootNode).Match(v => v, err => err.Errors.Count);
Check("Match selects Err branch", match == 1);

Check("Try succeeds for Ok", FirebreakPipeline.Ok<int>(5).Try(out int okValue) && okValue == 5);
Check("Try fails for Err without throwing", !FirebreakPipeline.Fail<int>(descriptor, "bad", rootNode).Try(out int badValue));

var unwrapThrows = false;
try
{
    FirebreakPipeline.Fail<int>(descriptor, "bad", rootNode).Unwrap();
}
catch (LocatedFailureException)
{
    unwrapThrows = true;
}
Check("Unwrap throws located failure for Err", unwrapThrows);

Console.WriteLine(failures == 0 ? "ALL CHECKS PASSED" : $"{failures} CHECKS FAILED");
return failures == 0 ? 0 : 1;