using System.Linq.Expressions;

namespace GraphQL.Reflection;

/// <summary>
/// Reads the value held by the active case of a C# union struct without boxing the struct.
/// <typeparamref name="TUnion"/> may also be a nullable union, which reads as <see langword="null"/> when it
/// has no value.
/// </summary>
/// <remarks>
/// Only use this for a type that <see cref="ClrUnionInfo.CanReadWithoutBoxing(Type)"/> accepts.
/// </remarks>
internal static class ClrUnionReader<TUnion>
{
    /// <summary>
    /// Returns the value held by the active case of the specified union.
    /// </summary>
    public static Func<TUnion, object?> Read { get; } = Create();

    private static Func<TUnion, object?> Create()
    {
        var parameter = Expression.Parameter(typeof(TUnion), "union");
        var underlyingType = Nullable.GetUnderlyingType(typeof(TUnion));
        var property = ClrUnionInfo.Find(underlyingType ?? typeof(TUnion))!.ValueProperty!;

        Expression body;
        if (underlyingType == null)
        {
            // union => union.Value
            body = Expression.Property(parameter, property);
        }
        else
        {
            // union => union != null ? ((TUnderlying)union).Value : null
            body = Expression.Condition(
                Expression.NotEqual(parameter, Expression.Constant(null, typeof(TUnion))),
                Expression.Property(Expression.Convert(parameter, underlyingType), property),
                Expression.Constant(null, typeof(object)));
        }

        return Expression.Lambda<Func<TUnion, object?>>(body, parameter).Compile();
    }
}
