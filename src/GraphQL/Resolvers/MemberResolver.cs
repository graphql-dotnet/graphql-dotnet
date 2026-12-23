using System.Linq.Expressions;
using System.Reflection;
using GraphQL.Reflection;
using GraphQL.Types;

namespace GraphQL.Resolvers;

/// <summary>
/// A precompiled field resolver for a specific <see cref="MethodInfo"/>, <see cref="PropertyInfo"/> or <see cref="FieldInfo"/>.
/// Returns the specified field or property, or for methods, calls the specified method (with the specified arguments)
/// and returns the value of the method.
/// </summary>
public class MemberResolver : IFieldResolver, IRequiresResolveFieldContextAccessor
{
    private readonly Func<IResolveFieldContext, ValueTask<object?>> _resolver;

    /// <summary>
    /// Initializes an instance for the specified field, using the specified instance expression to access the instance of the field.
    /// <br/><br/>
    /// An example of an instance expression would be as follows:
    /// <code>context =&gt; (TSourceType)context.Source</code>
    /// </summary>
    public MemberResolver(FieldInfo fieldInfo, LambdaExpression? instanceExpression)
    {
        if (fieldInfo == null)
            throw new ArgumentNullException(nameof(fieldInfo));
        if (instanceExpression == null && !fieldInfo.IsStatic)
            throw new ArgumentNullException(nameof(instanceExpression), "Instance methods require an instance expression.");

        if (instanceExpression != null && (
            instanceExpression.Parameters.Count != 1 ||
            instanceExpression.Parameters[0].Type != typeof(IResolveFieldContext) ||
            !fieldInfo.DeclaringType!.IsAssignableFrom(instanceExpression.ReturnType)))
        {
            throw new ArgumentException($"Source lambda must be of type Func<IResolveFieldContext, {fieldInfo.DeclaringType!.Name}>.", nameof(instanceExpression));
        }

        var methodCallExpr = Expression.MakeMemberAccess(
            fieldInfo.IsStatic ? null : instanceExpression!.Body,
            fieldInfo);

        var resolveFieldContextParameter = instanceExpression?.Parameters[0] ?? Expression.Parameter(typeof(IResolveFieldContext), "context");
        _resolver = BuildFieldResolver(resolveFieldContextParameter, methodCallExpr);
    }

    /// <summary>
    /// Initializes an instance for the specified property, using the specified instance expression to access the instance of the property.
    /// <br/><br/>
    /// An example of an instance expression would be as follows:
    /// <code>context =&gt; (TSourceType)context.Source</code>
    /// </summary>
    public MemberResolver(PropertyInfo propertyInfo, LambdaExpression? instanceExpression)
        : this((propertyInfo ?? throw new ArgumentNullException(nameof(propertyInfo))).GetMethod ?? throw new ArgumentException($"No 'get' method for the supplied {propertyInfo.Name} property.", nameof(propertyInfo)), instanceExpression, Array.Empty<LambdaExpression>())
    {
    }

    /// <summary>
    /// Initializes an instance for the specified method, using the specified instance expression to access the instance of the method,
    /// along with a list of arguments to be passed to the method. The method argument expressions must have return types that match
    /// those of the method arguments.
    /// <br/><br/>
    /// An example of an instance expression would be as follows:
    /// <code>context =&gt; (TSourceType)context.Source</code>
    /// </summary>
    public MemberResolver(MethodInfo methodInfo, LambdaExpression? instanceExpression, IList<LambdaExpression> methodArgumentExpressions)
    {
        if (methodInfo == null)
            throw new ArgumentNullException(nameof(methodInfo));
        if (instanceExpression == null && !methodInfo.IsStatic)
            throw new ArgumentNullException(nameof(instanceExpression), "Instance methods require an instance expression.");
        if (methodArgumentExpressions == null)
            throw new ArgumentNullException(nameof(methodArgumentExpressions));
        // verify that the expressions provided match the number of parameters
        var methodParameters = methodInfo.GetParameters();
        if (methodArgumentExpressions.Count != methodParameters.Length)
        {
            throw new InvalidOperationException("The number of expressions must equal the number of method parameters.");
        }
        if (instanceExpression != null && (
            instanceExpression.Parameters.Count != 1 ||
            instanceExpression.Parameters[0].Type != typeof(IResolveFieldContext) ||
            !methodInfo.DeclaringType!.IsAssignableFrom(instanceExpression.ReturnType)))
        {
            throw new ArgumentException($"Source lambda must be of type Func<IResolveFieldContext, {methodInfo.DeclaringType!.Name}>.", nameof(instanceExpression));
        }

        // create a parameter expression for IResolveFieldContext
        var resolveFieldContextParameter = Expression.Parameter(typeof(IResolveFieldContext), "context");

        // convert each of the provided lambda expressions and pull the expression bodies, replacing the existing lambda's
        // parameter with the new one, so each expression is using the same parameter
        var expressionBodies = new Expression[methodArgumentExpressions.Count];
        for (int i = 0; i < methodArgumentExpressions.Count; i++)
        {
            var expr = methodArgumentExpressions[i];
            if (expr.Parameters.Count != 1 || expr.Parameters[0].Type != typeof(IResolveFieldContext) || expr.ReturnType != methodParameters[i].ParameterType)
            {
                throw new InvalidOperationException($"A supplied expression is not a lambda delegate of type Func<IResolveFieldContext, {methodParameters[i].ParameterType.Name}>.");
            }
            expressionBodies[i] = expr.Body.Replace(expr.Parameters[0], resolveFieldContextParameter);
        }

        // create the method call expression
        var methodCallExpr =
            Expression.Call(
                methodInfo.IsStatic
                    ? null
                    : instanceExpression!.Body.Replace(
                        instanceExpression.Parameters[0],
                        resolveFieldContextParameter),
                methodInfo,
                expressionBodies);

        _resolver = BuildFieldResolver(resolveFieldContextParameter, methodCallExpr);

        // for methods, enable the context accessor
        RequiresResolveFieldContextAccessor = true;
    }

    /// <summary>
    /// Creates an appropriate resolver function based on the return type of the expression body.
    /// </summary>
    protected virtual Func<IResolveFieldContext, ValueTask<object?>> BuildFieldResolver(ParameterExpression resolveFieldContextParameter, Expression bodyExpression)
        => BuildFieldResolverInternal(resolveFieldContextParameter, bodyExpression);

    /// <inheritdoc cref="BuildFieldResolver(ParameterExpression, Expression)"/>
    internal static Func<IResolveFieldContext, ValueTask<object?>> BuildFieldResolverInternal(ParameterExpression resolveFieldContextParameter, Expression bodyExpression)
    {
        var valueTaskExpr = BuildUnionExpression(resolveFieldContextParameter, bodyExpression);

        if (valueTaskExpr != null)
        {
            // the body returns a C# union, and the expression reads it without boxing it
        }
        else if (bodyExpression.Type == typeof(ValueTask<object?>))
        {
            valueTaskExpr = bodyExpression;
        }
        else if (bodyExpression.Type == typeof(Task<object?>))
        {
            // e.g. valueTask = new ValueTask<object>(body);
            var valueTaskType = typeof(ValueTask<object?>);
            var constructor = valueTaskType.GetConstructor(new Type[] { typeof(Task<object?>) })!;
            valueTaskExpr = Expression.New(constructor, bodyExpression);
        }
        else if (bodyExpression.Type.IsGenericType)
        {
            var genericType = bodyExpression.Type.GetGenericTypeDefinition();
            if (genericType == typeof(ValueTask<>))
            {
                // e.g. valueTask = MarshalValueTask(body);
                var underlyingType = bodyExpression.Type.GetGenericArguments()[0];
                var method = _marshalValueTaskAsyncMethod.MakeGenericMethod(underlyingType);
                valueTaskExpr = Expression.Call(
                    method,
                    bodyExpression);
            }
            else if (genericType == typeof(Task<>))
            {
                // e.g. valueTask = MarshalTask(body);
                var underlyingType = bodyExpression.Type.GetGenericArguments()[0];
                var method = _marshalTaskAsyncMethod.MakeGenericMethod(underlyingType);
                valueTaskExpr = Expression.Call(
                    method,
                    bodyExpression);
            }
        }

        if (valueTaskExpr == null)
        {
            // convert the result to type object
            // e.g. var convert = (object)body;
            Expression convertExpr = bodyExpression.Type == typeof(object)
                ? bodyExpression
                : Expression.Convert(bodyExpression, typeof(object));

            // e.g. valueTask = new ValueTask<object>(convert);
            var valueTaskType = typeof(ValueTask<object?>);
            var constructor = valueTaskType.GetConstructor(new Type[] { typeof(object) })!;
            valueTaskExpr = Expression.New(constructor, convertExpr);
        }

        // create the lambda
        var lambdaExpr = Expression.Lambda<Func<IResolveFieldContext, ValueTask<object?>>>(
            valueTaskExpr,
            resolveFieldContextParameter);

        // compile the lambda expression
        return lambdaExpr.Compile();
    }

    private static readonly MethodInfo _marshalTaskAsyncMethod = typeof(MemberResolver).GetMethod(nameof(MarshalTaskAsync), BindingFlags.Static | BindingFlags.NonPublic)!;
    private static async ValueTask<object?> MarshalTaskAsync<T>(Task<T> task) => await task.ConfigureAwait(false);

    private static readonly MethodInfo _marshalValueTaskAsyncMethod = typeof(MemberResolver).GetMethod(nameof(MarshalValueTaskAsync), BindingFlags.Static | BindingFlags.NonPublic)!;
    private static async ValueTask<object?> MarshalValueTaskAsync<T>(ValueTask<T> task) => await task.ConfigureAwait(false);

    /// <summary>
    /// When the body returns a C# union struct, or a task of one, returns an expression that converts the result
    /// without boxing the struct. Returns <see langword="null"/> for any other body.
    /// </summary>
    private static Expression? BuildUnionExpression(ParameterExpression resolveFieldContextParameter, Expression bodyExpression)
    {
        var resultType = bodyExpression.Type;
        var method = _marshalUnionMethod;

        if (resultType.IsGenericType)
        {
            var genericType = resultType.GetGenericTypeDefinition();
            if (genericType == typeof(ValueTask<>))
            {
                method = _marshalUnionValueTaskAsyncMethod;
                resultType = resultType.GetGenericArguments()[0];
            }
            else if (genericType == typeof(Task<>))
            {
                method = _marshalUnionTaskAsyncMethod;
                resultType = resultType.GetGenericArguments()[0];
            }
        }

        if (!ClrUnionInfo.CanReadWithoutBoxing(resultType))
            return null;

        // e.g. valueTask = MarshalUnion(context, body);
        return Expression.Call(
            method.MakeGenericMethod(resultType),
            resolveFieldContextParameter,
            bodyExpression);
    }

    private static readonly MethodInfo _marshalUnionMethod = typeof(MemberResolver).GetMethod(nameof(MarshalUnion), BindingFlags.Static | BindingFlags.NonPublic)!;
    private static ValueTask<object?> MarshalUnion<T>(IResolveFieldContext context, T union) => new(ReadUnion(context, union));

    private static readonly MethodInfo _marshalUnionTaskAsyncMethod = typeof(MemberResolver).GetMethod(nameof(MarshalUnionTaskAsync), BindingFlags.Static | BindingFlags.NonPublic)!;
    private static async ValueTask<object?> MarshalUnionTaskAsync<T>(IResolveFieldContext context, Task<T> task) => ReadUnion(context, await task.ConfigureAwait(false));

    private static readonly MethodInfo _marshalUnionValueTaskAsyncMethod = typeof(MemberResolver).GetMethod(nameof(MarshalUnionValueTaskAsync), BindingFlags.Static | BindingFlags.NonPublic)!;
    private static async ValueTask<object?> MarshalUnionValueTaskAsync<T>(IResolveFieldContext context, ValueTask<T> task) => ReadUnion(context, await task.ConfigureAwait(false));

    private static object? ReadUnion<T>(IResolveFieldContext context, T union)
    {
        // the union may instead be mapped to another graph type, such as a custom scalar, which expects the union
        // itself; this is only known here, since the graph type of the field is resolved after the resolver is built
        if (context.FieldDefinition?.ResolvedType.AsClrUnionGraphType() == null)
            return union;

        return ClrUnionReader<T>.Read(union);
    }

    /// <inheritdoc/>
    public bool RequiresResolveFieldContextAccessor { get; }

    /// <inheritdoc/>
    public virtual ValueTask<object?> ResolveAsync(IResolveFieldContext context) => _resolver(context);
}
