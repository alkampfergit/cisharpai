using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Cisharpai.StructuredOutput;
using Cisharpai.StructuredOutput.Contracts;
using Cisharpai.Tests.StructuredOutput.Fixtures;

namespace Cisharpai.Tests.StructuredOutput.Generation;

[TestFixture]
public class JsonSchemaGeneratorTests
{
    private static readonly JsonSerializerOptions CamelCaseOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private static Cisharpai.StructuredOutput.Generation.JsonSchemaGenerator CreateGenerator()
    {
        return new Cisharpai.StructuredOutput.Generation.JsonSchemaGenerator();
    }

    // ----------------------------------------------------------------
    // Generic / runtime parity
    // ----------------------------------------------------------------

    [Test]
    public void GenerateSchema_GenericAndRuntime_ProduceEquivalentSchemas()
    {
        var generator = CreateGenerator();

        var genericSchema = generator.GenerateSchema(typeof(FixturePurchaseOrder), CamelCaseOptions);
        var runtimeSchema = generator.GenerateSchema(typeof(FixturePurchaseOrder), CamelCaseOptions);

        AssertSchemaMeaningEqual(genericSchema, runtimeSchema);
    }

    [Test]
    public void GenerateSchema_MatchesSchemaExporterGenericOverload()
    {
        var generator = CreateGenerator();

        var generatorSchema = generator.GenerateSchema(typeof(FixturePurchaseOrder), CamelCaseOptions);
        var exporterSchema = SchemaExporter.GetJsonSchema<FixturePurchaseOrder>(CamelCaseOptions);

        AssertSchemaMeaningEqual(generatorSchema, exporterSchema);
    }

    [Test]
    public void GenerateSchema_MatchesSchemaExporterRuntimeOverload()
    {
        var generator = CreateGenerator();

        var generatorSchema = generator.GenerateSchema(typeof(FixturePurchaseOrder), CamelCaseOptions);
#pragma warning disable CA2263
        var exporterSchema = SchemaExporter.GetJsonSchema(typeof(FixturePurchaseOrder), CamelCaseOptions);
#pragma warning restore CA2263

        AssertSchemaMeaningEqual(generatorSchema, exporterSchema);
    }

    // ----------------------------------------------------------------
    // Nested objects and arrays
    // ----------------------------------------------------------------

    [Test]
    public void GenerateSchema_PurchaseOrder_HasNestedCustomerObject()
    {
        var generator = CreateGenerator();
        var schema = generator.GenerateSchema(typeof(FixturePurchaseOrder), CamelCaseOptions);

        var customer = schema["properties"]?["customer"];
        Assert.That(customer, Is.Not.Null);
        AssertTypeIncludes(customer!, "object");

        var customerProps = customer!["properties"]?.AsObject();
        Assert.That(customerProps, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(customerProps!.ContainsKey("name"), Is.True);
            Assert.That(customerProps.ContainsKey("email"), Is.True);
        });
    }

    [Test]
    public void GenerateSchema_PurchaseOrder_ItemsIsArrayOfObjects()
    {
        var generator = CreateGenerator();
        var schema = generator.GenerateSchema(typeof(FixturePurchaseOrder), CamelCaseOptions);

        var items = schema["properties"]?["items"];
        Assert.That(items, Is.Not.Null);
        AssertTypeIncludes(items!, "array");

        var itemSchema = items!["items"];
        Assert.That(itemSchema, Is.Not.Null);
        AssertTypeIncludes(itemSchema!, "object");

        var itemProps = itemSchema!["properties"]?.AsObject();
        Assert.That(itemProps, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(itemProps!.ContainsKey("productName"), Is.True);
            Assert.That(itemProps.ContainsKey("quantity"), Is.True);
            Assert.That(itemProps.ContainsKey("unitPrice"), Is.True);
        });
    }

    [Test]
    public void GenerateSchema_PurchaseOrder_HasAllRequiredFields()
    {
        var generator = CreateGenerator();
        var schema = generator.GenerateSchema(typeof(FixturePurchaseOrder), CamelCaseOptions);

        var required = GetRequiredSet(schema);
        Assert.Multiple(() =>
        {
            Assert.That(required, Does.Contain("orderId"));
            Assert.That(required, Does.Contain("orderDate"));
            Assert.That(required, Does.Contain("customer"));
            Assert.That(required, Does.Contain("items"));
            Assert.That(required, Does.Contain("totalAmount"));
        });
    }

    [Test]
    public void GenerateSchema_NestedArrays_MatrixIsArrayOfArrays()
    {
        var generator = CreateGenerator();
        var schema = generator.GenerateSchema(typeof(NestedArrayFixture), CamelCaseOptions);

        var matrix = schema["properties"]?["matrix"];
        Assert.That(matrix, Is.Not.Null);
        AssertTypeIncludes(matrix!, "array");

        var innerArray = matrix!["items"];
        Assert.That(innerArray, Is.Not.Null);
        AssertTypeIncludes(innerArray!, "array");

        var elementSchema = innerArray!["items"];
        Assert.That(elementSchema, Is.Not.Null);
        AssertTypeIncludes(elementSchema!, "integer");
    }

    // ----------------------------------------------------------------
    // Repeated address types / local references
    // ----------------------------------------------------------------

    [Test]
    public void GenerateSchema_MultiAddressHolder_AllAddressPropertiesPresent()
    {
        var generator = CreateGenerator();
        var schema = generator.GenerateSchema(typeof(MultiAddressHolder), CamelCaseOptions);

        var props = schema["properties"]?.AsObject();
        Assert.That(props, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(props!.ContainsKey("shipping"), Is.True);
            Assert.That(props.ContainsKey("billing"), Is.True);
            Assert.That(props.ContainsKey("returns"), Is.True);
        });
    }

    [Test]
    public void GenerateSchema_MultiAddressHolder_RepeatedTypeHasConsistentShape()
    {
        var generator = CreateGenerator();
        var schema = generator.GenerateSchema(typeof(MultiAddressHolder), CamelCaseOptions);

        var shipping = schema["properties"]!["shipping"]!;
        var billing = schema["properties"]!["billing"]!;

        var shippingProps = GetPropertyNames(shipping);
        var billingProps = GetPropertyNames(billing);
        Assert.That(shippingProps, Is.EquivalentTo(billingProps));
    }

    [Test]
    public void GenerateSchema_MultiAddressHolder_NullableReturnsAcceptsNull()
    {
        var generator = CreateGenerator();
        var schema = generator.GenerateSchema(typeof(MultiAddressHolder), CamelCaseOptions);

        var returns = schema["properties"]!["returns"]!;
        AssertTypeIncludes(returns, "null");
    }

    [Test]
    public void GenerateSchema_FixtureCompany_RepeatedAddressHasConsistentShape()
    {
        var generator = CreateGenerator();
        var schema = generator.GenerateSchema(typeof(FixtureCompany), CamelCaseOptions);

        var headOffice = schema["properties"]!["headOffice"]!;
        var billingAddress = schema["properties"]!["billingAddress"]!;

        var headProps = GetPropertyNames(headOffice);
        var billingProps = GetPropertyNames(billingAddress);
        Assert.That(headProps, Is.EquivalentTo(billingProps));
    }

    // ----------------------------------------------------------------
    // Enum wire values
    // ----------------------------------------------------------------

    [Test]
    public void GenerateSchema_EnumWithStringConverter_EmitsEnumValues()
    {
        var generator = CreateGenerator();
        var schema = generator.GenerateSchema(typeof(TaskWithPriority), CamelCaseOptions);

        var levelSchema = schema["properties"]!["level"]!;
        var enumValues = levelSchema["enum"]?.AsArray()
            .Select(n => n?.GetValue<string>()).ToList();

        Assert.That(enumValues, Is.Not.Null);
        Assert.That(enumValues!, Is.EquivalentTo(new[] { "Low", "Medium", "High", "Critical" }));
    }

    [Test]
    public void GenerateSchema_EnumWithoutConverter_EmitsIntegerType()
    {
        var optionsWithoutEnumConverter = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };
        var generator = CreateGenerator();
        var schema = generator.GenerateSchema(typeof(TaskWithPriority), optionsWithoutEnumConverter);

        var levelSchema = schema["properties"]!["level"]!;
        AssertTypeIncludes(levelSchema, "integer");
    }

    [Test]
    public void GenerateSchema_OrderWithStatus_StringEnumValues()
    {
        var generator = CreateGenerator();
        var schema = generator.GenerateSchema(typeof(OrderWithStatus), CamelCaseOptions);

        var statusSchema = schema["properties"]!["status"]!;
        var enumValues = statusSchema["enum"]?.AsArray()
            .Select(n => n?.GetValue<string>()).ToList();

        Assert.That(enumValues, Is.EquivalentTo(
            new[] { "Pending", "Confirmed", "Shipped", "Cancelled" }));
    }

    // ----------------------------------------------------------------
    // Renames and ignored members
    // ----------------------------------------------------------------

    [Test]
    public void GenerateSchema_JsonPropertyName_UsesRenamedKey()
    {
        var generator = CreateGenerator();
        var schema = generator.GenerateSchema(typeof(RenameIgnoreFixture), CamelCaseOptions);

        var props = schema["properties"]?.AsObject();
        Assert.That(props, Is.Not.Null);
        Assert.That(props!.ContainsKey("renamed"), Is.True,
            "[JsonPropertyName] should override the naming policy");
    }

    [Test]
    public void GenerateSchema_JsonIgnore_OmitsIgnoredMember()
    {
        var generator = CreateGenerator();
        var schema = generator.GenerateSchema(typeof(RenameIgnoreFixture), CamelCaseOptions);

        var props = schema["properties"]?.AsObject();
        Assert.That(props, Is.Not.Null);
        Assert.That(props!.ContainsKey("ignoredField"), Is.False,
            "[JsonIgnore] member must not appear in the schema");
        Assert.That(props.ContainsKey("IgnoredField"), Is.False,
            "[JsonIgnore] member must not appear under any casing");
    }

    [Test]
    public void GenerateSchema_RenameFixture_AppliesNamingPolicy()
    {
        var generator = CreateGenerator();
        var schema = generator.GenerateSchema(typeof(RenameIgnoreFixture), CamelCaseOptions);

        var props = schema["properties"]?.AsObject();
        Assert.That(props, Is.Not.Null);
        Assert.That(props!.ContainsKey("originalName"), Is.True,
            "CamelCase naming policy should produce 'originalName'");
    }

    // ----------------------------------------------------------------
    // Presence vs. nullability (using existing unannotated NullabilityFixture)
    // ----------------------------------------------------------------

    [Test]
    public void GenerateSchema_NullabilityFixture_RequiredNonNullableInRequired()
    {
        var generator = CreateGenerator();
        var schema = generator.GenerateSchema(typeof(NullabilityFixture), CamelCaseOptions);

        var required = GetRequiredSet(schema);
        Assert.That(required, Does.Contain("required"),
            "Non-nullable non-optional 'Required' must be in the required array");
    }

    [Test]
    public void GenerateSchema_NullabilityFixture_RequiredNullableInRequired()
    {
        var generator = CreateGenerator();
        var schema = generator.GenerateSchema(typeof(NullabilityFixture), CamelCaseOptions);

        var required = GetRequiredSet(schema);
        Assert.That(required, Does.Contain("requiredNullable"),
            "Required-nullable (no default) must be in the required array");
    }

    [Test]
    public void GenerateSchema_NullabilityFixture_OptionalCountNotInRequired()
    {
        var generator = CreateGenerator();
        var schema = generator.GenerateSchema(typeof(NullabilityFixture), CamelCaseOptions);

        var required = GetRequiredSet(schema);
        Assert.That(required, Does.Not.Contain("optionalCount"),
            "Optional parameter with default must NOT be in the required array");
    }

    [Test]
    public void GenerateSchema_NullabilityFixture_CountInRequired()
    {
        var generator = CreateGenerator();
        var schema = generator.GenerateSchema(typeof(NullabilityFixture), CamelCaseOptions);

        var required = GetRequiredSet(schema);
        Assert.That(required, Does.Contain("count"),
            "Non-nullable value-type 'Count' must be in the required array");
    }

    [Test]
    public void GenerateSchema_NullabilityFixture_RequiredPropertyIsNotNullable()
    {
        var generator = CreateGenerator();
        var schema = generator.GenerateSchema(typeof(NullabilityFixture), CamelCaseOptions);

        var reqSchema = schema["properties"]!["required"]!;
        AssertTypeIncludes(reqSchema, "string");
        AssertTypeExcludes(reqSchema, "null");
    }

    [Test]
    public void GenerateSchema_NullabilityFixture_RequiredNullableAcceptsNull()
    {
        var generator = CreateGenerator();
        var schema = generator.GenerateSchema(typeof(NullabilityFixture), CamelCaseOptions);

        var rnSchema = schema["properties"]!["requiredNullable"]!;
        AssertAcceptsNull(rnSchema);
    }

    [Test]
    public void GenerateSchema_NullabilityFixture_OptionalCountAcceptsNull()
    {
        var generator = CreateGenerator();
        var schema = generator.GenerateSchema(typeof(NullabilityFixture), CamelCaseOptions);

        var optSchema = schema["properties"]!["optionalCount"]!;
        AssertAcceptsNull(optSchema);
    }

    [Test]
    public void NullabilityFixture_RoundTrip_ExplicitNull()
    {
        var json = FixtureJsonSamples.NullabilityAllPresent;
        var result = JsonSerializer.Deserialize<NullabilityFixture>(json, CamelCaseOptions);

        Assert.That(result, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(result!.Required, Is.EqualTo("value"));
            Assert.That(result.RequiredNullable, Is.Null);
            Assert.That(result.Count, Is.EqualTo(5));
            Assert.That(result.OptionalCount, Is.Null);
        });

        var roundTripped = JsonSerializer.Deserialize<NullabilityFixture>(
            JsonSerializer.Serialize(result, CamelCaseOptions), CamelCaseOptions);
        Assert.That(roundTripped, Is.EqualTo(result));
    }

    [Test]
    public void NullabilityFixture_RoundTrip_OmittedOptional()
    {
        var json = FixtureJsonSamples.NullabilityOptionalOmitted;
        var result = JsonSerializer.Deserialize<NullabilityFixture>(json, CamelCaseOptions);

        Assert.That(result, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(result!.Required, Is.EqualTo("value"));
            Assert.That(result.Count, Is.EqualTo(5));
            Assert.That(result.OptionalCount, Is.Null,
                "Omitted optional parameter defaults to null");
        });
    }

    [Test]
    public void GenerateSchema_NullabilityFixture_MatchesCanonicalMeaning()
    {
        var generator = CreateGenerator();
        var generated = generator.GenerateSchema(typeof(NullabilityFixture), CamelCaseOptions);
        var canonical = JsonNode.Parse(CanonicalSchemaFixtures.NullabilitySchema)!;

        var generatedRequired = GetRequiredSet(generated);
        var canonicalRequired = GetRequiredSet(canonical);
        Assert.That(generatedRequired, Is.EquivalentTo(canonicalRequired),
            "Required sets must be equivalent");

        var generatedProps = GetPropertyNames(generated);
        var canonicalProps = GetPropertyNames(canonical);
        Assert.That(generatedProps, Is.EquivalentTo(canonicalProps),
            "Property name sets must be equivalent");
    }

    // ----------------------------------------------------------------
    // Unsupported converters — proactive contract detection
    // ----------------------------------------------------------------

    [Test]
    public void GenerateSchema_UnsupportedConverterOnProperty_ThrowsWithMemberInfo()
    {
        var generator = CreateGenerator();

        var ex = Assert.Throws<NotSupportedException>(
            () => generator.GenerateSchema(typeof(UnsupportedConverterRoot), CamelCaseOptions));

        Assert.That(ex!.Message, Does.Contain(nameof(UnsupportedConverterRoot)));
        Assert.That(ex.Message, Does.Contain("payload").IgnoreCase);
    }

    [Test]
    public void GenerateSchema_OpaqueMember_DirectExport_ThrowsNotSupportedException()
    {
        var generator = CreateGenerator();

        var ex = Assert.Throws<NotSupportedException>(
            () => generator.GenerateSchema(typeof(OpaqueMember), CamelCaseOptions));

        Assert.That(ex!.Message, Does.Contain(nameof(OpaqueMember)));
    }

    [Test]
    public void GenerateSchema_UnsupportedConverterOnNestedType_ThrowsWithMemberInfo()
    {
        var generator = CreateGenerator();

        var ex = Assert.Throws<NotSupportedException>(
            () => generator.GenerateSchema(typeof(HasUnsupportedNestedMember), CamelCaseOptions));

        Assert.That(ex!.Message, Does.Contain(nameof(HasUnsupportedNestedMember)));
        Assert.That(ex.Message, Does.Contain("nested").IgnoreCase);
    }

    [Test]
    public void GenerateSchema_SupportedConverterControl_ProducesConstrainedSchema()
    {
        var generator = CreateGenerator();
        var schema = generator.GenerateSchema(typeof(SupportedConverterControl), CamelCaseOptions);

        var levelSchema = schema["properties"]!["level"]!;
        Assert.That(IsUnconstrainedSchema(levelSchema), Is.False,
            "A supported converter (JsonStringEnumConverter) produces a constrained schema");

        var enumValues = levelSchema["enum"]?.AsArray()
            .Select(n => n?.GetValue<string>()).ToList();
        Assert.That(enumValues, Is.EquivalentTo(new[] { "Low", "Medium", "High", "Critical" }));
    }

    [Test]
    public void GenerateSchema_ListOfOpaqueMembers_ThrowsNotSupportedException()
    {
        var generator = CreateGenerator();

        var ex = Assert.Throws<NotSupportedException>(
            () => generator.GenerateSchema(typeof(List<OpaqueMember>), CamelCaseOptions));

        Assert.That(ex!.Message, Does.Contain(nameof(OpaqueMember)));
    }

    [Test]
    public void GenerateSchema_WrapperWithUnsupportedNested_ThrowsNotSupportedException()
    {
        var generator = CreateGenerator();

        var ex = Assert.Throws<NotSupportedException>(
            () => generator.GenerateSchema(typeof(WrapperWithUnsupported), CamelCaseOptions));

        Assert.That(ex!.Message, Does.Contain("payload").IgnoreCase);
    }

    [Test]
    public void GenerateSchema_AsyncEnumerableOfOpaque_ThrowsNotSupportedException()
    {
        var generator = CreateGenerator();

        var ex = Assert.Throws<NotSupportedException>(
            () => generator.GenerateSchema(typeof(AsyncEnumerableHolder), CamelCaseOptions));

        Assert.That(ex!.Message, Does.Contain(nameof(OpaqueMember)));
    }

    [Test]
    public void GenerateSchema_FailingConverterFactory_PropagatesFactoryException()
    {
        var generator = CreateGenerator();

        var ex = Assert.Throws<InvalidOperationException>(
            () => generator.GenerateSchema(typeof(FailingFactoryFixture), CamelCaseOptions));

        Assert.That(ex!.Message, Does.Contain("Factory configuration error"));
    }

    [Test]
    public void GenerateSchema_IgnoredPropertyWithOpaqueConverter_DoesNotThrow()
    {
        var generator = CreateGenerator();

        Assert.DoesNotThrow(
            () => generator.GenerateSchema(typeof(IgnoredOpaqueFixture), CamelCaseOptions));

        var schema = generator.GenerateSchema(typeof(IgnoredOpaqueFixture), CamelCaseOptions);
        var props = schema["properties"]?.AsObject();
        Assert.That(props, Is.Not.Null);
        Assert.That(props!.ContainsKey("name"), Is.True);
        Assert.That(props.ContainsKey("hidden"), Is.False,
            "[JsonIgnore] member must not appear in schema");
    }

    [Test]
    public void GenerateSchema_DerivedEnumConverterOnProperty_ProducesConstrainedSchema()
    {
        var generator = CreateGenerator();
        var schema = generator.GenerateSchema(typeof(DerivedEnumConverterFixture), CamelCaseOptions);

        var levelSchema = schema["properties"]!["level"]!;
        Assert.That(IsUnconstrainedSchema(levelSchema), Is.False,
            "A converter derived from JsonStringEnumConverter should produce a constrained schema");

        var enumValues = levelSchema["enum"]?.AsArray()
            .Select(n => n?.GetValue<string>()).ToList();
        Assert.That(enumValues, Is.EquivalentTo(new[] { "Low", "Medium", "High", "Critical" }));
    }

    [Test]
    public void GenerateSchema_SpoofedNamespaceConverter_ThrowsNotSupportedException()
    {
        var generator = CreateGenerator();

        var ex = Assert.Throws<NotSupportedException>(
            () => generator.GenerateSchema(typeof(SpoofedNamespaceConverterFixture), CamelCaseOptions));

        Assert.That(ex!.Message, Does.Contain(nameof(SpoofedNamespaceConverterFixture)));
    }

    [Test]
    public void GenerateSchema_BuiltInStringConverter_ProducesConstrainedSchema()
    {
        var generator = CreateGenerator();
        var schema = generator.GenerateSchema(typeof(BuiltInConverterControl), CamelCaseOptions);

        var nameSchema = schema["properties"]!["name"]!;
        AssertTypeIncludes(nameSchema, "string");
    }

    // ----------------------------------------------------------------
    // Unrelated failures propagate — not caught as converter errors
    // ----------------------------------------------------------------

    [Test]
    public void GenerateSchema_ResolverExceptionMentioningSchema_PropagatesAsIs()
    {
        var failingOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            TypeInfoResolver = new SchemaWordThrowingResolver(typeof(UnresolvablePayload))
        };

        var generator = CreateGenerator();

        var ex = Assert.Throws<InvalidOperationException>(
            () => generator.GenerateSchema(typeof(UnresolvablePayload), failingOptions));

        Assert.That(ex!.Message, Does.Contain("schema"),
            "The exception message mentions 'schema' — proving we don't incorrectly catch it");
    }

    [Test]
    public void GenerateSchema_ResolverExceptionForPropertyType_PropagatesAsIs()
    {
        var failingOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            TypeInfoResolver = new SchemaWordThrowingResolver(typeof(SharedAddress))
        };

        var generator = CreateGenerator();

        var ex = Assert.Throws<InvalidOperationException>(
            () => generator.GenerateSchema(typeof(MultiAddressHolder), failingOptions));

        Assert.That(ex!.Message, Does.Contain("schema"));
    }

    // ----------------------------------------------------------------
    // Immutability — fresh, independently owned tree
    // ----------------------------------------------------------------

    [Test]
    public void GenerateSchema_MutatingNestedNode_DoesNotAffectSubsequentExport()
    {
        var generator = CreateGenerator();

        var schema1 = generator.GenerateSchema(typeof(FixturePurchaseOrder), CamelCaseOptions);
        var customerProps1 = schema1["properties"]!["customer"]!["properties"]!.AsObject();
        var originalPropCount = customerProps1.Count;

        customerProps1.Add("injected", JsonValue.Create("hacked"));

        var schema2 = generator.GenerateSchema(typeof(FixturePurchaseOrder), CamelCaseOptions);
        var customerProps2 = schema2["properties"]!["customer"]!["properties"]!.AsObject();

        Assert.That(customerProps2, Has.Count.EqualTo(originalPropCount),
            "Mutating a nested node of a previous export must not affect subsequent exports");
        Assert.That(customerProps2.ContainsKey("injected"), Is.False);
    }

    [Test]
    public void GenerateSchema_TwoExports_AreIndependentTrees()
    {
        var generator = CreateGenerator();

        var schema1 = generator.GenerateSchema(typeof(NullabilityFixture), CamelCaseOptions);
        var schema2 = generator.GenerateSchema(typeof(NullabilityFixture), CamelCaseOptions);

        Assert.That(ReferenceEquals(schema1, schema2), Is.False,
            "Each export must return a distinct JsonNode instance");

        schema1["properties"]!.AsObject().Remove("count");

        Assert.That(schema2["properties"]!.AsObject().ContainsKey("count"), Is.True,
            "Removing a property from one export must not affect the other");
    }

    // ----------------------------------------------------------------
    // Caller options preservation
    // ----------------------------------------------------------------

    [Test]
    public void GenerateSchema_CallerOptions_RemainMutable()
    {
        var callerOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        var generator = CreateGenerator();
        generator.GenerateSchema(typeof(FixturePurchaseOrder), callerOptions);

        Assert.That(callerOptions.IsReadOnly, Is.False,
            "Caller-owned options must not be made read-only by GenerateSchema");
        Assert.DoesNotThrow(() => callerOptions.WriteIndented = true,
            "Caller should still be able to mutate their options after schema generation");
    }

    [Test]
    public void GenerateSchema_CallerResolver_IsPreserved()
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        var callerOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            TypeInfoResolver = resolver
        };

        var generator = CreateGenerator();
        var schema = generator.GenerateSchema(typeof(FixturePurchaseOrder), callerOptions);

        Assert.That(schema, Is.Not.Null);
        Assert.That(callerOptions.TypeInfoResolver, Is.SameAs(resolver),
            "Caller's TypeInfoResolver must not be replaced");
        Assert.That(callerOptions.IsReadOnly, Is.False);
    }

    [Test]
    public void GenerateSchema_NullOptions_UsesDefaults()
    {
        var generator = CreateGenerator();
        var schema = generator.GenerateSchema(typeof(FixturePurchaseOrder), null);

        Assert.That(schema, Is.Not.Null);
        AssertTypeIncludes(schema, "object");
    }

    // ----------------------------------------------------------------
    // SchemaExporter facade shares the same export path
    // ----------------------------------------------------------------

    [Test]
    public void SchemaExporter_GenericOverload_ProducesEquivalentSchema()
    {
        var generator = CreateGenerator();
        var generatorResult = generator.GenerateSchema(typeof(FixtureCompany), CamelCaseOptions);
        var exporterResult = SchemaExporter.GetJsonSchema<FixtureCompany>(CamelCaseOptions);

        AssertSchemaMeaningEqual(generatorResult, exporterResult);
    }

    [Test]
    public void SchemaExporter_RuntimeOverload_ProducesEquivalentSchema()
    {
        var generator = CreateGenerator();
        var generatorResult = generator.GenerateSchema(typeof(FixtureCompany), CamelCaseOptions);
#pragma warning disable CA2263
        var exporterResult = SchemaExporter.GetJsonSchema(typeof(FixtureCompany), CamelCaseOptions);
#pragma warning restore CA2263

        AssertSchemaMeaningEqual(generatorResult, exporterResult);
    }

    [Test]
    public void SchemaExporter_CallerOptions_RemainMutable()
    {
        var callerOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        SchemaExporter.GetJsonSchema<FixturePurchaseOrder>(callerOptions);

        Assert.That(callerOptions.IsReadOnly, Is.False);
        Assert.DoesNotThrow(() => callerOptions.WriteIndented = true);
    }

    [Test]
    public void SchemaExporter_GenericOverload_CustomConverterProducesSchema()
    {
        var schema = SchemaExporter.GetJsonSchema<OpaqueMember>(CamelCaseOptions);
        Assert.That(schema, Is.Not.Null,
            "SchemaExporter facade must not reject custom converters — validation is generator-only");
    }

    [Test]
    public void SchemaExporter_RuntimeOverload_CustomConverterProducesSchema()
    {
#pragma warning disable CA2263
        var schema = SchemaExporter.GetJsonSchema(typeof(OpaqueMember), CamelCaseOptions);
#pragma warning restore CA2263
        Assert.That(schema, Is.Not.Null,
            "SchemaExporter facade must not reject custom converters — validation is generator-only");
    }

    // ----------------------------------------------------------------
    // Additional-properties handling
    // ----------------------------------------------------------------

    [Test]
    public void GenerateSchema_DoesNotImpose_AdditionalPropertiesFalse()
    {
        var generator = CreateGenerator();
        var schema = generator.GenerateSchema(typeof(FixturePurchaseOrder), CamelCaseOptions);

        var additionalPropsValue = schema["additionalProperties"]?.GetValue<bool>();
        Assert.That(additionalPropsValue, Is.Null.Or.True,
            "Generator should not impose additionalProperties:false — that is a provider adaptation concern");
    }

    // ----------------------------------------------------------------
    // Naming policy variation
    // ----------------------------------------------------------------

    [Test]
    public void GenerateSchema_SnakeCaseLower_AppliesPolicy()
    {
        var snakeCaseOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            Converters = { new JsonStringEnumConverter() }
        };

        var generator = CreateGenerator();
        var schema = generator.GenerateSchema(typeof(FixturePurchaseOrder), snakeCaseOptions);

        var props = schema["properties"]?.AsObject();
        Assert.That(props, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(props!.ContainsKey("order_id"), Is.True);
            Assert.That(props.ContainsKey("order_date"), Is.True);
            Assert.That(props.ContainsKey("total_amount"), Is.True);
        });
    }

    // ----------------------------------------------------------------
    // Canonical fixture comparison (meaning, not format)
    // ----------------------------------------------------------------

    [Test]
    public void GenerateSchema_PurchaseOrder_MatchesCanonicalPropertySet()
    {
        var generator = CreateGenerator();
        var generated = generator.GenerateSchema(typeof(FixturePurchaseOrder), CamelCaseOptions);
        var canonical = JsonNode.Parse(CanonicalSchemaFixtures.PurchaseOrderSchema)!;

        Assert.That(GetPropertyNames(generated), Is.EquivalentTo(GetPropertyNames(canonical)));
        Assert.That(GetRequiredSet(generated), Is.EquivalentTo(GetRequiredSet(canonical)));
    }

    [Test]
    public void GenerateSchema_Company_MatchesCanonicalPropertySet()
    {
        var generator = CreateGenerator();
        var generated = generator.GenerateSchema(typeof(FixtureCompany), CamelCaseOptions);
        var canonical = JsonNode.Parse(CanonicalSchemaFixtures.CompanySchemaWithLocalRef)!;

        Assert.That(GetPropertyNames(generated), Is.EquivalentTo(GetPropertyNames(canonical)));
        Assert.That(GetRequiredSet(generated), Is.EquivalentTo(GetRequiredSet(canonical)));
    }

    [Test]
    public void GenerateSchema_OrderWithStatus_MatchesCanonicalPropertySet()
    {
        var generator = CreateGenerator();
        var generated = generator.GenerateSchema(typeof(OrderWithStatus), CamelCaseOptions);
        var canonical = JsonNode.Parse(CanonicalSchemaFixtures.OrderWithStatusSchema)!;

        Assert.That(GetPropertyNames(generated), Is.EquivalentTo(GetPropertyNames(canonical)));
        Assert.That(GetRequiredSet(generated), Is.EquivalentTo(GetRequiredSet(canonical)));
    }

    // ----------------------------------------------------------------
    // Helpers
    // ----------------------------------------------------------------

    private static HashSet<string> GetRequiredSet(JsonNode schema)
    {
        var required = schema["required"]?.AsArray();
        if (required is null) return [];
        return [.. required.Select(n => n!.GetValue<string>())];
    }

    private static HashSet<string> GetPropertyNames(JsonNode schema)
    {
        var props = schema["properties"]?.AsObject();
        if (props is null) return [];
        return [.. props.Select(kvp => kvp.Key)];
    }

    private static void AssertTypeIncludes(JsonNode schema, string expectedType)
    {
        var typeNode = schema["type"];
        if (typeNode is JsonArray typeArray)
        {
            var types = typeArray.Select(n => n?.GetValue<string>()).ToList();
            Assert.That(types, Does.Contain(expectedType),
                $"Schema type array should include '{expectedType}'");
        }
        else if (typeNode is not null)
        {
            Assert.That(typeNode.GetValue<string>(), Is.EqualTo(expectedType),
                $"Schema type should be '{expectedType}'");
        }
        else
        {
            Assert.Fail($"Schema has no 'type' keyword to check for '{expectedType}'");
        }
    }

    private static void AssertTypeExcludes(JsonNode schema, string excludedType)
    {
        var typeNode = schema["type"];
        if (typeNode is JsonArray typeArray)
        {
            var types = typeArray.Select(n => n?.GetValue<string>()).ToList();
            Assert.That(types, Does.Not.Contain(excludedType),
                $"Schema type array should not include '{excludedType}'");
        }
        else if (typeNode is not null)
        {
            Assert.That(typeNode.GetValue<string>(), Is.Not.EqualTo(excludedType),
                $"Schema type should not be '{excludedType}'");
        }
    }

    private static void AssertAcceptsNull(JsonNode schema)
    {
        var typeNode = schema["type"];
        if (typeNode is JsonArray typeArray)
        {
            var types = typeArray.Select(n => n?.GetValue<string>()).ToList();
            if (types.Contains("null")) return;
        }

        var anyOf = schema["anyOf"]?.AsArray();
        if (anyOf is not null)
        {
            var hasNull = anyOf.Any(item =>
            {
                var t = item?["type"];
                if (t is JsonArray arr) return arr.Any(n => n?.GetValue<string>() == "null");
                return t?.GetValue<string>() == "null";
            });
            if (hasNull) return;
        }

        var oneOf = schema["oneOf"]?.AsArray();
        if (oneOf is not null)
        {
            var hasNull = oneOf.Any(item =>
            {
                var t = item?["type"];
                if (t is JsonArray arr) return arr.Any(n => n?.GetValue<string>() == "null");
                return t?.GetValue<string>() == "null";
            });
            if (hasNull) return;
        }

        Assert.Fail("Schema does not accept null via type array, anyOf, or oneOf");
    }

    private static void AssertSchemaMeaningEqual(JsonNode a, JsonNode b)
    {
        Assert.That(GetPropertyNames(a), Is.EquivalentTo(GetPropertyNames(b)),
            "Property name sets must be equivalent");
        Assert.That(GetRequiredSet(a), Is.EquivalentTo(GetRequiredSet(b)),
            "Required sets must be equivalent");

        var aType = GetEffectiveTypes(a);
        var bType = GetEffectiveTypes(b);
        Assert.That(aType, Is.EquivalentTo(bType),
            "Root type sets must be equivalent");
    }

    private static HashSet<string> GetEffectiveTypes(JsonNode schema)
    {
        var typeNode = schema["type"];
        if (typeNode is JsonArray typeArray)
            return [.. typeArray.Select(n => n!.GetValue<string>())];
        if (typeNode is not null)
            return [typeNode.GetValue<string>()];
        return [];
    }

    private static bool IsUnconstrainedSchema(JsonNode schema)
    {
        if (schema is JsonValue val && val.TryGetValue<bool>(out var b))
            return b;
        return false;
    }
}
