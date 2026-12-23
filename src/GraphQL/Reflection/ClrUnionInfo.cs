using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace GraphQL.Reflection;

/// <summary>
/// Reflected metadata for a C# union type, i.e. the type the compiler emits for a <c>union</c> declaration.
/// </summary>
/// <remarks>
/// The compiler marks the emitted type with <c>System.Runtime.CompilerServices.UnionAttribute</c>, but the
/// definition of that attribute comes from either the target framework or from a polyfill compiled into the
/// declaring assembly, so every assembly may hold its own distinct copy of it. The marker is therefore
/// matched by full name rather than through a compile time type reference. That is also the only option
/// available here, since this library targets frameworks that predate the attribute entirely.
/// <br/><br/>
/// For the same reason the active case is read through the conventional public <c>object Value</c> property
/// rather than through <c>System.Runtime.CompilerServices.IUnion</c>, which the compiler documents as
/// optional to implement.
/// </remarks>
internal sealed class ClrUnionInfo
{
    private const string UNION_ATTRIBUTE_NAME = "UnionAttribute";
    private const string UNION_ATTRIBUTE_FULL_NAME = "System.Runtime.CompilerServices.UnionAttribute";
    private const string VALUE_PROPERTY_NAME = "Value";

    private static readonly ConcurrentDictionary<Type, ClrUnionInfo?> _cache = new();

    private readonly Func<object, object?>? _valueAccessor;
    private readonly Type _unionType;

    private ClrUnionInfo(Type unionType, IReadOnlyList<Type> caseTypes, PropertyInfo? valueProperty)
    {
        _unionType = unionType;
        CaseTypes = caseTypes;
        ValueProperty = valueProperty;
        if (valueProperty != null)
            _valueAccessor = CreateValueAccessor(valueProperty, IsDynamicCodeCompiled);
    }

    /// <summary>
    /// The CLR type of each case of the union, in declaration order.
    /// </summary>
    public IReadOnlyList<Type> CaseTypes { get; }

    /// <summary>
    /// The conventional <c>object Value</c> property, or <see langword="null"/> when the union does not expose it.
    /// </summary>
    public PropertyInfo? ValueProperty { get; }

    // lambdas are only compiled when the runtime can compile them, i.e. not under AOT
    private static bool IsDynamicCodeCompiled =>
#if NETSTANDARD2_0
        true;
#else
        RuntimeFeature.IsDynamicCodeCompiled;
#endif

    /// <summary>
    /// Returns metadata for the specified type, or <see langword="null"/> when it is not a C# union.
    /// The result is cached, so types that are not unions cost a single dictionary lookup thereafter.
    /// </summary>
    public static ClrUnionInfo? Find(Type type) => _cache.GetOrAdd(type ?? throw new ArgumentNullException(nameof(type)), Create);

    /// <inheritdoc cref="Find(Type)"/>
    public static bool IsUnion(Type type) => Find(type) != null;

    /// <summary>
    /// Returns whether <see cref="ClrUnionReader{TUnion}"/> can be used for the specified type, which has to be
    /// a union struct, or a nullable one, on a runtime that can compile lambdas.
    /// </summary>
    public static bool CanReadWithoutBoxing(Type type)
    {
        var unionType = Nullable.GetUnderlyingType(type) ?? type;
        return unionType.IsValueType && IsDynamicCodeCompiled && Find(unionType)?.ValueProperty != null;
    }

    /// <summary>
    /// Returns the value held by the active case of the specified union instance, or <see langword="null"/>
    /// when the union holds no value.
    /// </summary>
    public object? GetValue(object union)
    {
        if (_valueAccessor == null)
        {
            throw new InvalidOperationException($"The union type '{_unionType.GetFriendlyName()}' does not expose a public 'object Value' property, so the value of its active case cannot be read.");
        }

        return _valueAccessor(union);
    }

    private static ClrUnionInfo? Create(Type type)
    {
        if (!IsMarkedAsUnion(type))
            return null;

        return new ClrUnionInfo(type, GetCaseTypes(type), FindValueProperty(type));
    }

    private static bool IsMarkedAsUnion(Type type)
    {
        foreach (var data in type.GetCustomAttributesData())
        {
            var attributeType = data.AttributeType;
            // Name is compared before FullName because FullName allocates for constructed and nested types
            if (attributeType.Name == UNION_ATTRIBUTE_NAME && attributeType.FullName == UNION_ATTRIBUTE_FULL_NAME)
                return true;
        }

        return false;
    }

    /// <summary>
    /// The compiler emits one public single-parameter constructor per case, so the cases are read back from
    /// those constructors. Parameters of a compiler generated type are skipped, as are duplicates, which a
    /// union declaring both <c>T</c> and <c>T?</c> for a reference type produces.
    /// </summary>
    private static IReadOnlyList<Type> GetCaseTypes(Type type)
    {
        var caseTypes = new List<Type>();

        foreach (var constructor in type.GetConstructors(BindingFlags.Public | BindingFlags.Instance))
        {
            var parameters = constructor.GetParameters();
            if (parameters.Length != 1)
                continue;

            var caseType = parameters[0].ParameterType;
            if (caseType.IsByRef ||
                caseType.GetCustomAttribute<CompilerGeneratedAttribute>() != null ||
                caseTypes.Contains(caseType))
                continue;

            caseTypes.Add(caseType);
        }

        return caseTypes;
    }

    private static PropertyInfo? FindValueProperty(Type type)
    {
        var property = type.GetProperty(VALUE_PROPERTY_NAME, BindingFlags.Public | BindingFlags.Instance);
        if (property == null ||
            property.PropertyType != typeof(object) ||
            !(property.GetMethod?.IsPublic ?? false) ||
            property.GetIndexParameters().Length > 0)
            return null;

        return property;
    }

    /// <summary>
    /// Creates a delegate that reads the specified property from a boxed union, either by compiling a lambda or
    /// through reflection.
    /// </summary>
    internal static Func<object, object?> CreateValueAccessor(PropertyInfo property, bool compile)
    {
        if (!compile)
            return _ => property.GetValue(_);

        var parameter = Expression.Parameter(typeof(object), "union");
        var body = Expression.Property(Expression.Convert(parameter, property.DeclaringType!), property);
        return Expression.Lambda<Func<object, object?>>(body, parameter).Compile();
    }
}
