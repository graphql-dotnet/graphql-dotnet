using System.Collections.Concurrent;
using System.Reflection;

namespace GraphQL;

internal static class OptionalTypes
{
    private static readonly ConcurrentDictionary<Type, ConstructorInfo> _types = new();
    private static readonly ConcurrentDictionary<Assembly, byte> _assemblies = new();

    static OptionalTypes()
    {
        RegisterType(typeof(Optional<>));
        // Subscribe first so assemblies loaded during discovery are also included.
        AppDomain.CurrentDomain.AssemblyLoad += (_, args) => RegisterAssembly(args.LoadedAssembly);
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            RegisterAssembly(assembly);

        static void RegisterType(Type type)
            => _types.TryAdd(type, type.GetConstructor(type.GetGenericArguments())!);

        static void RegisterAssembly(Assembly assembly)
        {
            if (!_assemblies.TryAdd(assembly, 0))
                return;

            var attributes = assembly.GetCustomAttributes<OptionalTypeAttribute>()
                .Concat(assembly.GetModules().SelectMany(module => module.GetCustomAttributes<OptionalTypeAttribute>()));
            foreach (var attribute in attributes)
                RegisterType(attribute.OptionalType);
        }
    }

    public static bool IsOptionalType(Type type)
        => type.IsGenericType && _types.ContainsKey(type.GetGenericTypeDefinition());

    public static InvalidOperationException CreateNullableInputWrapperException(Type type, MemberInfo? member = null)
    {
        var wrapper = type.GetGenericTypeDefinition().GetFriendlyName();
        return new($"{InputLocation(type, member)} uses a nullable {wrapper} wrapper. Use a single {wrapper} wrapper around the nullable value.");
    }

    public static InvalidOperationException CreateNonNullableInputValueException(Type type, MemberInfo? member = null)
    {
        var wrapper = type.GetGenericTypeDefinition().GetFriendlyName();
        return new($"{InputLocation(type, member)} requires a nullable type argument for {wrapper}. Use a single {wrapper} wrapper around the nullable value.");
    }

    private static string InputLocation(Type type, MemberInfo? member)
        => member == null
            ? $"Input type '{type.GetFriendlyName()}'"
            : $"Input member '{member.DeclaringType?.GetFriendlyName()}.{member.Name}'";

    public static ConstructorInfo GetValueConstructor(Type type)
        // Resolve the generic constructor even if another overload has the same closed parameter type.
        => (ConstructorInfo)MethodBase.GetMethodFromHandle(_types[type.GetGenericTypeDefinition()].MethodHandle, type.TypeHandle)!;
}
