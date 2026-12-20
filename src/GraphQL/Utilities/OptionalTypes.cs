using System.Collections.Concurrent;
using System.Reflection;

namespace GraphQL;

/// <summary>
/// Maintains the registry of optional input wrappers and their value constructors.
/// </summary>
/// <remarks>
/// The registry includes <see cref="Optional{T}"/> and wrappers registered with an assembly or module
/// <see cref="OptionalTypeAttribute"/>.
/// </remarks>
internal static class OptionalTypes
{
    private static readonly ConcurrentDictionary<Type, ConstructorInfo> _types = new();
    private static readonly ConcurrentDictionary<Assembly, byte> _assemblies = new();

    static OptionalTypes()
    {
        RegisterType(new OptionalTypeAttribute(typeof(Optional<>)));
        // Subscribe first so assemblies loaded during discovery are also included.
        AppDomain.CurrentDomain.AssemblyLoad += (_, args) => RegisterAssembly(args.LoadedAssembly);
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            RegisterAssembly(assembly);

        static void RegisterType(OptionalTypeAttribute attribute)
            => _types.TryAdd(attribute.OptionalType, attribute.ValueConstructor);

        static void RegisterAssembly(Assembly assembly)
        {
            if (!_assemblies.TryAdd(assembly, 0))
                return;

            var attributes = assembly.GetCustomAttributes<OptionalTypeAttribute>()
                .Concat(assembly.GetModules().SelectMany(module => module.GetCustomAttributes<OptionalTypeAttribute>()));
            foreach (var attribute in attributes)
                RegisterType(attribute);
        }
    }

    /// <summary>
    /// Determines whether a CLR type is a registered optional wrapper.
    /// </summary>
    /// <param name="type">The CLR type to inspect.</param>
    /// <returns><see langword="true"/> if the generic type definition is registered as an optional wrapper.</returns>
    public static bool IsOptionalType(Type type)
        => type.IsGenericType && _types.ContainsKey(type.GetGenericTypeDefinition());

    /// <summary>
    /// Creates an exception for a nullable optional input wrapper.
    /// </summary>
    /// <param name="type">The underlying registered wrapper type.</param>
    /// <param name="member">The input member being inferred, if available.</param>
    /// <returns>The exception describing the invalid input declaration.</returns>
    public static InvalidOperationException CreateNullableInputWrapperException(Type type, MemberInfo? member = null)
    {
        var wrapper = type.GetGenericTypeDefinition().GetFriendlyName();
        return new($"{InputLocation(type, member)} uses a nullable {wrapper} wrapper. Use a single {wrapper} wrapper around the nullable value.");
    }

    /// <summary>
    /// Creates an exception for an optional input wrapper with a non-nullable type argument.
    /// </summary>
    /// <param name="type">The registered wrapper type.</param>
    /// <param name="member">The input member being inferred, if available.</param>
    /// <returns>The exception describing the invalid input declaration.</returns>
    public static InvalidOperationException CreateNonNullableInputValueException(Type type, MemberInfo? member = null)
    {
        var wrapper = type.GetGenericTypeDefinition().GetFriendlyName();
        return new($"{InputLocation(type, member)} requires a nullable type argument for {wrapper}. Use a single {wrapper} wrapper around the nullable value.");
    }

    private static string InputLocation(Type type, MemberInfo? member)
        => member == null
            ? $"Input type '{type.GetFriendlyName()}'"
            : $"Input member '{member.DeclaringType?.GetFriendlyName()}.{member.Name}'";

    /// <summary>
    /// Gets the constructor used to create an optional wrapper for a supplied input value.
    /// </summary>
    /// <param name="type">The closed CLR type of a registered optional wrapper.</param>
    /// <returns>The constructor that accepts the wrapper's generic type argument.</returns>
    [RequiresUnreferencedCode("Uses the value constructor of a closed optional wrapper type that may be trimmed.")]
    public static ConstructorInfo GetValueConstructor(Type type)
    {
        if (!type.IsConstructedGenericType || !_types.TryGetValue(type.GetGenericTypeDefinition(), out var openConstructor))
            throw new ArgumentException($"'{type.GetFriendlyName()}' must be a closed registered optional wrapper.", nameof(type));

        // Resolve the generic constructor even if another overload has the same closed parameter type.
        return (ConstructorInfo)MethodBase.GetMethodFromHandle(openConstructor.MethodHandle, type.TypeHandle)!;
    }
}
