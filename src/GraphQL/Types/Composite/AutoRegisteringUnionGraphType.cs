using System.Collections.Concurrent;
using GraphQL.Reflection;

namespace GraphQL.Types;

/// <summary>
/// Implemented by a graph type that represents a C# union, whose values are unwrapped to the value held by
/// the active case before the object graph type for them is selected.
/// </summary>
internal interface IClrUnionGraphType
{
    /// <summary>
    /// Returns the value held by the active case of the specified union instance, or <see langword="null"/>
    /// when the union holds no value. Any other value is returned as is, since the field resolver may already
    /// have returned the value of the active case.
    /// </summary>
    object? GetCaseValue(object value);
}

internal static class ClrUnionGraphTypeExtensions
{
    /// <summary>
    /// Returns the graph type, or the graph type it wraps when it is non-null, if that represents a C# union.
    /// </summary>
    public static IClrUnionGraphType? AsClrUnionGraphType(this IGraphType? graphType)
    {
        if (graphType is NonNullGraphType nonNullType)
            graphType = nonNullType.ResolvedType;

        return graphType as IClrUnionGraphType;
    }
}

internal static class AutoRegisteringUnionGraphType
{
    public static ConcurrentDictionary<Type, UnionGraphType> ReflectionCache { get; } = new();
}

/// <summary>
/// Allows you to automatically register a GraphQL union graph type for a C# <c>union</c> type, where each
/// case of the union becomes a possible type of the GraphQL union.
/// <br/><br/>
/// Since a GraphQL union may only contain object types, every case of the union must map to an object graph
/// type. A case that maps to a scalar, enumeration or list &#8212; for instance the <c>int</c> case of
/// <c>union IntOrString(int, string)</c> &#8212; has no representation in GraphQL and is reported when the
/// schema is initialized.
/// <br/><br/>
/// A field returning a union resolves to the value held by its active case, so the object graph type
/// selected during execution is the graph type of that value rather than of the union itself.
/// </summary>
public class AutoRegisteringUnionGraphType<[NotAGraphType] TSourceType> : UnionGraphType, IClrUnionGraphType
{
    private readonly ClrUnionInfo _unionInfo;

    /// <summary>
    /// Creates a GraphQL union graph type from <typeparamref name="TSourceType"/>.
    /// <br/><br/>
    /// When <see cref="GlobalSwitches.EnableReflectionCaching"/> is enabled (typically for scoped schemas),
    /// be sure to place any custom initialization code within <see cref="ConfigureGraph"/> so that the instance
    /// will be cached with the customizations, except when using <see cref="UnionGraphType.AddPossibleType(IObjectGraphType)">AddPossibleType</see>,
    /// <see cref="UnionGraphType.PossibleTypes">PossibleTypes</see> or <see cref="UnionGraphType.ResolveType">ResolveType</see> as these values cannot be cached.
    /// </summary>
    public AutoRegisteringUnionGraphType()
        : this(
            GlobalSwitches.EnableReflectionCaching && AutoRegisteringUnionGraphType.ReflectionCache.TryGetValue(typeof(TSourceType), out var cacheEntry)
                ? (AutoRegisteringUnionGraphType<TSourceType>?)cacheEntry
                : null,
            GlobalSwitches.EnableReflectionCaching)
    {
    }

    internal AutoRegisteringUnionGraphType(AutoRegisteringUnionGraphType<TSourceType>? cloneFrom, bool cache)
        : base(cloneFrom)
    {
        _unionInfo = ClrUnionInfo.Find(typeof(TSourceType))
            ?? throw new ArgumentOutOfRangeException(nameof(TSourceType), $"The type '{typeof(TSourceType).GetFriendlyName()}' is not a C# union type. Only a type declared with the 'union' keyword can be registered as an {nameof(AutoRegisteringUnionGraphType<TSourceType>)}.");

        // if copying a cached instance, just return the instance
        if (cloneFrom != null)
            return;

        Name = typeof(TSourceType).GraphQLName();
        // a union graph type is not a ComplexGraphType, which is where these are normally picked up
        Description ??= typeof(TSourceType).Description();
        DeprecationReason ??= typeof(TSourceType).ObsoleteMessage();
        ConfigureGraph();

        foreach (var caseType in _unionInfo.CaseTypes)
        {
            Type(typeof(GraphQLClrOutputTypeReference<>).MakeGenericType(caseType));
        }

        // cache the instance if reflection caching is enabled
        if (cache && PossibleTypes.Count == 0 && ResolveType == null)
            AutoRegisteringUnionGraphType.ReflectionCache[typeof(TSourceType)] = new AutoRegisteringUnionGraphType<TSourceType>(this, false);
    }

    object? IClrUnionGraphType.GetCaseValue(object value)
    {
        if (value is TSourceType)
            return _unionInfo.GetValue(value);

        return value;
    }

    /// <inheritdoc cref="AutoRegisteringObjectGraphType{TSourceType}.ConfigureGraph"/>
    protected virtual void ConfigureGraph()
    {
        AutoRegisteringHelper.ApplyGraphQLAttributes<TSourceType>(this);
    }
}
