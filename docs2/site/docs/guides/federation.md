# Federation

GraphQL.NET includes support for Apollo Federation subgraphs. Federation lets a router combine multiple GraphQL services into one supergraph. This guide shows how to expose an entity and resolve its key fields when the router requests it from this subgraph.

## Enable Federation

Call `AddFederation` while configuring GraphQL.NET. The version is required; use the federation specification version supported by your router and the directives you use.

```csharp
services.AddGraphQL(builder => builder
    .AddSchema<MySchema>()
    .AddFederation("2.3"));
```

The extension method is in the `GraphQL` namespace. It adds the federation types and directives and extends the query type with the `_service` and `_entities` fields used by the router.

## Define an entity in a code-first schema

An object type becomes an entity when it has a `@key` directive. In code-first schemas, use `Key` and `ResolveReference` from the `GraphQL.Federation` namespace:

```csharp
using GraphQL;
using GraphQL.Federation;
using GraphQL.Types;

public class WidgetType : ObjectGraphType<Widget>
{
    public WidgetType()
    {
        Key("id");

        Field(x => x.Id, type: typeof(NonNullGraphType<IdGraphType>));
        Field(x => x.Name);

        ResolveReference(async (context, representation) =>
        {
            var repository = context.RequestServices!
                .GetRequiredService<WidgetRepository>();

            return await repository.GetByIdAsync(
                representation.Id,
                context.CancellationToken);
        });
    }
}

public class Widget
{
    public string Id { get; set; } = null!;
    public string Name { get; set; } = null!;
}
```

The representation contains the key values selected by the router. The resolver receives those values converted to the source type by default. If your representation should use a different CLR type, use the `ResolveReference<TRepresentation, TSource>` overload.

`context.RequestServices` must contain the scoped service provider for the request. The ASP.NET Core integration supplies it; when executing requests manually, set `ExecutionOptions.RequestServices` as described in [Dependency Injection](../getting-started/dependency-injection.md).

### Multiple keys

Call `Key` for each independent key set:

```csharp
Key("id");
Key("sku");
```

Your reference resolver should inspect the supplied representation and use whichever key set the router sent.

## Type-first schemas

In a type-first schema, annotate the CLR type with `[Key]` and add a static or instance method marked with `[FederationResolver]`:

```csharp
using GraphQL.Federation;

[Key("id")]
public class Widget
{
    [Id]
    public string Id { get; set; } = null!;
    public string Name { get; set; } = null!;

    [FederationResolver]
    public static async Task<Widget> ResolveReference(
        [FromServices] WidgetRepository repository,
        [Id] string id,
        CancellationToken cancellationToken)
    {
        return await repository.GetByIdAsync(id, cancellationToken);
    }
}
```

An instance resolver can instead read the key values from the instance populated from the representation. Multiple static resolver methods may be defined for different key sets.

## Federation directives

The following table summarizes the code-first and type-first configuration methods for commonly used directives:

| Directive | Code-first | Type-first |
| --- | --- | --- |
| `@key` | `Key("id")` | `[Key("id")]` |
| `@external` | `External()` | `[External]` |
| `@requires` | `Requires("fields")` | `[Requires("fields")]` |
| `@provides` | `Provides("fields")` | `[Provides("fields")]` |
| `@shareable` | `Shareable()` | `[Shareable]` |
| `@inaccessible` | `Inaccessible()` | `[Inaccessible]` |

For directive details, Federation 2 schema linking, and migration examples, see the [Federation section of the GraphQL.NET 8 migration guide](../migrations/migration8.md) and the [Apollo Federation documentation](https://www.apollographql.com/docs/federation/).
