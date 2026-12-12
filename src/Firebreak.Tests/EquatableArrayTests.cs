using System.Collections.Immutable;
using Firebreak;
#region Example

using static BunsenBurner.ArrangeActAssert;

#endregion

namespace Firebreak.Tests;

public class EquatableArrayTests
{
    [Fact(DisplayName = "an equatable array compares by content, not by reference")]
    public Task ComparesByContent() =>
        Arrange(() => (EquatableArray<int>.Create(1, 2, 3), EquatableArray<int>.Create(1, 2, 3)))
            .Act(pair =>
                pair.Item1.Equals(pair.Item2)
                && pair.Item1.GetHashCode() == pair.Item2.GetHashCode()
            )
            .Assert(equal => equal);

    [Fact(DisplayName = "different content is not equal")]
    public Task DifferentContentIsNotEqual() =>
        Arrange(() => (EquatableArray<int>.Create(1, 2), EquatableArray<int>.Create(1, 3)))
            .Act(pair => pair.Item1.Equals(pair.Item2))
            .Assert(equal => !equal);

    [Fact(DisplayName = "an equatable array enumerates in order")]
    public Task EnumeratesInOrder() =>
        Arrange(() => EquatableArray<string>.Create("a", "b", "c"))
            .Act(items => items.ToArray())
            .Assert(
                (_, values) =>
                {
                    Assert.Equal(3, values.Length);
                    Assert.Equal("a", values[0]);
                    Assert.Equal("c", values[2]);
                }
            );

    [Fact(DisplayName = "a default immutable array is treated as empty")]
    public Task DefaultImmutableArrayIsEmpty() =>
        Arrange(() => new EquatableArray<string>(default))
            .Act(items => (items.Count, items.IsEmpty))
            .Assert((_, state) => state.Item1 == 0 && state.Item2);

    [Fact(DisplayName = "an Err built from equal errors caches as the same value")]
    public Task ErrResultsCacheByValue() =>
        Arrange(() =>
                (
                    new Err<string>(
                        EquatableArray<GenerationError>.Create(
                            GenerationError.Unlocated(FirebreakDescriptors.InternalError, "same")
                        )
                    ),
                    new Err<string>(
                        EquatableArray<GenerationError>.Create(
                            GenerationError.Unlocated(FirebreakDescriptors.InternalError, "same")
                        )
                    )
                )
            )
            .Act(pair => pair.Item1.Equals(pair.Item2))
            .Assert(equal => equal);
}
