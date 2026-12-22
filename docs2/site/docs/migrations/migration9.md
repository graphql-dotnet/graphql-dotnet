# Migrating from v8.x to v9.x

:warning: For the best upgrade experience, please upgrade to v8.x and resolve all obsolete code warnings
before upgrading to v9.0. Many members that were marked as obsolete in v8.x have been removed in v9.0. :warning:

See [issues](https://github.com/graphql-dotnet/graphql-dotnet/issues?q=milestone%3A9.0.0+is%3Aissue+is%3Aclosed) and
[pull requests](https://github.com/graphql-dotnet/graphql-dotnet/pulls?q=is%3Apr+milestone%3A9.0.0+is%3Aclosed) done in v9.

## Overview

GraphQL.NET v9 is a major release that focuses on removing obsolete APIs and improving performance. The primary changes include:

- Removal of many members that were marked as obsolete in v8.x
- Improved concurrency support

For the smoothest migration experience, we strongly recommend:

1. Upgrade to the latest v8.x version
2. Resolve all compiler warnings about obsolete members
3. Test your application thoroughly
4. Then upgrade to v9.0

## New Features

### 1. GraphQL Specification September 2025 Features Enabled by Default

Two features from the GraphQL specification dated September 2025 are now enabled by default:

- **Repeatable Directives**: The `isRepeatable` field is now exposed for directives via introspection by default. This allows clients to determine whether a directive can be applied multiple times to the same location.
- **Deprecation of Input Values**: Input values (arguments on fields and input fields on input types) can now be deprecated by default, similar to how output fields and enum values can be deprecated.

These features were previously opt-in via `Schema.Features` but are now part of the official GraphQL specification and enabled by default.

If you need to disable these features for backward compatibility, you can set them to `false`:

```csharp
schema.Features.RepeatableDirectives = false;
schema.Features.DeprecationOfInputValues = false;
```

Note that these properties must be set before schema initialization.

### 2. Automatic Nullable Value Type Detection in Field Arguments

The `Argument<T>` method on field builders now supports automatic nullable value type detection. When the `nullable` parameter is not specified (defaults to `null`), nullable value types like `int?`, `DateTime?`, etc. will automatically be treated as nullable fields in the GraphQL schema.

```csharp
// Before v9 - explicit nullable parameter required
Field<StringGraphType>("myField")
    .Argument<int?>("nullableArg", nullable: true)  // Had to explicitly set nullable: true
    .Argument<int>("requiredArg", nullable: false); // Explicitly non-null

// v9 - automatic detection when nullable parameter is omitted
Field<StringGraphType>("myField")
    .Argument<int?>("nullableArg")     // Automatically nullable (nullable value type)
    .Argument<int>("requiredArg");     // Automatically non-null (non-nullable value type)
```

This feature makes it easier to work with nullable value types without having to explicitly specify the `nullable` parameter. Note that reference types like `string` still default to non-null and require explicitly setting `nullable: true` to make them optional. You can always explicitly set `nullable: true` or `nullable: false` to override the automatic behavior if needed.

### 3. GraphQLAotSerializer for Native AOT Support

A new `GraphQLAotSerializer` class has been added to the `GraphQL.SystemTextJson` package (available for .NET 8.0 and greater). This serializer provides AOT (Ahead-of-Time) compilation support via `JsonSerializerContext`, enabling GraphQL.NET to work with Native AOT deployments.

The serializer uses source-generated JSON serialization metadata to avoid runtime reflection, which is required for Native AOT scenarios. The recommended approach is to use the `.AddSystemTextJsonAot()` extension method when configuring GraphQL:

```csharp
// Recommended: Use the extension method with default context
services.AddGraphQL(b => b
    .AddSystemTextJsonAot()
);

// Or with a custom JsonSerializerContext for your domain types
services.AddGraphQL(b => b
    .AddSystemTextJsonAot(MyAppJsonContext.Default)
);
```

You can also instantiate the serializer directly if needed:

```csharp
var serializer = new GraphQLAotSerializer();
```

When providing a custom `JsonSerializerContext`, types not included in your context but required during serialization will be handled by the internally provided serialization context. This allows you to define serialization metadata for your custom types while still benefiting from GraphQL.NET's built-in serialization support. You can also use the custom context to modify default serialization options such as indentation.

Note that when using custom scalars that return non-intrinsic types (such as the [`Vector3`](../getting-started/custom-scalars.md#vector3-sample-with-string-parsing-and-serialization) example), or when adding custom types to output extensions, you must provide a `JsonSerializerContext` that includes those types:

```csharp
// Define a context for your custom types with custom options
[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(Vector3))]
[JsonSerializable(typeof(MyCustomExtensionData))]
public partial class MyAppJsonContext : JsonSerializerContext { }

// Use it with AddSystemTextJsonAot
services.AddGraphQL(b => b
    .AddSystemTextJsonAot(MyAppJsonContext.Default)
);
```

### 4. GraphQLAotBuilder for AOT-Compatible Service Registration

A new `GraphQLAotBuilder` class and `AddGraphQLAot` extension method have been added to support AOT (Ahead-of-Time) compilation scenarios. This builder registers only the minimal set of services required for basic GraphQL functionality, avoiding services that may cause issues with Native AOT compilation.

The `AddGraphQLAot` method works similarly to `AddGraphQL` but uses the AOT-compatible builder:

```csharp
// Standard GraphQL registration (includes all default services)
services.AddGraphQL(b => b
    .AddSchema<MySchema>()
    .AddSystemTextJson()
);

// AOT-compatible registration (minimal service set)
services.AddGraphQLAot(b => b
    .AddSchema<MySchema>()
    .AddSystemTextJsonAot()
);
```

The AOT builder registers only these essential services:

- `IDocumentExecuter` → `DocumentExecuter`
- `IDocumentBuilder` → `GraphQLDocumentBuilder`
- `IDocumentValidator` → `DocumentValidator`
- `IErrorInfoProvider` → `ErrorInfoProvider`
- `IExecutionStrategySelector` → `DefaultExecutionStrategySelector`
- `ErrorInfoProviderOptions` configuration

Notably, the AOT builder does **not** register open generic types such as `AutoRegisteringObjectGraphType<>`, `AutoRegisteringInputObjectGraphType<>`, or `EnumerationGraphType<>`, as these require runtime code generation that is incompatible with Native AOT. Instead, you should explicitly register concrete graph types for your schema.

Additional services needed for your application should be registered explicitly through the builder's configuration delegate. This approach gives you full control over which services are included, ensuring compatibility with Native AOT constraints.

### 5. AotSchema Base Class for AOT-Compatible Schemas

A new `AotSchema` abstract base class has been added to support creating AOT-compatible schemas without relying on runtime reflection or dependency injection for graph type resolution. This class is designed to work with source generators that can produce AOT-friendly schema definitions.

Please see the documentation located (todo) for creating AOT-friendly schemas.

### 6. ClrTypeMappingAttribute for Explicit CLR Type Mappings

A new `ClrTypeMappingAttribute` has been added to allow explicit specification of CLR type mappings when using `AddClrTypeMappings()` or `RegisterTypeMappings()`. This attribute can be used to override the inferred CLR type from generic base classes or to specify a mapping when no generic base is used.

```csharp
// Override inferred mapping from ObjectGraphType<MyModel>
[ClrTypeMapping(typeof(MyDto))]
public class MyGraphType : ObjectGraphType<MyModel> { }

// Specify mapping without generic base
[ClrTypeMapping(typeof(MyDto))]
public class MyGraphType : ObjectGraphType { }
```

The attribute follows these priority rules:
1. First, the CLR type is inferred from generic base types (e.g., `ObjectGraphType<T>`)
2. Then, `ClrTypeMappingAttribute` can override that inferred type
3. Finally, `DoNotMapClrTypeAttribute` takes highest priority and skips the mapping entirely

The attribute is inherited by derived classes and does not allow multiple instances.

### 7. MemberScanAttribute for Auto-Registering Types

A new `MemberScanAttribute` has been added to control which member types (properties, fields, and/or methods) are scanned when building auto-registering graph types. This attribute provides more control over which members of your CLR types become GraphQL fields.

The attribute accepts a `ScanMemberTypes` enum value (flags enum) that can be combined:

- **`Properties`** - Scan public properties
- **`Fields`** - Scan public fields
- **`Methods`** - Scan public methods (not applicable for input objects)

Default behavior:
- Output types (`AutoRegisteringObjectGraphType<T>`, `AutoRegisteringInterfaceGraphType<T>`): Properties and Methods
- Input types (`AutoRegisteringInputObjectGraphType<T>`): Properties only

Example usage:

```csharp
// Scan only methods, excluding properties
[MemberScan(ScanMemberTypes.Methods)]
public class QueryMethodsOnly
{
    public string Property1 { get; set; }  // Not scanned
    public string GetData() => "data";     // Scanned
}

// Scan properties and fields, excluding methods
[MemberScan(ScanMemberTypes.Properties | ScanMemberTypes.Fields)]
public class OutputWithFields
{
    public string Property1 { get; set; } = "prop";  // Scanned
    public string Field1 = "field";                  // Scanned
    public string Method1() => "method";             // Not scanned
}
```

### 8. InstanceSourceAttribute for Auto-Registering Types

A new `InstanceSourceAttribute` has been added to control how instances of CLR types are obtained during GraphQL field resolution in auto-registering graph types (`AutoRegisteringObjectGraphType<T>` and `AutoRegisteringInterfaceGraphType<T>`). This attribute provides fine-grained control over instance creation and dependency injection behavior.

The attribute accepts an `InstanceSource` enum value that determines the instance resolution strategy:

- **`ContextSource` (default)** - Retrieves the instance from `IResolveFieldContext.Source` via a cast. This is the default behavior and matches how auto-registering types worked in previous versions.
- **`GetServiceOrCreateInstance`** - Retrieves the service from the dependency injection container, or creates a new instance using constructor injection if not registered. This mirrors the ASP.NET MVC controller instantiation pattern.
- **`GetRequiredService`** - Retrieves the required service from the dependency injection container. Throws an exception if the service is not registered.
- **`NewInstance`** - Always creates a new instance using constructor injection, even if the type is registered in the DI container.

#### Comparison to ASP.NET MVC Controllers

The `GetServiceOrCreateInstance` option provides behavior similar to ASP.NET MVC controller instantiation. Just like MVC controllers, your GraphQL query/mutation/subscription root types can:

- Be registered in the DI container as scoped, transient, or singleton services
- Be automatically instantiated with constructor dependency injection if not registered
- Receive injected dependencies like `DbContext`, repositories, or other services
- Optionally receive `IResolveFieldContext` via constructor injection if requested (it will use the resolving field's context)

This pattern is particularly useful for query root types that need access to scoped services like Entity Framework's `DbContext`:

```csharp
[InstanceSource(InstanceSource.GetServiceOrCreateInstance)]
public class Query
{
    private readonly MyDbContext _dbContext;

    // Constructor injection - dependencies resolved from DI container
    public Query(MyDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    // Simple query method using the injected context
    public async Task<User?> GetUser(int id)
    {
        return await _dbContext.Users.FindAsync(id);
    }

    public async Task<List<Product>> GetProducts()
    {
        return await _dbContext.Products.ToListAsync();
    }
}
```

In this example, when a GraphQL query is executed:

1. GraphQL.NET checks if `Query` is registered in the `RequestServices` DI container
2. If registered, that instance is used
3. If not registered, a new `Query` instance is created, automatically resolving `MyDbContext` from the DI container for constructor injection
4. The resolved/created instance is used to execute the field resolver

This eliminates the need to manually register query types in the DI container while still supporting constructor injection for dependencies.

Note that structs can be populated in a similar manner when using `GetServiceOrCreateInstance` or `NewInstance`. Since structs are value types, this approach saves an allocation each time the instance is resolved, potentially improving performance for frequently-resolved fields.

Additionally, public `required` members (properties or fields marked with the `required` modifier in C# 11+) are automatically populated from DI, or from the resolving field's context if `IResolveFieldContext` is the required member type. This works for both classes and structs.

### 9. Base Graph Type Attributes

New attributes `InputBaseTypeAttribute`, `OutputBaseTypeAttribute`, and `BaseGraphTypeAttribute` have been added. Unlike `InputType`/`OutputType` which replace the entire graph type, these attributes change only the base type while preserving nullability and list wrappers from the property definition.

#### Comparison with InputType and OutputType

```csharp
public class ComparisonModel
{
    // InputType: Replaces entire graph type - you must include all wrappers
    [InputType(typeof(IdGraphType))]
    public Guid Field1 { get; set; }  // Result: IdGraphType (nullable)

    [InputType(typeof(NonNullGraphType<IdGraphType>))]
    public Guid Field2 { get; set; }  // Result: NonNullGraphType<IdGraphType>

    [InputType(typeof(ListGraphType<IdGraphType>))]
    public List<Guid> Field3 { get; set; }  // Result: ListGraphType<IdGraphType>

    // InputBaseType: Changes only the base type - nullability and lists are preserved
    [InputBaseType<IdGraphType>]
    public Guid? Field4 { get; set; }  // Result: IdGraphType (nullable)

    [InputBaseType<IdGraphType>]
    public Guid Field5 { get; set; }  // Result: NonNullGraphType<IdGraphType>

    [InputBaseType<IdGraphType>]
    public List<Guid> Field6 { get; set; }  // Result: ListGraphType<NonNullGraphType<IdGraphType>>
}
```

#### Creating Custom Attributes

These attributes enable creating reusable domain-specific attributes. The `[Id]` attribute is now implemented as:

```csharp
public class IdAttribute : BaseGraphTypeAttribute<IdGraphType> { }
```

You can create similar attributes for your domain types:

```csharp
public class EmailAttribute : BaseGraphTypeAttribute<EmailGraphType> { }
public class PhoneNumberAttribute : InputBaseTypeAttribute<PhoneNumberGraphType> { }

// Usage
public class User
{
    [Id]
    public Guid UserId { get; set; }

    [Email]
    public string? EmailAddress { get; set; }

    [PhoneNumber]
    public string PhoneNumber { get; set; }
}
```

### 10. `RemapType` for Replacing Built-in Scalar Types

A new `RemapType` extension method has been added to `ISchema` to provide a clean, type-safe way to
replace built-in scalar graph types (or any graph type) with a custom implementation during schema
initialization. This is the recommended approach when you want every reference to a built-in scalar
to use your custom replacement.

```csharp
public class MySchema : Schema
{
    public MySchema()
    {
        Query = ...;

        // Replace all BooleanGraphType references with MyBooleanGraphType
        this.RemapType<BooleanGraphType, MyBooleanGraphType>();
    }
}
```

The remapping is applied during schema initialization: when the schema encounters `BooleanGraphType`
while building its type list, it substitutes `MyBooleanGraphType` instead.

See the [custom scalars documentation](../getting-started/custom-scalars.md#replacing-built-in-scalar-types) for full details.

## Breaking Changes

### 1. Removal of Obsolete Members

Many members that were marked as obsolete in v8.x have been removed in v9.0. The following is a summary of the key members that have been removed:

- `GlobalSwitches.UseLegacyTypeNaming`
- `GlobalSwitches.RequireRootQueryType`
- `FieldBuilder.Directive()` method - use `ApplyDirective()` instead
- `SchemaPrinter` class - use `schema.Print()` extension method instead
- `LegacyComplexityValidationRule` - use the newer complexity analyzer instead
- `IFederatedResolver` interface - use `IFederationResolver` instead
- `FederatedSchemaBuilder` - use `SchemaBuilder` with `.AddFederation()` instead
- Related classes within `GraphQL.Utilities.Federation` including `InjectTypenameValidationRule`
- Built-in validation rule constructors - use `.Instance` instead
- Field registration methods which do not include the name explicitly or implicitly - use overload with field name instead
- Field registration methods that include both the bool nullable and Type graphType parameters - use overload with field name and type instead
- Field methods which include arguments and the resolver as parameters - use field builder methods instead
- Field argument registration methods that include default values - use configuration overload instead

> **Note:** The GraphQL.NET v8 analyzers can help automatically update obsolete API calls with code fixes, prior to upgrading to v9.

#### FederationSchemaBuilder migration

To create Federation 1.0 schemas in v9, you will need to dependency injection along with the `AddFederation` extension method as seen below:

```csharp
// v8 using FederationSchemaBuilder
var schema = GenerateSchema();

ISchema GenerateSchema()
{
    string sdl = /* load sdl */;
    var builder = new FederatedSchemaBuilder();
    // configuration here
    return builder.Build(sdl);
}


// v9 using SchemaBuilder with AddFederation
services.AddGraphQL(b => b
    .AddSchema(GenerateSchema)
    .AddFederation("1.0")
);

ISchema GenerateSchema(IServiceProvider serviceProvider)
{
    string sdl = /* load sdl */;
    var builder = new SchemaBuilder
    {
        ServiceProvider = serviceProvider,
    };
    // configuration here
    return builder.Build(sdl);
}
```

#### SchemaPrinter migration

The `SchemaPrinter` has been replaced by the new `SchemaExporter` class and the `Print` extension method on `ISchema`.
The default print options have changed when comparing `SchemaPrinter` to its replacement, but even so, there may be differences in the output.
Please review [this documentation](migration7/#13-add-code-classlanguage-textschemaexportercode-to-export-schema-to-sdl-with-new-code-classlanguage-textschematoastcode-and-code-classlanguage-textschemaprintcode-methods)
for details on the new features available. A simple migration example is shown below:

```csharp
// v8
var printer = new SchemaPrinter(schema);
var sdl = printer.Print();

// v9 configured to have similar behavior as previous defaults
var sdl = schema.Print(new() {
    IncludeDescriptions = false,
    IncludeDeprecationReasons = false,
    IncludeFederationTypes = false,
    StringComparison = StringComparison.OrdinalIgnoreCase,
});
```

### 2. `ConcurrentDictionary` in `ValidationContext`

Previously, `ValidationContext` used `Dictionary`-typed members, which prevented the use of `ConcurrentDictionary` even when concurrent access would have been beneficial. This limitation became apparent in two key issues:

- **[#4083](https://github.com/graphql-dotnet/graphql-dotnet/issues/4083):** Merged selection sets required writable access to the argument dictionary. However, since the relevant interfaces exposed `IReadOnlyDictionary`, code had to cast to `Dictionary` in order to write values, leading to brittle and potentially unsafe patterns.
- **[#4060](https://github.com/graphql-dotnet/graphql-dotnet/issues/4060):** Highlighted cases where user code wrote directly to the argument dictionary. Without concurrency guarantees, this introduced the risk of race conditions.

To address both concerns:

- `ValidationContext` now uses `ConcurrentDictionary` for `ArgumentValues` and `DirectiveValues` to support safe concurrent writes.
- Several interfaces and classes now expose `IDictionary<,>` instead of `IReadOnlyDictionary<,>`, allowing controlled write access:

  - `IExecutionContext.ArgumentValues` and `IExecutionContext.DirectiveValues`
  - `ExecutionContext.ArgumentValues` and `ExecutionContext.DirectiveValues`
  - `IValidationResult.ArgumentValues` and `IValidationResult.DirectiveValues`
  - `ValidationResult.ArgumentValues` and `ValidationResult.DirectiveValues`

### 3. New methods added to `IAbstractGraphType`

The `IAbstractGraphType` interface has been extended with new methods that were previously only available on `InterfaceGraphType` and `UnionGraphType`. Since both interface and union graph types require the same methods for the same purpose, these methods have been moved to the common interface:

- `Type(Type)` - Adds the specified graph type to the list of possible graph types
- `Type<TType>()` - Generic version to add a graph type to the list of possible graph types
- `Types` - Property to get or set the collection of possible types

If you have custom implementations of `IAbstractGraphType`, you will need to implement these new methods and property. Most users who inherit from `InterfaceGraphType` or `UnionGraphType` will not be affected as these base classes already provide the implementations.

### 4. `ParseLinkVisitor.Run` method removed

The `ParseLinkVisitor.Run` method has been removed. However, no changes should be required in your code since an equivalent extension method `Run` already exists for all `ISchemaNodeVisitor` instances, including `ParseLinkVisitor`.

### 5. Async suffix removal for type-first field names

In type-first GraphQL schemas, field names ending with "Async" are now automatically removed for methods returning `ValueTask<T>` and `IAsyncEnumerable<T>`, consistent with the existing behavior for `Task<T>`.

For example, previously only `Task<string> GetDataAsync()` would become field `"GetData"`, while `ValueTask<string> GetDataAsync()` and `IAsyncEnumerable<int> GetItemsAsync()` would keep their "Async" suffix. Now all three async return types have consistent field naming.

If you have type-first schemas with `ValueTask<T>` or `IAsyncEnumerable<T>` methods ending in "Async", update your GraphQL queries to use the new field names without the "Async" suffix, or use the `[Name]` attribute to explicitly specify the desired field name.

### 6. `ISchema.ResolveFieldContextAccessor` property added

The `ResolveFieldContextAccessor` property has been added to the `ISchema` interface. This property was previously only available on the `Schema` class. If you have custom implementations of `ISchema`, you will need to implement this property. Most users who inherit from `Schema` will not be affected as the base class already provides the implementation.

### 7. `SchemaTypes.ApplyMiddleware` moved to `SchemaTypesExtensions`

The `ApplyMiddleware` method has been moved from the `SchemaTypes` class to the `SchemaTypesExtensions` static class.

### 8. Schema initialization logic rewritten

The schema initialization logic has been completely rewritten to improve type reference handling. The updated `SchemaTypes` class provides stricter duplicate type prevention and improved exception messages. The previous implementation is available as `LegacySchemaTypes` for backwards compatibility.

Most users require no changes. Note that the order in which types are added to the schema has changed, which may affect introspection query results if you rely on a specific type ordering. Additionally, `GlobalSwitches.TrackGraphTypeInitialization` has been removed, but exception messages have been improved to provide better diagnostics.

If you have a custom `SchemaTypes` implementation or need the legacy behavior, override `CreateSchemaTypes()` in your schema:

```csharp
protected override SchemaTypesBase CreateSchemaTypes()
{
    var graphTypeMappingProviders = this.GetService<IEnumerable<IGraphTypeMappingProvider>>();
    return new LegacySchemaTypes(this, this, graphTypeMappingProviders, OnBeforeInitializeType);
}
```

### 9. `ISchema.AllTypes` and `Schema.AllTypes` return type changed

The `AllTypes` property on both `ISchema` and `Schema` now returns `SchemaTypesBase` instead of `SchemaTypes`. `SchemaTypesBase` is now the base class, and a new `SchemaTypes` class now inherits from `SchemaTypesBase`.

This change allows for better extensibility and provides a clearer separation between the base functionality and the concrete implementation. The `SchemaTypesBase` class exposes the same public API as `SchemaTypes` did before, so most code should continue to work without changes.

### 10. `FieldBuilder.Argument<T>` nullable parameter changed to `bool?`

The `nullable` parameter in the `Argument<T>` method has changed from `bool` (default `false`) to `bool?` (default `null`) to support automatic nullable value type detection. This change is generally source-compatible and should not require changes to user code. See the New Features section above for more details.

### 11. `SchemaExporter` now honors `Schema.Comparer` for sorting

The `SchemaExporter` class (used by `schema.ToAST()` and `schema.Print()`) now respects the `Schema.Comparer` property when exporting the schema to an AST. This means that if you have set a custom comparer on your schema (such as `AlphabeticalSchemaComparer`), the exported schema will be sorted according to that comparer.

Previously, the schema elements (types, fields, arguments, enum values, directives) were exported in their natural order regardless of the `Schema.Comparer` setting. Now they will be sorted if a comparer is configured.

This change also affects the default Federation SDL request, which uses `schema.Print()` internally. If you have set a custom comparer on your federated schema, the SDL response will now be sorted according to that comparer.

### 12. `ISchemaComparer.DirectiveArgumentComparer` method added

The `ISchemaComparer` interface has been extended with a new `DirectiveArgumentComparer(Directive)` method for sorting directive arguments during schema export and introspection. This is similar to the existing `ArgumentComparer(IFieldType)` method for field arguments.

If you have a custom implementation of `ISchemaComparer`, you will need to implement this new method. Most users who use the built-in `DefaultSchemaComparer` or `AlphabeticalSchemaComparer` will not be affected.

Note that `AlphabeticalSchemaComparer` will now sort directive arguments alphabetically for introspection queries and when using `ToAST()` or `Print()`. To revert this behavior and keep directive arguments in their natural order while maintaining alphabetical sorting for other schema elements, derive from `AlphabeticalSchemaComparer` and override `DirectiveArgumentComparer`, returning `null`:

```csharp
public class CustomSchemaComparer : AlphabeticalSchemaComparer
{
    public override IComparer<QueryArgument>? DirectiveArgumentComparer(Directive directive) => null;
}
```

### 13. `IConfigureSchema` interface now includes `SortOrder` property

The `IConfigureSchema` interface now includes a `SortOrder` property, similar to the existing `IConfigureExecution` interface. This property determines the order in which schema configurations are executed, with lower values executing first. The default sort order for all built-in implementations is `100` (`GraphQLBuilderExtensions.SORT_ORDER_OPTIONS`).

Typically no changes are required to user code unless you have a custom implementation of `IConfigureSchema`. If you do have a custom implementation, you will need to add the `SortOrder` property to your class. For most cases, returning `100` (the default value) is appropriate.

### 14. `GetGraphTypeFromType` method signature changed

The `TypeExtensions.GetGraphTypeFromType()` method has a new overload that replaces the `TypeMappingMode` enum parameter with a boolean `isInputType` parameter to improve AOT compilation support. The old signature with `TypeMappingMode` is now obsolete and will be removed in v10. As a result of this change, the `TypeMappingMode.UseBuiltInScalarMappings` mode is now obsolete; the new method always uses CLR type references for types without built-in scalar mappings. Note that `SchemaTypes` continues to resolve CLR type references to built-in scalar types during schema initialization, so this change does not affect the final schema structure. No changes are typically needed as this is primarily an internally used method.

If you call this method directly in your code, update calls as shown in this example:

```csharp
// Before
var type = typeof(MyClass).GetGraphTypeFromType(isNullable: false, TypeMappingMode.OutputType);

// After
var type = typeof(MyClass).GetGraphTypeFromType(isNullable: false, isInputType: false);
```

### 15. `SchemaTypesBase.BuiltInScalarMappings` moved to `BuiltInScalarMappingProvider`

The static `BuiltInScalarMappings` property has been moved from `SchemaTypesBase` to the new `BuiltInScalarMappingProvider` class. This change is part of a refactoring to support a more modular and extensible type mapping system using the `IGraphTypeMappingProvider` interface.

If you reference `SchemaTypesBase.BuiltInScalarMappings` in your code, update it to use `BuiltInScalarMappingProvider.BuiltInScalarMappings`:

```csharp
// Before
var mappings = SchemaTypesBase.BuiltInScalarMappings;

// After
var mappings = BuiltInScalarMappingProvider.BuiltInScalarMappings;
```

Additionally, two new mapping provider classes have been introduced:

- `BuiltInScalarMappingProvider` - Maps CLR types to built-in scalar graph types (e.g., `int` → `IntGraphType`, `string` → `StringGraphType`)
- `EnumGraphTypeMappingProvider` - Maps CLR enum types to `EnumerationGraphType<TEnum>`

These providers are automatically prepended to the list of custom mapping providers during schema initialization, ensuring that built-in scalar and enum mappings are always available. This change improves Native AOT compatibility by isolating dynamic code generation to specific provider classes that can be properly annotated with `RequiresDynamicCode` attributes.

Most users will not need to make any changes, as the schema initialization process automatically includes these providers. However, if you have custom schema initialization logic or override `CreateSchemaTypes()`, be aware that the built-in providers are now prepended automatically via the `PrependBuiltInProviders` method.

Please note that since the built-in providers are prepended to the list of custom providers, custom mapping providers will receive the suggested mapping from the built-in providers in the `preferredType` parameter of their `GetGraphTypeFromClrType` method. If your custom provider should override built-in mappings, ensure it ignores the `preferredType` parameter for those specific CLR types. Otherwise, return `preferredType` if it's not null to respect the built-in mappings. If you are using the `LegacySchemaTypes` class as described above, it will continue to function as it did in v8 with no changes to your mapping providers.

### 16. `ISchema.DefaultFieldResolver` property and `SchemaTypesExtensions.ApplyMiddleware` parameter added

The `DefaultFieldResolver` property has been added to `ISchema` and `Schema`, which defaults to `NameFieldResolver.Instance`. The `ApplyMiddleware` extension methods on `SchemaTypesBase` now require an `ISchema` parameter. Custom implementations of `ISchema` must implement the new property, and any direct calls to `ApplyMiddleware` must include the schema parameter.

### 17. `ValueConverter` is now an instance class

`ValueConverter` has been changed from a static class to a non-static class. Each `ISchema` instance now has its own `ValueConverter` property, enabling per-schema value conversion customization.

If you were using `ValueConverter.Register()` or other static methods, you must now use the schema's `ValueConverter` property instead.

```csharp
// v8
ValueConverter.Register<string, int>(value => int.Parse(value));
var result = ValueConverter.ConvertTo("123", typeof(int));

// v9
schema.ValueConverter.Register<string, int>(value => int.Parse(value));
var result = schema.ValueConverter.ConvertTo("123", typeof(int));
```

Related changes:

- `ToObject`, `GetPropertyValue`, and `CompileToObject` extension methods now require an `IValueConverter` parameter
- `Parser` delegate signature changed from `Func<object, object>?` to `Func<object, IValueConverter, object>?`
- `InputObjectGraphType.ParseDictionary` now requires an `IValueConverter` parameter
- `IFederationResolver.ParseRepresentation` now includes an `IValueConverter valueConverter` parameter
- `ExecutionHelper.GetArguments` and `CoerceValue` now include an `IValueConverter valueConverter` parameter

Overloads are provided in `FieldBuilder.ParseValue()` and `QueryArgumentExtensions.ParseValue()` that accept the old `Func<object, object>` signature. The `[Parser]` attribute now supports both old `(object)` and new `(object, IValueConverter)` parser method signatures.

This change enables different schemas to have different conversion rules, improves testability with isolated converters, eliminates shared static state, and provides better thread-safety.

### 18. Parameter attributes now derive from `ParameterAttribute` and use `GetResolver<T>()` method

The parameter modification API for custom attributes has been redesigned to improve AOT compatibility and type safety. Parameter attributes (`FromServicesAttribute`, `FromSourceAttribute`, `FromUserContextAttribute`) now derive from a new `ParameterAttribute` base class instead of `GraphQLAttribute`.

The key changes are:

- Parameter attributes must now implement `GetResolver<T>()` method instead of `Modify()`
- The method returns a `Func<IResolveFieldContext, T>` resolver function instead of setting an expression on `ArgumentInformation`
- `ArgumentInformation.Expression`, `SetDelegate<T>()`, and `SetDelegateWithCast()` properties and methods have been removed
- A new `GlobalSwitches.GlobalParameterAttributes` collection is available for global parameter attribute registration

This change eliminates the need for runtime expression tree generation when possible, improving AOT compilation support and providing better type safety.

There are two ways to create custom parameter attributes in v9:

1. **Generic `ParameterAttribute<T>` (recommended for most use cases)**: Derive from `ParameterAttribute<T>` where `T` is the specific parameter type your attribute targets (e.g., `MyUserContext`). This approach provides compile-time type safety and is ideal for attributes that will be registered globally using `GlobalSwitches.GlobalParameterAttributes` or applied to specific parameter types. The generic constraint ensures the attribute only affects parameters of the specified type.

2. **Non-generic `ParameterAttribute`**: Derive from the non-generic `ParameterAttribute` base class when your attribute needs to work with any parameter type and will be applied directly to individual parameters using `[AttributeName]` syntax. This approach cannot be used for global registration because it would affect every parameter in your schema. Use this when you need runtime flexibility to inspect the actual parameter type and provide different behavior based on that type.

#### Global parameter attributes

If you were registering global attributes that modify parameters in v8, you should now use the new `GlobalSwitches.GlobalParameterAttributes` collection instead of `GlobalSwitches.GlobalAttributes`:

```csharp
// v8 - parameter attributes mixed with field/type attributes
GlobalSwitches.GlobalAttributes.Add(new MyUserContextAttribute());

// v9 - parameter attributes have their own collection
GlobalSwitches.GlobalParameterAttributes.Add(new MyUserContextAttribute());
```

#### Migration example using `ParameterAttribute<T>` (recommended)

When creating a custom parameter attribute that applies to a specific parameter type, derive from `ParameterAttribute<T>`. This approach provides strong typing and clearer intent. Here's an example of a global attribute that identifies `MyUserContext` parameter types and pulls user context from `IResolveFieldContext`:

**Before (v8):**
```csharp
// Define the attribute
[AttributeUsage(AttributeTargets.Parameter)]
public class MyUserContextAttribute : GraphQLAttribute
{
    public override void Modify(ArgumentInformation argumentInformation)
    {
        if (argumentInformation.ParameterInfo.ParameterType == typeof(MyUserContext))
        {
            // Set an expression that extracts UserContext and casts it
            argumentInformation.SetDelegateWithCast(context => context.UserContext);
        }
    }
}

// Register as global attribute
GlobalSwitches.GlobalAttributes.Add(new MyUserContextAttribute());

// Use in resolver
public string GetUserName(MyUserContext userContext)
{
    return userContext.UserName;
}
```

**After (v9):**
```csharp
// Define the attribute with strong typing
[AttributeUsage(AttributeTargets.Parameter)]
public class MyUserContextAttribute : ParameterAttribute<MyUserContext>
{
    public override Func<IResolveFieldContext, MyUserContext> GetResolver(ArgumentInformation argumentInformation)
    {
        // Return a strongly-typed resolver function - no casting needed
        return context => (MyUserContext)context.UserContext!;
    }
}

// Register in the new GlobalParameterAttributes collection
GlobalSwitches.GlobalParameterAttributes.Add(new MyUserContextAttribute());

// Use in resolver (no changes)
public string GetUserName(MyUserContext userContext)
{
    return userContext.UserName;
}
```

The `ParameterAttribute<T>` base class is recommended when your attribute applies to a specific parameter type (like `MyUserContext` in this example) because:

- It provides compile-time type safety by enforcing the parameter type
- The intent is clearer - readers know this attribute is specifically for `MyUserContext` parameters
- You don't need to check the parameter type at runtime
- The generic constraint ensures the resolver function returns the correct type

#### Migration example using `ParameterAttribute` (non-generic)

When creating a parameter attribute that works with multiple parameter types or needs to be more flexible, derive from the non-generic `ParameterAttribute` base class. This approach can only be used when the attribute is applied directly to parameters rather than registered globally:

**After (v9) - non-generic approach:**
```csharp
// Define the attribute without type constraint
[AttributeUsage(AttributeTargets.Parameter)]
public class MyUserContextAttribute : ParameterAttribute
{
    public override Func<IResolveFieldContext, T> GetResolver<T>(ArgumentInformation argumentInformation)
    {
        // Return a resolver function with generic type parameter
        // Must cast to T since we don't know the exact type at compile time
        return context => (T)(object)context.UserContext;
    }
}

// Apply directly to parameters (not registered globally)
public string GetUserName([MyUserContext] MyUserContext userContext)
{
    return userContext.UserName;
}
```

### 19. Type-first and auto-registering graph types will not function with NativeAOT

For GraphQL.NET v9, NativeAOT compatibility is provided through a source generator; see the New Features section.

### 20. Replacing built-in scalar types now requires `RemapType` instead of `RegisterType`

Previously, replacing a built-in scalar (e.g. `BooleanGraphType`) required passing an instance of
the replacement type to `RegisterType`. In v9, using `RegisterType` with an instance whose type name
matches a built-in scalar will throw an exception. Use the new `RemapType` extension method instead.

```csharp
public class MySchema : Schema
{
    public MySchema()
    {
        Query = ...;

        // v8:
        RegisterType(new MyBooleanGraphType());
        // v9:
        this.RemapType<BooleanGraphType, MyBooleanGraphType>();
    }
}
```

The DI-based override (`services.AddSingleton<BooleanGraphType, MyBooleanGraphType>()`) continues
to work without changes.

### 21. `IResolveFieldContext.Parent` now skips list item nodes

When resolving a field on an object contained in a list, `IResolveFieldContext.Parent` now returns
the context of the field that resolved the list. Previously, traversal retained a synthetic list
item node and then skipped the actual list field node. As a result, `Parent.Source` returned the
collection, `Parent.ParentType` was `null`, and `Parent.Path` and `Parent.ResponsePath` included the
list item index. These properties now describe the actual list field resolver context.

Code that retrieved the list item index from `Parent.Path` should instead inspect the current
resolver context's `Path` or `ResponsePath`.

### 22. `ValidationContext.GetRecursivelyReferencedFragments` returns a `HashSet`

Both overloads of `ValidationContext.GetRecursivelyReferencedFragments` now return
`HashSet<GraphQLFragmentDefinition>?` instead of `List<GraphQLFragmentDefinition>?`.
Update explicitly typed variables and code that requires list operations accordingly.
The overload accepting multiple operations now returns each referenced fragment only once,
even when several operations reference it. Enumeration order is not guaranteed.
Both overloads still return `null` when no fragments are referenced.

### 23. Argument types must exactly match the implemented interface

When an object or interface type implements an interface, the arguments of its fields must now have exactly
the same type as in the interface, as required by the
[GraphQL specification](https://spec.graphql.org/October2021/#sec-Objects.Type-Validation).
Previously, an argument could also be declared with a stricter type; for example, `Int!` was allowed when the
interface defined the argument as `Int`. Such a schema now throws an `ArgumentException` during initialization.

```graphql
interface Node {
  child(index: Int): String
}

# v8: allowed
# v9: throws an exception; 'index' must be of type 'Int'
type Person implements Node {
  child(index: Int!): String
}
```

Field return types are not affected by this change; they may still be covariant.
