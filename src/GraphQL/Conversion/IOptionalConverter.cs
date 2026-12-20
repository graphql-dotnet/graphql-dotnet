namespace GraphQL.Conversion;

/// <summary>
/// Creates values of a specific closed optional wrapper type.
/// </summary>
public interface IOptionalConverter
{
    /// <summary>
    /// Creates an optional wrapper for an omitted value.
    /// </summary>
    public object CreateUnspecified();

    /// <summary>
    /// Creates an optional wrapper for a supplied value, including <see langword="null"/>.
    /// </summary>
    /// <param name="value">The supplied value, already converted to the wrapper's payload type.</param>
    public object CreateSpecified(object? value);
}
