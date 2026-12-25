namespace Cisharpai.StructuredOutput.Contracts;

/// <summary>
/// Resolves an <see cref="EnforcementPlan"/> from the requested enforcement
/// mode and the schema adaptation result. Strict/Auto selection and
/// downgrade rules are owned by the concrete implementation.
/// </summary>
public interface IEnforcementPlanResolver
{
    EnforcementPlan Resolve(
        SchemaEnforcement requestedMode,
        SchemaAdaptationResult adaptationResult);
}
