using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using GraphQL.Conversion;
using GraphQL.Types;

namespace GraphQL;

public static partial class ObjectExtensions
{
    /// <summary>
    /// Compiles a function to convert a dictionary to an object based on a specified <see cref="IInputObjectGraphType"/> instance.
    /// The compiled function assumes the passed dictionary object is not <see langword="null"/>.
    /// </summary>
    public static Func<IDictionary<string, object?>, object> CompileToObject(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors | DynamicallyAccessedMemberTypes.PublicFields | DynamicallyAccessedMemberTypes.PublicProperties)]
        Type sourceType,
        IInputObjectGraphType graphType)
    {
        var conv = ValueConverter.GetConversion(typeof(IDictionary<string, object?>), sourceType);
        if (conv != null)
            return conv;

        var info = GetReflectionInformation(sourceType, graphType);
        try
        {
            return CompileToObject(info);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Failed to compile input object conversion for CLR type '{sourceType.GetFriendlyName()}' and graph type '{graphType}': {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Compiles a function to convert a dictionary to an object based on a specified <see cref="ReflectionInfo"/> instance.
    /// </summary>
    private static Func<IDictionary<string, object?>, object> CompileToObject(ReflectionInfo info)
    {
        var bestConstructor = info.Constructor;
        var ctorFields = info.CtorFields;
        var members = info.MemberFields;

        // T obj;
        var objParam = Expression.Variable(info.Type, "obj");

        // obj = new T(...) { ... };
        var expressions = new List<Expression>(members.Count(x => !x.IsRequired && !x.IsInitOnly) + 2)
        {
            Expression.Assign(
                objParam,
                Expression.MemberInit(
                    bestConstructor == null
                        ? Expression.New(info.Type) // implicit public parameterless constructor of structs
                        : Expression.New(bestConstructor, ctorFields.Select(GetExpressionForCtorParameter)),
                    members.Where(x => x.IsRequired || x.IsInitOnly).Select(GetBindingForMember)))
        };

        // Assign the remaining fields and properties after constructing the object.
        foreach (var member in members.Where(x => !x.IsRequired && !x.IsInitOnly))
        {
            expressions.Add(ConditionallySetMember(objParam, member));
        }

        // return obj;
        expressions.Add(objParam);

        var block = Expression.Block(new[] { objParam }, expressions);

        // build the lambda
        var lambda = Expression.Lambda<Func<IDictionary<string, object?>, object>>(
            Expression.Convert(block, typeof(object)),
            _dictionaryParam);

        // compile the lambda and return it
        return lambda.Compile();

        static Expression GetExpressionForCtorParameter(ReflectionInfo.CtorParameterInfo member)
        {
            if (member.Key == null)
                return Expression.Constant(member.ParameterInfo.DefaultValue, member.ParameterInfo.ParameterType);

            return GetCoerceOrDefault(
                member.Key,
                member.ParameterInfo.ParameterType,
                member.GraphType!,
                member.ParameterInfo.Name!);
        }

        static MemberAssignment GetBindingForMember(ReflectionInfo.MemberFieldInfo member)
        {
            var type = member.Member is PropertyInfo propertyInfo ? propertyInfo.PropertyType : ((FieldInfo)member.Member).FieldType;

            return Expression.Bind(
                member.Member,
                GetCoerceOrDefault(member.Key, type, member.GraphType, member.Member.Name));
        }

        static Expression GetCoerceOrDefault(string key, Type type, IGraphType graphType, string fieldName)
        {
            // The lookup reports key presence separately from the value, so a supplied null
            // reaches coercion. An omitted optional uses the wrapper's parameterless constructor.
            // CoerceExpression stands for the conversion it emits. isOptional is known when building the tree.
            /*
             * ValueTuple<object?, bool> value;
             * T ret;
             * value = GetOrDefaultImplementation(dic, key);
             * if (value.Item2)
             * {
             *     ret = CoerceExpression<T>(value.Item1, member.MemberType, member.GraphType);
             * }
             * else
             * {
             *     ret = isOptional ? new T() : default(T);
             * }
             * return ret;
             */
            var param = Expression.Variable(typeof(ValueTuple<object?, bool>), "value");
            var ret = Expression.Variable(type, "ret");
            return Expression.Block(
                new[] { param, ret },
                Expression.Assign(
                    param,
                    Expression.Call(_getOrDefaultMethod, _dictionaryParam, Expression.Constant(key, typeof(string)))),
                Expression.IfThenElse(
                    Expression.Equal(
                        Expression.MakeMemberAccess(param, typeof(ValueTuple<object?, bool>).GetField("Item2")!),
                        Expression.Constant(true)),
                    Expression.Assign(
                        ret,
                        CoerceExpression(
                            Expression.MakeMemberAccess(param, typeof(ValueTuple<object?, bool>).GetField("Item1")!),
                            type,
                            graphType,
                            false,
                            fieldName)),
                    Expression.Assign(ret, OptionalTypes.IsOptionalType(type) ? Expression.New(type) : Expression.Default(type))),
                ret);
        }

        static Expression ConditionallySetMember(ParameterExpression objParam, ReflectionInfo.MemberFieldInfo member)
        {
            var type = member.Member is PropertyInfo propertyInfo ? propertyInfo.PropertyType : ((FieldInfo)member.Member).FieldType;

            // Always assign optional members. A missing key replaces any initializer value
            // with a wrapper in its unspecified state.
            if (OptionalTypes.IsOptionalType(type))
            {
                return Expression.Assign(
                    Expression.MakeMemberAccess(objParam, member.Member),
                    GetCoerceOrDefault(member.Key, type, member.GraphType, member.Member.Name));
            }

            // For ordinary members, assign only when the dictionary contains the key.
            /*
             * ValueTuple<object?, bool> value;
             * value = GetOrDefaultImplementation(dic, key);
             * if (value.Item2)
             * {
             *     obj.Member = CoerceExpression(value.Item1, type, member.GraphType, false, member.Member.Name);
             * }
             */
            var param = Expression.Variable(typeof(ValueTuple<object?, bool>), "value");
            return Expression.Block(
                [param],
                Expression.Assign(
                    param,
                    Expression.Call(_getOrDefaultMethod, _dictionaryParam, Expression.Constant(member.Key, typeof(string)))),
                Expression.IfThen(
                    Expression.Equal(
                        Expression.MakeMemberAccess(param, typeof(ValueTuple<object?, bool>).GetField("Item2")!),
                        Expression.Constant(true)),
                    Expression.Assign(
                        Expression.MakeMemberAccess(objParam, member.Member),
                        CoerceExpression(
                            Expression.MakeMemberAccess(param, typeof(ValueTuple<object?, bool>).GetField("Item1")!),
                            type,
                            member.GraphType,
                            false,
                            member.Member.Name))));
        }

        static Expression CoerceExpression(Expression expr, Type type, IGraphType graphType, bool asObject, string fieldName)
        {
            // An object target accepts the input as-is, with boxing if needed.
            if (type == typeof(object))
                return expr.Type == typeof(object) ? expr : Expression.Convert(expr, typeof(object));

            // List conversion stores results in an object array, so those branches return object.
            var returnType = asObject ? typeof(object) : type;
            var param = Expression.Parameter(expr.Type, "param");
            Expression coerced;

            if (OptionalTypes.IsOptionalType(type))
            {
                // The GraphQL type describes the payload. Coerce it with the same graph type,
                // then invoke the wrapper's value constructor even when the supplied value is null.
                var valueType = type.GetGenericArguments()[0];
                coerced = Expression.New(
                    OptionalTypes.GetValueConstructor(type),
                    CoerceExpression(param, valueType, graphType, false, fieldName));
                if (asObject)
                    coerced = Expression.Convert(coerced, typeof(object));
            }
            else
            {
                // For ordinary targets, null becomes the default of the result type.
                // Only non-null values reach the conversion logic below.
                coerced = Expression.Condition(
                    Expression.Equal(param, Expression.Constant(null, param.Type)),
                    Expression.Default(returnType),
                    CoerceExpressionInternal(param, type, graphType, asObject, fieldName));
            }

            // Evaluate the input once. A value already assignable to the requested CLR type,
            // including an existing wrapper, passes through without coercion.
            return Expression.Block(
                [param],
                Expression.Assign(param, expr),
                Expression.Condition(
                    Expression.TypeIs(param, type),
                    param.Type == returnType ? param : Expression.Convert(param, returnType),
                    coerced));
        }

        static Expression CoerceExpressionInternal(Expression expr, Type type, IGraphType graphType, bool asObject, string fieldName)
        {
            // unwrap non-null graph type
            graphType = graphType is NonNullGraphType nonNullGraphType
                ? nonNullGraphType.ResolvedType ?? throw new InvalidOperationException($"ResolvedType is null for graph type '{nonNullGraphType}'.")
                : graphType;

            if (graphType is ListGraphType listGraphType)
            {
                var elementGraphType = listGraphType.ResolvedType ?? throw new InvalidOperationException($"ResolvedType is null for graph type '{listGraphType}'.");
                // create an expression that represents this:
                // var expr2 = ((IEnumerable)expr).ToObjectArray();
                // for (int i = 0; i < expr2.Length; i++)
                // {
                //     expr2[i] = CoerceExpression(elementType, expr2[i]);
                // }
                // ret = listConverter.GetConversion(type, elementType)(expr);

                IListConverter listConverter;
                try
                {
                    listConverter = ValueConverter.GetListConverter(type);
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException($"Failed to retrieve a list converter for type '{type.GetFriendlyName()}' for the list graph type '{graphType}' on field '{fieldName}': {ex.Message}", ex);
                }
                var underlyingType = Nullable.GetUnderlyingType(listConverter.ElementType) ?? listConverter.ElementType;
                Expression<Func<object?[], object>> converterExpression = (arg) => listConverter.Convert(arg);
                var arrayVariable = Expression.Variable(typeof(object?[]), "expr2");
                Expression ret = Expression.Block(
                    [arrayVariable],
                    Expression.Assign(arrayVariable, Expression.Call(_convertToObjectArrayMethod, expr)),
                    UpdateArray(arrayVariable, (loopVar) => CoerceExpression(loopVar, underlyingType, elementGraphType, true, fieldName)),
                    Expression.Invoke(converterExpression, arrayVariable));

                if (!asObject)
                    ret = Expression.Convert(ret, type);

                return ret;
            }

            return !asObject
                ? Expression.Call(_getPropertyValueTypedMethod.MakeGenericMethod(type), expr, Expression.Constant(graphType))
                : Expression.Call(_getPropertyValueUntypedMethod, Expression.Constant(type), expr, Expression.Constant(graphType));
        }
    }

    private static readonly MethodInfo _convertToObjectArrayMethod = typeof(ObjectExtensions).GetMethod(nameof(ConvertToObjectArray), BindingFlags.NonPublic | BindingFlags.Static)!;
    private static object?[] ConvertToObjectArray(object list)
    {
        if (list is IEnumerable enumerable)
            return enumerable.ToObjectArray();

        throw new InvalidOperationException($"Cannot coerce collection of type '{list?.GetType().GetFriendlyName()}' to IEnumerable.");
    }

    private static readonly MethodInfo _getPropertyValueUntypedMethod = typeof(ObjectExtensions).GetMethod(nameof(GetPropertyValueUntyped), BindingFlags.NonPublic | BindingFlags.Static)!;
    private static object? GetPropertyValueUntyped(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicConstructors | DynamicallyAccessedMemberTypes.PublicFields)]
        Type returnType, object? value, IGraphType mappedType)
    {
        // CoerceExpression already contains short-circuit logic for null and type compatibility

        // in the rare circumstance that the value is not a compatible type,
        //   use the reflection-based converter for object types, and
        //   the value converter for value types

        // note that during literal/variable parsing, input object graph types
        //   are typically already converted to the correct type, as ParseDictionary
        //   is called during parsing, so this code path would not normally be hit.

        // matches only when mappedType is an input object graph type AND the value is a
        //   dictionary (not yet parsed from a dictionary into an object)
        if (value is IDictionary<string, object?> dictionary && mappedType is IInputObjectGraphType inputObjectGraphType)
        {
            // note that ToObject checks the ValueConverter before parsing the dictionary
            return ToObject(dictionary, returnType, inputObjectGraphType);
        }

        return ValueConverter.ConvertTo(value, returnType);
    }

    private static readonly MethodInfo _getPropertyValueTypedMethod = typeof(ObjectExtensions).GetMethod(nameof(GetPropertyValueTyped), BindingFlags.NonPublic | BindingFlags.Static)!;
    private static T? GetPropertyValueTyped<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicConstructors | DynamicallyAccessedMemberTypes.PublicFields)] T>(
        object? value, IGraphType mappedType)
    {
        // CoerceExpression already contains short-circuit logic for null and type compatibility

        // in the rare circumstance that the value is not a compatible type,
        //   use the reflection-based converter for object types, and
        //   the value converter for value types

        // note that during literal/variable parsing, input object graph types
        //   are typically already converted to the correct type, as ParseDictionary
        //   is called during parsing, so this code path would not normally be hit.

        // matches only when mappedType is an input object graph type AND the value is a
        //   dictionary (not yet parsed from a dictionary into an object)
        if (value is IDictionary<string, object?> dictionary && mappedType is IInputObjectGraphType inputObjectGraphType)
        {
            // note that ToObject checks the ValueConverter before parsing the dictionary
            return (T)ToObject(dictionary, typeof(T), inputObjectGraphType);
        }

        return ValueConverter.ConvertTo<T>(value);
    }

    private static Expression UpdateArray(ParameterExpression objectArray, Func<ParameterExpression, Expression> loopContent)
    {
        /*
         * if (objectArray != null)
         * {
         *     for (int i = 0; i < objectArray.Length; i++)
         *     {
         *         var item = objectArray[i];
         *         objectArray[i] = loopContent(item);
         *     }
         * }
         */
        var indexVar = Expression.Variable(typeof(int), "i");
        var itemVar = Expression.Variable(typeof(object), "item");
        var breakLabel = Expression.Label("breakLabel");
        return Expression.IfThen(
            Expression.NotEqual(objectArray, Expression.Constant(null, objectArray.Type)),
            Expression.Block(
                [indexVar, itemVar],
                Expression.Assign(indexVar, Expression.Constant(0, indexVar.Type)),
                Expression.Loop(
                    Expression.IfThenElse(
                        Expression.LessThan(indexVar, Expression.ArrayLength(objectArray)),
                        Expression.Block(
                            Expression.Assign(itemVar, Expression.ArrayAccess(objectArray, indexVar)),
                            Expression.Assign(
                                Expression.ArrayAccess(objectArray, Expression.PostIncrementAssign(indexVar)),
                                loopContent(itemVar))),
                        Expression.Break(breakLabel)),
                    breakLabel)));
    }

    private static readonly ParameterExpression _dictionaryParam = Expression.Parameter(typeof(IDictionary<string, object?>), "dic");

    private static readonly MethodInfo _getOrDefaultMethod = typeof(ObjectExtensions).GetMethod(nameof(GetOrDefaultImplementation), BindingFlags.NonPublic | BindingFlags.Static)!;
    private static ValueTuple<object?, bool> GetOrDefaultImplementation(IDictionary<string, object?> obj, string key)
        => obj.TryGetValue(key, out var value) ? ((object?, bool))(value, true) : (default, false);
}
