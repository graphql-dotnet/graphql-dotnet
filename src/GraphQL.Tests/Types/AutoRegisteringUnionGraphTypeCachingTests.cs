using System.ComponentModel;
using GraphQL.Types;

namespace GraphQL.Tests.Types;

[Collection("StaticTests")]
public class AutoRegisteringUnionGraphTypeCachingTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CachingWorks(bool withCaching)
    {
        TestGraphType.Configured = false;
        GlobalSwitches.EnableReflectionCaching = withCaching;
        try
        {
            var graph1 = new TestGraphType();
            Validate(graph1);

            // the cached copy must not see changes made to an instance that is in use
            graph1.Type(typeof(GraphQLClrOutputTypeReference<Case3>));

            if (!withCaching)
            {
                Should.Throw<AlreadyConfiguredException>(() => new TestGraphType());
                TestGraphType.Configured = false;
            }
            var graph2 = new TestGraphType();
            Validate(graph2);

            void Validate(TestGraphType graph)
            {
                graph.Name.ShouldBe("Union1");
                graph.Description.ShouldBe("Desc1");
                graph.DeprecationReason.ShouldBe("Dep1");
                graph.Metadata.Count.ShouldBe(2); // deprecation directive and Test metadata
                graph.GetMetadata<string>("Test").ShouldBe("Value");
                graph.Types.ShouldBe([typeof(GraphQLClrOutputTypeReference<Case1>), typeof(GraphQLClrOutputTypeReference<Case2>)]);
                graph.PossibleTypes.Count.ShouldBe(0);
                ((IClrUnionGraphType)graph).GetCaseValue(new Union1(new Case1("abc"))).ShouldBe(new Case1("abc"));
            }
        }
        finally
        {
            GlobalSwitches.EnableReflectionCaching = false;
            TestGraphType.Configured = false;
        }
    }

    private class TestGraphType : AutoRegisteringUnionGraphType<Union1>
    {
        public static bool Configured { get; set; }

        protected override void ConfigureGraph()
        {
            base.ConfigureGraph();
            if (Configured)
                throw new AlreadyConfiguredException();
            Configured = true;
        }
    }

    private class AlreadyConfiguredException : Exception { }

    public record Case1(string Name);

    public record Case2(string Name);

    public record Case3(string Name);

    [Metadata("Test", "Value")]
    [Description("Desc1")]
    [Obsolete("Dep1")]
    public union Union1(Case1, Case2);
}
