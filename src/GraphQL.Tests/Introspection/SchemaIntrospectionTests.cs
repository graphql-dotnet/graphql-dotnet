using System.Globalization;
using System.Text.Json;
using GraphQL.Conversion;
using GraphQL.Introspection;
using GraphQL.Types;

namespace GraphQL.Tests.Introspection;

public class SchemaIntrospectionTests
{
    [Theory]
    [ClassData(typeof(GraphQLSerializersTestData))]
    public async Task validate_oneOf_introspection(IGraphQLTextSerializer serializer)
    {
        var schema = Schema.For("""
            input ExampleInputTagged @oneOf {
              a: String
              b: Int
            }
            
            type Query {
              test(arg: ExampleInputTagged!): String
            }
            """);
        var documentExecuter = new DocumentExecuter();
        var executionResult = await documentExecuter.ExecuteAsync(_ =>
        {
            _.Schema = schema;
            _.Query = "IntrospectionQuery".ReadGraphQLRequest();
        });
        var json = serializer.Serialize(executionResult);
        json = json.Replace("\\r\\n", "\\n");
        json.ShouldMatchApproved(o => o.NoDiff().WithStringCompareOptions(StringCompareShould.IgnoreLineEndings));
    }

    [Theory]
    [ClassData(typeof(GraphQLSerializersTestData))]
    public async Task validate_core_schema_legacy(IGraphQLTextSerializer serializer)
    {
        var documentExecuter = new DocumentExecuter();
        var executionResult = await documentExecuter.ExecuteAsync(_ =>
        {
            _.Schema = new Schema
            {
                Query = new TestQuery()
            };
            _.Schema.Features.RepeatableDirectives = false;
            _.Schema.Features.DeprecationOfInputValues = false;
            _.Query = "IntrospectionQuery".ReadGraphQLRequest();
        });

        string json = serializer.Serialize(executionResult);

        ShouldBe(json, "LegacyIntrospectionResult".ReadJsonResult());
    }

    [Theory]
    [ClassData(typeof(GraphQLSerializersTestData))]
    public async Task validate_core_schema(IGraphQLTextSerializer serializer)
    {
        var documentExecuter = new DocumentExecuter();
        var executionResult = await documentExecuter.ExecuteAsync(_ =>
        {
            _.Schema = new Schema
            {
                Query = new TestQuery()
            };
            _.Query = "IntrospectionQuery".ReadGraphQLRequest();
        });

        string json = serializer.Serialize(executionResult);

        ShouldBe(json, "IntrospectionResult".ReadJsonResult());
    }

    [Theory]
    [ClassData(typeof(GraphQLSerializersTestData))]
    public async Task validate_core_schema_pascal_case(IGraphQLTextSerializer serializer)
    {
        var documentExecuter = new DocumentExecuter();
        var executionResult = await documentExecuter.ExecuteAsync(_ =>
        {
            _.Schema = new Schema
            {
                Query = new TestQuery(),
                NameConverter = PascalCaseNameConverter.Instance,
            };
            _.Query = "IntrospectionQuery".ReadGraphQLRequest();
        });

        string json = serializer.Serialize(executionResult);

        ShouldBe(json, "IntrospectionResult".ReadJsonResult().Replace("\"test\"", "\"Test\""));
    }

    public class TestQuery : ObjectGraphType
    {
        public TestQuery()
        {
            Name = "TestQuery";
            Field<StringGraphType>("test");
        }
    }

    [Theory]
    [ClassData(typeof(GraphQLSerializersTestData))]
    public async Task validate_that_default_schema_comparer_gives_original_order_of_fields_and_types(IGraphQLTextSerializer serializer)
    {
        var documentExecuter = new DocumentExecuter();
        var executionResult = await documentExecuter.ExecuteAsync(_ =>
        {
            _.Schema = new Schema
            {
                Query = TestQueryType(),
            };
            _.Query = "GetFieldNamesOfTypesQuery".ReadGraphQLRequest();
        });
        string[] scalarTypeNames = new[] { "String", "Boolean", "Int" };

        static string GetName(JsonElement el) => el.GetProperty("name").GetString()!;

        var json = JsonDocument.Parse(serializer.Serialize(executionResult));

        var types = json.RootElement
            .GetProperty("data")
            .GetProperty("__schema")
            .GetProperty("types")
            .EnumerateArray()
            .Where(el => !GetName(el).StartsWith("__") && !scalarTypeNames.Contains(GetName(el))) // not interested in introspection or scalar types
            .ToList();

        types.Count.ShouldBe(3);
        ShouldBe(GetName(types[0]), "Query");
        types[0].GetProperty("fields").EnumerateArray().Select(GetName).ShouldBe(new[] { "field2", "field1" });
        ShouldBe(GetName(types[1]), "Things");
        types[1].GetProperty("fields").EnumerateArray().Select(GetName).ShouldBe(new[] { "foo", "bar", "baz" });
        ShouldBe(GetName(types[2]), "Letters");
        types[2].GetProperty("fields").EnumerateArray().Select(GetName).ShouldBe(new[] { "bravo", "charlie", "alfa", "delta" });
    }

    [Fact]
    public void alphabetical_schema_comparer_does_not_depend_on_current_culture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            var comparer = new AlphabeticalSchemaComparer().TypeComparer;
            var ia = new ObjectGraphType { Name = "ia" };
            var ib = new ObjectGraphType { Name = "Ib" };

            // tr-TR sorts "I" (dotless) before "i", which reverses these two names
            CultureInfo.CurrentCulture = new CultureInfo("en-US");
            var expected = Math.Sign(comparer.Compare(ia, ib));
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
            Math.Sign(comparer.Compare(ia, ib)).ShouldBe(expected);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [ClassData(typeof(GraphQLSerializersTestData))]
    public async Task validate_that_alphabetical_schema_comparer_gives_ordered_fields_and_types(IGraphQLTextSerializer serializer)
    {
        var documentExecuter = new DocumentExecuter();
        var executionResult = await documentExecuter.ExecuteAsync(_ =>
        {
            _.Schema = new Schema
            {
                Query = TestQueryType(),
                Comparer = new AlphabeticalSchemaComparer()
            };
            _.Query = "GetFieldNamesOfTypesQuery".ReadGraphQLRequest();
        });
        string[] scalarTypeNames = new[] { "String", "Boolean", "Int" };

        static string GetName(JsonElement el) => el.GetProperty("name").GetString()!;

        var json = JsonDocument.Parse(serializer.Serialize(executionResult));

        var types = json.RootElement
            .GetProperty("data")
            .GetProperty("__schema")
            .GetProperty("types")
            .EnumerateArray()
            .Where(el => !GetName(el).StartsWith("__") && !scalarTypeNames.Contains(GetName(el))) // not interested in introspection or scalar types
            .ToList();

        types.Count.ShouldBe(3);
        ShouldBe(GetName(types[0]), "Letters");
        types[0].GetProperty("fields").EnumerateArray().Select(GetName).ShouldBe(new[] { "alfa", "bravo", "charlie", "delta" });
        ShouldBe(GetName(types[1]), "Query");
        types[1].GetProperty("fields").EnumerateArray().Select(GetName).ShouldBe(new[] { "field1", "field2" });
        ShouldBe(GetName(types[2]), "Things");
        types[2].GetProperty("fields").EnumerateArray().Select(GetName).ShouldBe(new[] { "bar", "baz", "foo" });
    }

    private static IObjectGraphType TestQueryType()
    {
        var type1 = new ObjectGraphType { Name = "Letters" };
        type1.AddField(new FieldType { Name = "bravo", ResolvedType = new StringGraphType() });
        type1.AddField(new FieldType { Name = "charlie", ResolvedType = new IntGraphType() });
        type1.AddField(new FieldType { Name = "alfa", ResolvedType = new ListGraphType(new IntGraphType()) });
        type1.AddField(new FieldType { Name = "delta", ResolvedType = new StringGraphType() });

        var type2 = new ObjectGraphType { Name = "Things" };
        type2.AddField(new FieldType { Name = "foo", ResolvedType = new IntGraphType() });
        type2.AddField(new FieldType { Name = "bar", ResolvedType = new IntGraphType() });
        type2.AddField(new FieldType { Name = "baz", ResolvedType = new NonNullGraphType(new IntGraphType()) });

        var queryType = new ObjectGraphType { Name = "Query" };
        queryType.AddField(new FieldType { Name = "field2", ResolvedType = type2 });
        queryType.AddField(new FieldType { Name = "field1", ResolvedType = type1 });

        return queryType;
    }

    [Theory]
    [ClassData(typeof(GraphQLSerializersTestData))]
    public async Task validate_non_null_schema(IGraphQLTextSerializer serializer)
    {
        var query = new ObjectGraphType { Name = "Query" };
        query.Field<IntGraphType>("dummy");
        var schema = new TestSchema() { Query = query };
        var documentExecuter = new DocumentExecuter();
        var executionResult = await documentExecuter.ExecuteAsync(_ =>
        {
            _.Schema = schema;
            _.Query = InputObjectBugQuery;
        });

        string json = serializer.Serialize(executionResult);
        executionResult.Errors.ShouldBeNull();

        ShouldBe(json, InputObjectBugResult);
    }

    private static void ShouldBe(string actual, string expected)
    {
        Assert.Equal(
            expected.Replace("\\r", "").Replace("\\n", ""),
            actual.Replace("\\r", "").Replace("\\n", ""),
            ignoreLineEndingDifferences: true,
            ignoreWhiteSpaceDifferences: true);
    }

    public static readonly string InputObjectBugQuery = """
        query test {
            __type(name:"SomeInput") {
                inputFields {
                    type {
                        name,
                        description
                        ofType {
                            kind,
                            name
                        }
                    }
                }
            }
        }
        """;

    public static readonly string InputObjectBugResult = "{\r\n \"data\": {\r\n  \"__type\": {\r\n    \"inputFields\": [\r\n      {\r\n        \"type\": {\r\n          \"name\": \"String\",\r\n          \"description\": null,\r\n          \"ofType\": null\r\n        }\r\n      }\r\n    ]\r\n  }\r\n }\r\n}";

    public class SomeInputType : InputObjectGraphType
    {
        public SomeInputType()
            : base()
        {
            Name = "SomeInput";
            Description = "Input values for a patient's demographic information";

            Field<StringGraphType>("address");
        }
    }

    public class RootMutation : ObjectGraphType
    {
        public RootMutation()
        {
            Field<StringGraphType>("test")
                .Argument(typeof(SomeInputType), "some");
        }
    }

    public class TestSchema : Schema
    {
        public TestSchema()
        {
            Mutation = new RootMutation();
        }
    }
}
