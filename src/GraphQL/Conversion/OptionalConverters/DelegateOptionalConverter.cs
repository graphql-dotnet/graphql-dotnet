namespace GraphQL.Conversion;

internal sealed class DelegateOptionalConverter<TOptional, TValue>(
    Func<TOptional> createUnspecified, Func<TValue, TOptional> createSpecified) : IOptionalConverter
{
    public object CreateUnspecified() => createUnspecified()!;

    public object CreateSpecified(object? value) => createSpecified(value == null ? default! : (TValue)value)!;
}
