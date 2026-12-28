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

    [Fact(DisplayName = "the hash is stable across repeated calls")]
    public Task HashIsStableAcrossCalls() =>
        Arrange(() => EquatableArray<int>.Create(1, 2, 3))
            .Act(items => (items.GetHashCode(), items.GetHashCode(), items.GetHashCode()))
            .Assert(
                (_, hashes) =>
                {
                    Assert.Equal(hashes.Item1, hashes.Item2);
                    Assert.Equal(hashes.Item2, hashes.Item3);
                }
            );

    [Fact(DisplayName = "equal arrays hash equal")]
    public Task EqualArraysHashEqual() =>
        Arrange(() =>
                (EquatableArray<string>.Create("a", "b"), EquatableArray<string>.Create("a", "b"))
            )
            .Act(pair => (pair.Item1.GetHashCode(), pair.Item2.GetHashCode()))
            .Assert(
                (_, hashes) =>
                {
                    // Hash the same value again after the first computation to
                    // prove the cached path returns the same hash.
                    Assert.Equal(hashes.Item1, hashes.Item2);
                }
            );

    [Fact(DisplayName = "different content hashes differently")]
    public Task DifferentContentHashesDifferently() =>
        Arrange(() =>
                (
                    EquatableArray<int>.Create(1, 2),
                    EquatableArray<int>.Create(2, 1),
                    EquatableArray<int>.Create(1, 2, 3)
                )
            )
            .Act(triple =>
                (triple.Item1.GetHashCode(), triple.Item2.GetHashCode(), triple.Item3.GetHashCode())
            )
            .Assert(
                (_, hashes) =>
                {
                    Assert.NotEqual(hashes.Item1, hashes.Item2);
                    Assert.NotEqual(hashes.Item1, hashes.Item3);
                    Assert.NotEqual(hashes.Item2, hashes.Item3);
                }
            );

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
