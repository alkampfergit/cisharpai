namespace Cisharpai.StructuredOutput.Contracts;

/// <summary>
/// Resolves an <see cref="EnforcementPlan"/> from the requested enforcement
/// mode and the schema adaptation result. Strict/Auto selection and
/// downgrade rules are owned by the concrete implementation.
/// </summary>
public interface IEnforcementPlanResolver
{
    /// <param name="requestedMode">The enforcement mode the caller asked for.</param>
    /// <param name="adaptationResult">Schema adaptation result from the adapter.</param>
    /// <param name="effectiveTarget">
    /// The model/deployment that will receive the request, extracted from
    /// <c>ExtraParameters.model</c> (takes precedence) or <c>request.Model</c>.
    /// When null the client's configured default is assumed — the resolver
    /// treats this as matching the declared profile model.
    /// </param>
    EnforcementPlan Resolve(
        SchemaEnforcement requestedMode,
        SchemaAdaptationResult adaptationResult,
        string? effectiveTarget = null);
}
