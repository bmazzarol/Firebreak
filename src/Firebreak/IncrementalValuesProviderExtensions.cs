using Microsoft.CodeAnalysis;

namespace Firebreak;

/// <summary>
/// Helpers for the provider half of an incremental generator.
/// </summary>
public static class IncrementalValuesProviderExtensions
{
    /// <summary>
    /// Collects the provider's results into the values that succeeded and the
    /// failures that did not.
    /// </summary>
    /// <param name="source">The provider of results.</param>
    /// <typeparam name="T">The value type.</typeparam>
    /// <returns>A provider of the partitioned outcome.</returns>
    public static IncrementalValueProvider<PartitionedResult<T>> PartitionResults<T>(
        this IncrementalValuesProvider<Result<T>> source
    )
    {
        return source.Collect().Select((results, _) => Result.Partition(results));
    }
}
