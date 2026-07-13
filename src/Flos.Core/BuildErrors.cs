using System;
using System.Collections.Generic;

namespace Flos
{

/// <summary>Reports the complete, deterministic set of static composition errors.</summary>
public sealed class BuildException : Exception
{
    internal BuildException(BuildError[] errors)
        : base(CreateMessage(errors.Length))
    {
        Errors = FrozenList.Wrap(errors);
    }

    /// <summary>
    /// Gets errors in stable validation-category and declaration order.
    /// </summary>
    public IReadOnlyList<BuildError> Errors { get; }

    private static string CreateMessage(int count) =>
        count == 1
            ? "Runtime composition contains one static build error."
            : $"Runtime composition contains {count} static build errors.";
}

/// <summary>Describes one machine-readable static composition error.</summary>
public sealed class BuildError
{
    internal BuildError(string code, string[] relatedIds, string[] cyclePath)
    {
        Code = code;
        RelatedIds = FrozenList.Wrap(relatedIds);
        CyclePath = FrozenList.Wrap(cyclePath);
    }

    /// <summary>
    /// Gets the stable kebab-case error code. Published code spellings are compatibility
    /// contracts; consumers must not parse <see cref="Exception.Message"/>.
    /// </summary>
    public string Code { get; }

    /// <summary>
    /// Gets stable IDs whose positional roles are defined by the approved public API
    /// baseline for this <see cref="Code"/>.
    /// </summary>
    public IReadOnlyList<string> RelatedIds { get; }

    /// <summary>
    /// Gets the closed stable-ID cycle path, or an empty frozen list for non-cycle errors.
    /// </summary>
    public IReadOnlyList<string> CyclePath { get; }
}

internal static class BuildErrorCodes
{
    internal const string DuplicateModuleId = "duplicate-module-id";
    internal const string DuplicateScheduleId = "duplicate-schedule-id";
    internal const string DuplicateNodeId = "duplicate-node-id";
    internal const string InvalidModuleToken = "invalid-module-token";
    internal const string ModuleCycle = "module-cycle";
    internal const string InvalidNodeToken = "invalid-node-token";
    internal const string CrossScheduleNodeToken = "cross-schedule-node-token";
    internal const string ScheduleCycle = "schedule-cycle";
    internal const string MissingCompletion = "missing-completion";
    internal const string DuplicateCompletion = "duplicate-completion";
    internal const string ConflictingNodeModuleAssociation =
        "conflicting-node-module-association";
    internal const string DuplicateOwnership = "duplicate-ownership";
}
}
