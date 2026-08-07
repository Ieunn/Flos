namespace Flos
{

/// <summary>Publishes behavior-level identities for persisted project data.</summary>
public static class FlosCompatibility
{
    /// <summary>
    /// Identifies execution semantics that can affect deterministic Schedule outcomes.
    /// </summary>
    /// <remarks>
    /// Persist this value when a project needs to reject behaviorally incompatible saves or
    /// replays. Source revisions and package versions remain diagnostics, not compatibility keys.
    /// </remarks>
    public const string ExecutionContractId = "flos.execution.v1";
}

}
