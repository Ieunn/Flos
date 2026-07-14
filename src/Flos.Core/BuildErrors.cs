using System;
using System.Collections.Generic;

namespace Flos
{

/// <summary>Reports the complete, deterministic set of static composition errors.</summary>
public sealed class BuildException : Exception
{
    internal BuildException(BuildError[] errors)
        : base(CreateMessage(errors))
    {
        Errors = FrozenList.Wrap(errors);
    }

    /// <summary>
    /// Gets errors in stable validation-category and declaration order.
    /// </summary>
    public IReadOnlyList<BuildError> Errors { get; }

    private static string CreateMessage(BuildError[] errors)
    {
        string summary = errors.Length == 1
            ? "Runtime composition contains one static build error."
            : $"Runtime composition contains {errors.Length} static build errors.";
        return errors.Length == 0 ? summary : $"{summary} {errors[0].Message}";
    }
}

/// <summary>Describes one static composition error for code and human readers.</summary>
public sealed class BuildError
{
    internal BuildError(string code, string[] relatedIds, string[] cyclePath)
    {
        Code = code;
        RelatedIds = FrozenList.Wrap(relatedIds);
        CyclePath = FrozenList.Wrap(cyclePath);
        Message = CreateMessage(code, relatedIds, cyclePath);
    }

    /// <summary>
    /// Gets the stable kebab-case error code. Published code spellings are compatibility
    /// contracts; consumers must not parse <see cref="Exception.Message"/>.
    /// </summary>
    public string Code { get; }

    /// <summary>Gets a human-readable description that is not a compatibility contract.</summary>
    public string Message { get; }

    /// <summary>
    /// Gets stable IDs whose positional roles are defined by the matching
    /// <see cref="BuildErrorCodes"/> constant.
    /// </summary>
    public IReadOnlyList<string> RelatedIds { get; }

    /// <summary>
    /// Gets the closed stable-ID cycle path, or an empty frozen list for non-cycle errors.
    /// </summary>
    public IReadOnlyList<string> CyclePath { get; }

    /// <inheritdoc/>
    public override string ToString() => $"{Code}: {Message}";

    private static string CreateMessage(
        string code,
        string[] relatedIds,
        string[] cyclePath)
    {
        switch (code)
        {
            case BuildErrorCodes.DuplicateModuleId:
                return $"Module ID '{relatedIds[0]}' is declared more than once.";
            case BuildErrorCodes.DuplicateScheduleId:
                return $"Schedule ID '{relatedIds[0]}' is declared more than once.";
            case BuildErrorCodes.DuplicateNodeId:
                return $"Schedule '{relatedIds[0]}' declares node " +
                    $"'{relatedIds[1]}' more than once.";
            case BuildErrorCodes.InvalidModuleToken:
                return relatedIds.Length == 2
                    ? $"Module '{relatedIds[0]}' depends on foreign Module " +
                        $"'{relatedIds[1]}'."
                    : $"Node '{relatedIds[1]}' in Schedule '{relatedIds[0]}' " +
                        $"references foreign Module '{relatedIds[2]}'.";
            case BuildErrorCodes.ModuleCycle:
                return $"Module dependency cycle: {string.Join(" -> ", cyclePath)}.";
            case BuildErrorCodes.InvalidNodeToken:
                return relatedIds.Length == 1
                    ? $"Schedule '{relatedIds[0]}' contains an invalid node reference."
                    : $"Schedule '{relatedIds[0]}' references node '{relatedIds[2]}' " +
                        $"from a foreign Runtime builder.";
            case BuildErrorCodes.CrossScheduleNodeToken:
                return $"Node '{relatedIds[2]}' from Schedule '{relatedIds[1]}' " +
                    $"cannot be ordered in Schedule '{relatedIds[0]}'.";
            case BuildErrorCodes.ScheduleCycle:
                return $"Schedule '{relatedIds[0]}' contains a node cycle: " +
                    $"{string.Join(" -> ", cyclePath)}.";
            case BuildErrorCodes.MissingCompletion:
                return $"Schedule '{relatedIds[0]}' has no output factory.";
            case BuildErrorCodes.DuplicateCompletion:
                return $"Schedule '{relatedIds[0]}' has more than one output factory.";
            case BuildErrorCodes.ConflictingNodeModuleAssociation:
                return $"Node '{relatedIds[1]}' in Schedule '{relatedIds[0]}' " +
                    $"is associated with both '{relatedIds[2]}' and '{relatedIds[3]}'.";
            case BuildErrorCodes.DuplicateOwnership:
                return $"The same resource is owned by Modules '{relatedIds[0]}' and '{relatedIds[1]}'.";
            default:
                return "Runtime composition is invalid.";
        }
    }
}

/// <summary>Defines the stable machine-readable codes and related-ID schemas for Build errors.</summary>
public static class BuildErrorCodes
{
    /// <summary>RelatedIds: duplicated Module ID.</summary>
    public const string DuplicateModuleId = "duplicate-module-id";

    /// <summary>RelatedIds: duplicated Schedule ID.</summary>
    public const string DuplicateScheduleId = "duplicate-schedule-id";

    /// <summary>RelatedIds: Schedule ID, duplicated node ID.</summary>
    public const string DuplicateNodeId = "duplicate-node-id";

    /// <summary>
    /// RelatedIds: owner Module ID and foreign Module ID for a dependency; or Schedule ID,
    /// node ID, and foreign Module ID for an association.
    /// </summary>
    public const string InvalidModuleToken = "invalid-module-token";

    /// <summary>
    /// RelatedIds: Module IDs in the cycle without the closing repeat. CyclePath contains the
    /// same path with its first ID repeated at the end.
    /// </summary>
    public const string ModuleCycle = "module-cycle";

    /// <summary>
    /// RelatedIds: target Schedule ID when the token is structurally invalid; or target
    /// Schedule ID, referenced Schedule ID, and referenced node ID for a foreign Runtime.
    /// </summary>
    public const string InvalidNodeToken = "invalid-node-token";

    /// <summary>RelatedIds: target Schedule ID, source Schedule ID, source node ID.</summary>
    public const string CrossScheduleNodeToken = "cross-schedule-node-token";

    /// <summary>
    /// RelatedIds: Schedule ID followed by node IDs in the cycle without the closing repeat.
    /// CyclePath contains the node path with its first ID repeated at the end.
    /// </summary>
    public const string ScheduleCycle = "schedule-cycle";

    /// <summary>RelatedIds: Schedule ID.</summary>
    public const string MissingCompletion = "missing-completion";

    /// <summary>RelatedIds: Schedule ID.</summary>
    public const string DuplicateCompletion = "duplicate-completion";

    /// <summary>RelatedIds: Schedule ID, node ID, first Module ID, conflicting Module ID.</summary>
    public const string ConflictingNodeModuleAssociation =
        "conflicting-node-module-association";

    /// <summary>RelatedIds: first owning Module ID, duplicate owning Module ID.</summary>
    public const string DuplicateOwnership = "duplicate-ownership";
}
}
