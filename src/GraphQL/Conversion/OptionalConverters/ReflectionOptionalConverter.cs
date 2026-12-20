using System.Reflection;

namespace GraphQL.Conversion;

internal sealed class ReflectionOptionalConverter : IOptionalConverter
{
    private readonly Func<object> _createUnspecified;
    private readonly ConstructorInfo _valueConstructor;

    [RequiresUnreferencedCode("Uses constructors of a closed optional wrapper type that may be trimmed.")]
    public ReflectionOptionalConverter(Type wrapperType)
    {
        _createUnspecified = () => Activator.CreateInstance(wrapperType)!;
        _valueConstructor = OptionalTypes.GetValueConstructor(wrapperType);
    }

    public object CreateUnspecified() => _createUnspecified();

    public object CreateSpecified(object? value) => _valueConstructor.Invoke([value]);
}
