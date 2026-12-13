using System;
using System.Collections.Generic;
using Firebreak;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
#region Example

using static BunsenBurner.ArrangeActAssert;

#endregion

namespace Firebreak.Tests;

public class HintNameTests
{
    private static readonly DiagnosticDescriptor TestDescriptor = new DiagnosticDescriptor(
        "TEST009",
        "Configuration error",
        "Configuration failure: {0}",
        "Tests",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true
    );

    private static readonly Dictionary<string, string> AllowEmpty = new Dictionary<string, string>(
        StringComparer.Ordinal
    )
    {
        { "firebreak_allow_empty", "true" },
    };

    private static readonly Dictionary<string, string> InvalidAllowEmpty = new Dictionary<
        string,
        string
    >(StringComparer.Ordinal)
    {
        { "firebreak_allow_empty", "yes" },
    };

    private static readonly Dictionary<string, string> NotABoolean = new Dictionary<string, string>(
        StringComparer.Ordinal
    )
    {
        { "firebreak_allow_empty", "not a boolean" },
    };

    private static readonly Dictionary<string, string> Nothing = new Dictionary<string, string>(
        StringComparer.Ordinal
    );

    private sealed class FixedOptions : AnalyzerConfigOptions
    {
        private readonly Dictionary<string, string> _values;

        public FixedOptions(Dictionary<string, string> values) => _values = values;

        public override bool TryGetValue(string key, out string value)
        {
            if (_values.TryGetValue(key, out var found))
            {
                value = found;
                return true;
            }

            value = string.Empty;
            return false;
        }
    }

    [Fact(DisplayName = "a hint name can only be claimed once")]
    public Task HintNamesAreClaimedOnce() =>
        Arrange(() => new HintNameRegistry())
            .Act(registry =>
                (
                    first: registry.TryClaim("generated.g.cs"),
                    second: registry.TryClaim("generated.g.cs"),
                    other: registry.TryClaim("other.g.cs"),
                    empty: registry.TryClaim(string.Empty),
                    count: registry.Count
                )
            )
            .Assert(outcome =>
                outcome.first
                && !outcome.second
                && outcome.other
                && !outcome.empty
                && outcome.count == 2
            );

    [Fact(DisplayName = "hint names that differ only in case are the same name")]
    public Task HintNamesThatDifferOnlyInCaseCollide() =>
        Arrange(() => new HintNameRegistry())
            .Act(registry =>
                (
                    first: registry.TryClaim("Report.g.cs"),
                    second: registry.TryClaim("report.g.cs"),
                    unique: registry.Unique("Report.g.cs")
                )
            )
            .Assert(outcome =>
                outcome.first
                && !outcome.second
                && string.Equals(outcome.unique, "Report-2.g.cs", StringComparison.Ordinal)
            );

    [Fact(DisplayName = "a taken hint name is made unique instead of colliding")]
    public Task TakenHintNamesAreMadeUnique() =>
        Arrange(() => new HintNameRegistry())
            .Act(registry =>
                (
                    first: registry.Unique("template.g.cs"),
                    second: registry.Unique("template.g.cs"),
                    third: registry.Unique("template.g.cs"),
                    count: registry.Count
                )
            )
            .Assert(outcome =>
                outcome.first == "template.g.cs"
                && outcome.second == "template-2.g.cs"
                && outcome.third == "template-3.g.cs"
                && outcome.count == 3
            );

    [Fact(DisplayName = "a unique name counts before the extension, not inside it")]
    public Task UniqueNamesKeepTheExtensionIntact() =>
        Arrange(() => new HintNameRegistry())
            .Act(registry =>
                (
                    dotted: registry.Unique("Test.Test.g.cs"),
                    dottedAgain: registry.Unique("Test.Test.g.cs"),
                    extension: registry.Unique("Foo.cs"),
                    extensionAgain: registry.Unique("Foo.cs"),
                    plain: registry.Unique("Generated"),
                    plainAgain: registry.Unique("Generated")
                )
            )
            .Assert(outcome =>
                outcome.dotted == "Test.Test.g.cs"
                && outcome.dottedAgain == "Test.Test-2.g.cs"
                && outcome.extension == "Foo.cs"
                && outcome.extensionAgain == "Foo-2.cs"
                && outcome.plain == "Generated"
                && outcome.plainAgain == "Generated-2"
            );

    [Fact(DisplayName = "uniqueness skips a name another file already took")]
    public Task UniqueSkipsNamesThatAreAlreadyTaken() =>
        Arrange(() =>
        {
            var registry = new HintNameRegistry();
            registry.TryClaim("template.g.cs");
            registry.TryClaim("template-2.g.cs");
            return registry;
        })
            .Act(registry => registry.Unique("template.g.cs"))
            .Assert(name => name == "template-3.g.cs");

    [Fact(DisplayName = "an empty hint name cannot be claimed")]
    public Task EmptyHintNamesAreNotClaimed() =>
        Arrange(() => new HintNameRegistry())
            .Act(registry =>
                (
                    claimed: registry.TryClaim(string.Empty),
                    unique: registry.TryClaim(""),
                    count: registry.Count
                )
            )
            .Assert(outcome => !outcome.claimed && !outcome.unique && outcome.count == 0);

    [Fact(DisplayName = "a hint name that is empty is refused, not invented")]
    public Task UniqueRefusesAnEmptyName() =>
        Arrange(() => new HintNameRegistry())
            .Act(registry =>
                {
                    try
                    {
                        registry.Unique(string.Empty);
                        return "no exception";
                    }
                    catch (ArgumentException exception)
                    {
                        return exception.ParamName;
                    }
                }
            )
            .Assert(parameter => parameter == "hintName");

    [Fact(DisplayName = "an option that is set is a value, not a guess")]
    public Task OptionsThatExistAreValues() =>
        Arrange(() => new FixedOptions(AllowEmpty))
            .Act(options => options.TryGetBool("firebreak_allow_empty", TestDescriptor))
            .Assert(result => result.IsOk && result.Unwrap());

    [Fact(DisplayName = "an option that is not a boolean is reported, not defaulted")]
    public Task BadOptionsAreReported() =>
        Arrange(() => new FixedOptions(InvalidAllowEmpty))
            .Act(options =>
                options
                    .TryGetBool("firebreak_allow_empty", TestDescriptor)
                    .ToDiagnostics()[0]
                    .GetMessage()
            )
            .Assert(message =>
                message
                == "Configuration failure: The firebreak_allow_empty option is set to 'yes'."
            );

    [Fact(DisplayName = "a missing option is reported with the key that is missing")]
    public Task MissingOptionsAreReported() =>
        Arrange(() => new FixedOptions(Nothing))
            .Act(options =>
                options
                    .TryGetString("firebreak_namespace", TestDescriptor)
                    .ToDiagnostics()[0]
                    .GetMessage()
            )
            .Assert(message =>
                message == "Configuration failure: The firebreak_namespace option is not set."
            );

    [Fact(DisplayName = "a quiet option check falls back instead of reporting")]
    public Task QuietOptionChecksFallBack() =>
        Arrange(() => new FixedOptions(NotABoolean))
            .Act(options => options.IsEnabled("firebreak_allow_empty", fallback: true))
            .Assert(enabled => enabled);
}
