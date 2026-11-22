using System;
using System.Linq;
using Firebreak;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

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

Console.WriteLine(failures == 0 ? "ALL CHECKS PASSED" : $"{failures} CHECKS FAILED");
return failures == 0 ? 0 : 1;