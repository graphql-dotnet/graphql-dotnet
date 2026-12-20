using VerifySG = GraphQL.Analyzers.Tests.VerifiersExtensions.CSharpIncrementalGeneratorVerifier<
    GraphQL.Analyzers.SourceGenerators.AotSchemaGenerator>;

namespace GraphQL.Analyzers.Tests.SourceGenerators.Generators;

/*
 * 
 * These tests are end-to-end and rely on all source generator components
 * 
 */

public class AotSchemaGeneratorTests
{
    [Fact]
    public async Task GeneratesPartialClass_ForQueryType()
    {
        const string source =
            """
            using GraphQL;
            using GraphQL.Types;

            namespace Sample;

            public class Query
            {
                public string Hello => "World";
            }

            [AotQueryType<Query>]
            public partial class MySchema : AotSchema
            {
                public MySchema() : base(null!, null!) { }
            }
            """;

        var output = await VerifySG.GetGeneratorOutputAsync(source);

        output.ShouldMatchApproved(o => o.NoDiff());
    }

    [Fact]
    public async Task GeneratesPartialClass_ForMutationType()
    {
        const string source =
            """
            using GraphQL;
            using GraphQL.Types;

            namespace Sample;

            public class Mutation
            {
                public string DoSomething(string input) => input;
            }

            [AotMutationType<Mutation>]
            public partial class MySchema : AotSchema
            {
            }
            """;

        var output = await VerifySG.GetGeneratorOutputAsync(source);

        output.ShouldMatchApproved(o => o.NoDiff());
    }

    [Fact]
    public async Task GeneratesPartialClass_ForSubscriptionType()
    {
        const string source =
            """
            using System;
            using GraphQL;
            using GraphQL.Types;

            namespace Sample;

            public class Subscription
            {
                public IObservable<string> OnMessage() => throw new NotImplementedException();
            }

            [AotSubscriptionType<Subscription>]
            public partial class MySchema : AotSchema
            {
            }
            """;

        var output = await VerifySG.GetGeneratorOutputAsync(source);

        output.ShouldMatchApproved(o => o.NoDiff());
    }

    [Fact]
    public async Task GeneratesPartialClass_ForInputType()
    {
        const string source =
            """
            using GraphQL;
            using GraphQL.Types;

            namespace Sample;

            public class MyInput
            {
                public string Name { get; set; }
            }

            [AotInputType<MyInput>]
            public partial class MySchema : AotSchema
            {
                public MySchema() : base(null!, null!) { }
            }
            """;

        var output = await VerifySG.GetGeneratorOutputAsync(source);

        output.ShouldMatchApproved(o => o.NoDiff());

    }

    [Fact]
    public async Task RegistersClosedOptionalConvertersForInputMembers()
    {
        const string source =
            """
            #nullable enable
            using System.Collections.Generic;
            using GraphQL;
            using GraphQL.Types;

            [module: OptionalType(typeof(Sample.CustomOptional<>))]

            namespace Sample;

            public class Child
            {
                public int? Count { get; init; }
            }

            public sealed class CustomOptional<TValue> where TValue : class?
            {
                public CustomOptional() { }
                public CustomOptional(TValue value) { }
                public CustomOptional(object value) => throw new System.InvalidOperationException();
            }

            public class MyInput
            {
                public Optional<int?> Count { get; init; }
                public Optional<List<Optional<Child?>>?> Children { get; init; }
                public Optional<HashSet<Optional<int?>>?> Counts { get; init; }

                [InputType<ComplexScalarGraphType>]
                public CustomOptional<object?> Custom { get; init; } = new();
            }

            [AotInputType<MyInput>]
            public partial class MySchema : AotSchema
            {
            }
            """;

        var output = await VerifySG.GetGeneratorOutputAsync(source);

        output.ShouldStartWith("// SUCCESS:");
        output.ShouldContain("RegisterOptionalConverter<global::GraphQL.Optional<int?>, int?>");
        output.ShouldContain("RegisterOptionalConverter<global::GraphQL.Optional<global::Sample.Child>, global::Sample.Child>");
        output.ShouldContain("RegisterOptionalConverter<global::Sample.CustomOptional<object>, object>");
        output.ShouldContain("where @TValue : class? => new(value);");
        output.ShouldContain("values => new global::System.Collections.Generic.List<global::GraphQL.Optional<global::Sample.Child>>(");
        output.ShouldContain("values => new global::System.Collections.Generic.HashSet<global::GraphQL.Optional<int?>>(");
        output.ShouldContain("RegisterTypeMapping(typeof(global::Sample.Child)");
        output.ShouldContain("GetUnspecifiedPropertyValue(valueConverter, typeof(TFieldType))");
    }

    [Fact]
    public async Task GeneratesPartialClass_ForOutputType()
    {
        const string source =
            """
            using GraphQL;
            using GraphQL.Types;

            namespace Sample;

            public class MyOutput
            {
                public string Name { get; set; }
            }

            [AotOutputType<MyOutput>]
            public partial class MySchema : AotSchema
            {
                public MySchema() : base(null!, null!) { }
            }
            """;

        var output = await VerifySG.GetGeneratorOutputAsync(source);

        output.ShouldMatchApproved(o => o.NoDiff());
    }

    [Fact]
    public async Task GeneratesPartialClass_ForMultipleAttributes()
    {
        const string source =
            """
            using System;
            using GraphQL;
            using GraphQL.Types;

            namespace Sample;

            public class Query
            {
                public string Hello => "World";
            }

            public class MyInput
            {
                public string Name { get; set; }
            }

            [AotQueryType<Query>]
            [AotInputType<MyInput>]
            [AotTypeMapping<DateTime, DateTimeGraphType>]
            public partial class MySchema : AotSchema
            {
                public MySchema() : base(null!, null!) { }
            }
            """;

        var output = await VerifySG.GetGeneratorOutputAsync(source);

        output.ShouldMatchApproved(o => o.NoDiff());
    }

    [Fact]
    public async Task GeneratesPartialClass_WithoutNamespace()
    {
        const string source =
            """
            using GraphQL;
            using GraphQL.Types;

            public class Query
            {
                public string Hello => "World";
            }

            [AotQueryType<Query>]
            public partial class MySchema : AotSchema
            {
                public MySchema() : base(null!, null!) { }
            }
            """;

        var output = await VerifySG.GetGeneratorOutputAsync(source);

        output.ShouldMatchApproved(o => o.NoDiff());
    }

    [Fact]
    public async Task NoGeneration_WhenNoAotAttributes()
    {
        const string source =
            """
            using GraphQL;
            using GraphQL.Types;

            namespace Sample;

            public class MySchema : Schema
            {
            }
            """;

        await VerifySG.VerifyIncrementalGeneratorAsync(source);
    }

    [Fact]
    public async Task NoGeneration_WhenNotOnAotSchema()
    {
        const string source =
            """
            using GraphQL;
            using GraphQL.Types;

            namespace Sample;

            [AotGraphType<StringGraphType>]
            public class MySchema : Schema
            {
            }
            """;

        await VerifySG.VerifyIncrementalGeneratorAsync(source);
    }

    [Fact]
    public async Task NoGeneration_WhenNotPartial()
    {
        const string source =
            """
            using GraphQL;
            using GraphQL.Types;

            namespace Sample;

            [AotGraphType<StringGraphType>]
            public class MySchema : AotSchema
            {
            }
            """;

        var output = await VerifySG.GetGeneratorOutputAsync(source);

        output.ShouldMatchApproved(o => o.NoDiff());
    }

    [Fact]
    public async Task NoGeneration_WhenNotAClass()
    {
        const string source =
            """
            using GraphQL;
            using GraphQL.Types;

            namespace Sample;

            public interface IMySchema
            {
            }
            """;

        await VerifySG.VerifyIncrementalGeneratorAsync(source);
    }

    [Fact]
    public async Task Generates_StarWarsSchema()
    {
        const string source =
            """
            using GraphQL;
            using GraphQL.StarWars.TypeFirst;
            using GraphQL.StarWars.TypeFirst.Types;
            using GraphQL.Types;

            [AotQueryType<StarWarsQuery>]
            [AotMutationType<StarWarsMutation>]
            internal partial class StarWarsSchema : AotSchema
            {
            }
            """;

        var output = await VerifySG.GetGeneratorOutputAsync(source);
        output.ShouldMatchApproved(o => o.NoDiff());
    }

    [Fact]
    public async Task GeneratesPartialClass_WithRemapType()
    {
        const string source =
            """
            using GraphQL;
            using GraphQL.Types;

            namespace Sample;

            public class Query
            {
                [Id]
                public byte Value => 42;
            }

            [AotQueryType<Query>]
            [AotRemapType<IdGraphType, ByteGraphType>]
            public partial class MySchema : AotSchema
            {
                public MySchema() : base(null!, null!) { }
            }
            """;

        var output = await VerifySG.GetGeneratorOutputAsync(source);

        output.ShouldMatchApproved(o => o.NoDiff());
    }
}
