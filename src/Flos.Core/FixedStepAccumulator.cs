using System;

namespace Flos
{

/// <summary>
/// Accumulates elapsed time for a host-driven, fixed-step invocation loop.
/// </summary>
/// <remarks>
/// This type does not read a clock, drive a runtime, or synchronize concurrent callers.
/// The host decides when to add elapsed time, consume completed steps, and discard backlog.
/// </remarks>
public sealed class FixedStepAccumulator
{
    private readonly long _stepTicks;
    private long _backlogTicks;

    /// <summary>
    /// Initializes an accumulator with the canonical fixed step.
    /// </summary>
    /// <param name="step">The positive, quantized duration of one fixed step.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="step"/> is not positive.</exception>
    public FixedStepAccumulator(TimeSpan step)
    {
        if (step <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(step), "The fixed step must be positive.");
        }

        Step = step;
        _stepTicks = step.Ticks;
    }

    /// <summary>Gets the canonical duration of one fixed step.</summary>
    public TimeSpan Step { get; }

    /// <summary>Gets all elapsed time that has not been consumed or discarded.</summary>
    public TimeSpan Backlog => TimeSpan.FromTicks(_backlogTicks);

    /// <summary>Gets the number of complete fixed steps currently due.</summary>
    public long WholeStepsDue => _backlogTicks / _stepTicks;

    /// <summary>Gets the backlog remaining after all whole steps are removed.</summary>
    public TimeSpan Remainder => TimeSpan.FromTicks(_backlogTicks % _stepTicks);

    /// <summary>Gets <see cref="Remainder"/> as a fraction of <see cref="Step"/>.</summary>
    public double RemainderRatio => (_backlogTicks % _stepTicks) / (double)_stepTicks;

    /// <summary>Adds non-negative elapsed time to the backlog.</summary>
    /// <param name="elapsed">The elapsed duration supplied by the host.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="elapsed"/> is negative.</exception>
    /// <exception cref="OverflowException">The updated backlog cannot be represented by <see cref="TimeSpan"/>.</exception>
    public void Add(TimeSpan elapsed)
    {
        long elapsedTicks = elapsed.Ticks;
        if (elapsedTicks < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(elapsed), "Elapsed time cannot be negative.");
        }

        // Commit only after checked arithmetic succeeds so invalid input cannot mutate backlog.
        long updatedBacklog = checked(_backlogTicks + elapsedTicks);
        _backlogTicks = updatedBacklog;
    }

    /// <summary>Consumes exactly one due fixed step.</summary>
    /// <exception cref="InvalidOperationException">No whole step is due.</exception>
    public void ConsumeOne()
    {
        if (_backlogTicks < _stepTicks)
        {
            throw new InvalidOperationException("No whole fixed step is due.");
        }

        _backlogTicks -= _stepTicks;
    }

    /// <summary>Discards every whole step and preserves the sub-step remainder.</summary>
    /// <returns>The number of discarded whole steps.</returns>
    public long DiscardWholeSteps()
    {
        long discarded = _backlogTicks / _stepTicks;
        _backlogTicks %= _stepTicks;
        return discarded;
    }

    /// <summary>Clears the complete backlog.</summary>
    public void Reset()
    {
        _backlogTicks = 0;
    }
}
}
