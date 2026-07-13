using System;

namespace Flos
{

/// <summary>Identifies a Schedule by its stable, ordinal text value.</summary>
public readonly struct ScheduleId : IEquatable<ScheduleId>
{
    private readonly string? _value;

    /// <summary>Creates an identifier while preserving the supplied text exactly.</summary>
    /// <param name="value">The non-empty identifier text.</param>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="value"/> is empty.</exception>
    public ScheduleId(string value)
    {
        if (value is null)
        {
            throw new ArgumentNullException(nameof(value));
        }

        if (value.Length == 0)
        {
            throw new ArgumentException("A Schedule ID cannot be empty.", nameof(value));
        }

        _value = value;
    }

    /// <summary>Gets the original text, or an empty string for the default value.</summary>
    public string Value => _value ?? string.Empty;

    /// <inheritdoc/>
    public bool Equals(ScheduleId other) =>
        string.Equals(_value, other._value, StringComparison.Ordinal);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is ScheduleId other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() =>
        _value is null ? 0 : StringComparer.Ordinal.GetHashCode(_value);

    /// <inheritdoc/>
    public override string ToString() => Value;

    /// <summary>Compares two identifiers using ordinal text equality.</summary>
    public static bool operator ==(ScheduleId left, ScheduleId right) => left.Equals(right);

    /// <summary>Compares two identifiers using ordinal text inequality.</summary>
    public static bool operator !=(ScheduleId left, ScheduleId right) => !left.Equals(right);
}

/// <summary>Represents the single value used by a Schedule with no business output.</summary>
public readonly struct Unit : IEquatable<Unit>
{
    /// <summary>Gets the stateless Unit value.</summary>
    public static Unit Value => default;

    /// <inheritdoc/>
    public bool Equals(Unit other) => true;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is Unit;

    /// <inheritdoc/>
    public override int GetHashCode() => 0;

    /// <summary>Reports equality because every Unit value is the same value.</summary>
    public static bool operator ==(Unit left, Unit right) => true;

    /// <summary>Reports inequality; every Unit value is the same value.</summary>
    public static bool operator !=(Unit left, Unit right) => false;
}

/// <summary>
/// Carries the identity of a node declaration back to its owning Schedule builder.
/// </summary>
/// <remarks>
/// This is an opaque Build token. Its default value is invalid, and it has no public
/// equality, serialization, or runtime lookup contract.
/// </remarks>
public readonly struct NodeRef
{
    private readonly ScheduleDefinition? _schedule;
    private readonly int _nodeOrdinal;

    internal NodeRef(ScheduleDefinition schedule, int nodeOrdinal)
    {
        _schedule = schedule;
        _nodeOrdinal = nodeOrdinal;
    }

    internal ScheduleDefinition? Schedule => _schedule;

    internal int NodeOrdinal => _nodeOrdinal;

    internal bool SameToken(NodeRef other) =>
        ReferenceEquals(_schedule, other._schedule) && _nodeOrdinal == other._nodeOrdinal;
}
}
