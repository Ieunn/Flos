using System;

namespace Flos
{

/// <summary>Identifies the execution boundary that produced a Runtime fault.</summary>
public enum RuntimeFaultKind : byte
{
    /// <summary>A Schedule node threw while an Invocation was executing.</summary>
    ScheduleNode = 0,

    /// <summary>A Schedule output factory threw at the completed-output boundary.</summary>
    ScheduleOutputFactory = 1,

    /// <summary>A Runtime-owned Module operation failed.</summary>
    BackgroundOperation = 2
}

/// <summary>
/// Describes the first fault committed by one Runtime while preserving its original exception.
/// </summary>
/// <remarks>
/// Instances are created only by Core. Location properties not applicable to <see cref="Kind"/>
/// are null; a background operation is identified by both Module and operation ID.
/// </remarks>
public sealed class RuntimeFault
{
    internal RuntimeFault(
        RuntimeFaultKind kind,
        Exception exception,
        ScheduleId? scheduleId,
        long? lastCompletedSequence,
        long? attemptedSequence,
        string? nodeId,
        string? moduleId,
        string? operationId)
    {
        Kind = kind;
        Exception = exception ?? throw new ArgumentNullException(nameof(exception));
        ScheduleId = scheduleId;
        LastCompletedSequence = lastCompletedSequence;
        AttemptedSequence = attemptedSequence;
        NodeId = nodeId;
        ModuleId = moduleId;
        OperationId = operationId;
    }

    /// <summary>Gets the boundary that produced this fault.</summary>
    public RuntimeFaultKind Kind { get; }

    /// <summary>Gets the original exception object caught by Core.</summary>
    public Exception Exception { get; }

    /// <summary>Gets the affected Schedule, or null for a background operation.</summary>
    public ScheduleId? ScheduleId { get; }

    /// <summary>Gets that Schedule's last completed sequence, or null when not applicable.</summary>
    public long? LastCompletedSequence { get; }

    /// <summary>Gets the attempted Schedule sequence, or null when not applicable.</summary>
    public long? AttemptedSequence { get; }

    /// <summary>Gets the failed node ID, or null when the fault was not from a node.</summary>
    public string? NodeId { get; }

    /// <summary>Gets the owning Module ID for a background operation, otherwise null.</summary>
    public string? ModuleId { get; }

    /// <summary>Gets the Module-local operation ID for a background operation, otherwise null.</summary>
    public string? OperationId { get; }

    internal static RuntimeFault FromBackgroundOperation(
        string moduleId,
        string operationId,
        Exception exception) =>
        new RuntimeFault(
            RuntimeFaultKind.BackgroundOperation,
            exception,
            scheduleId: null,
            lastCompletedSequence: null,
            attemptedSequence: null,
            nodeId: null,
            moduleId,
            operationId);

    internal static RuntimeFault FromScheduleNode(
        ScheduleId scheduleId,
        long lastCompletedSequence,
        long attemptedSequence,
        string nodeId,
        Exception exception) =>
        new RuntimeFault(
            RuntimeFaultKind.ScheduleNode,
            exception,
            scheduleId,
            lastCompletedSequence,
            attemptedSequence,
            nodeId,
            moduleId: null,
            operationId: null);

    internal static RuntimeFault FromScheduleOutputFactory(
        ScheduleId scheduleId,
        long lastCompletedSequence,
        long attemptedSequence,
        Exception exception) =>
        new RuntimeFault(
            RuntimeFaultKind.ScheduleOutputFactory,
            exception,
            scheduleId,
            lastCompletedSequence,
            attemptedSequence,
            nodeId: null,
            moduleId: null,
            operationId: null);
}

}
