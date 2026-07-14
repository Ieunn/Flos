using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Threading;

namespace Flos.Config
{
    /// <summary>
    /// Validates strongly typed configuration roots, stages them concurrently with
    /// latest-valid-wins semantics, and atomically publishes them from one writer.
    /// </summary>
    /// <typeparam name="T">The deeply immutable project configuration root type.</typeparam>
    public sealed class ConfigSlot<T>
        where T : class
    {
        private readonly Func<T, IReadOnlyList<ConfigValidationIssue>> _validator;
        private ConfigSnapshot<T> _current;
        private StageState _stageState;
        private long _lastProposalSequence = -1;
        private int _applyInProgress;

        /// <summary>
        /// Initializes a slot after synchronously validating its initial value.
        /// </summary>
        /// <param name="initialValue">The non-null initial deeply immutable root.</param>
        /// <param name="validator">
        /// A pure, thread-safe aggregate validator. An empty report is valid.
        /// </param>
        /// <exception cref="ArgumentNullException">
        /// <paramref name="initialValue"/> or <paramref name="validator"/> is
        /// <see langword="null"/>.
        /// </exception>
        /// <exception cref="ConfigValidationException">
        /// The validator normally returns a non-empty report for <paramref name="initialValue"/>.
        /// </exception>
        /// <exception cref="InvalidOperationException">
        /// The validator returns a null report or a report containing a null issue.
        /// </exception>
        /// <remarks>
        /// The validator runs synchronously on the constructing thread. Validator exceptions
        /// propagate unchanged.
        /// </remarks>
        public ConfigSlot(
            T initialValue,
            Func<T, IReadOnlyList<ConfigValidationIssue>> validator)
        {
            if (initialValue is null)
            {
                throw new ArgumentNullException(nameof(initialValue));
            }

            if (validator is null)
            {
                throw new ArgumentNullException(nameof(validator));
            }

            _validator = validator;
            IReadOnlyList<ConfigValidationIssue> issues = ValidateAndFreeze(initialValue);
            if (issues.Count != 0)
            {
                throw new ConfigValidationException(issues);
            }

            _current = new ConfigSnapshot<T>(0, initialValue);
            _stageState = StageState.CreateWithoutPending(-1);
        }

        /// <summary>
        /// Gets the latest complete snapshot through one atomic reference read.
        /// </summary>
        public ConfigSnapshot<T> Current => Volatile.Read(ref _current);

        /// <summary>Gets the value from the latest atomically published snapshot.</summary>
        public T CurrentValue => Volatile.Read(ref _current).Value;

        /// <summary>
        /// Allocates a token that captures the source ordering of a configuration proposal.
        /// </summary>
        /// <returns>A token owned by this slot.</returns>
        /// <exception cref="OverflowException">
        /// The last proposal sequence is already at its maximum.
        /// </exception>
        /// <remarks>
        /// Call this method when the source event arrives, before asynchronously decoding or
        /// loading its candidate. Allocating a token does not validate or change pending state.
        /// </remarks>
        public ConfigProposalToken<T> BeginProposal()
        {
            return new ConfigProposalToken<T>(this, AllocateProposalSequence());
        }

        /// <summary>
        /// Allocates a proposal token, validates a candidate on the caller thread, and
        /// atomically attempts to make a valid candidate the latest pending proposal.
        /// </summary>
        /// <param name="candidate">The non-null candidate configuration root.</param>
        /// <returns>A frozen staged, superseded, or rejected result.</returns>
        /// <exception cref="ArgumentNullException">
        /// <paramref name="candidate"/> is <see langword="null"/>.
        /// </exception>
        /// <exception cref="InvalidOperationException">
        /// The validator returns a null report or a report containing a null issue.
        /// </exception>
        /// <exception cref="OverflowException">
        /// The last proposal sequence is already at its maximum.
        /// </exception>
        /// <remarks>
        /// Validator exceptions propagate unchanged. They do not change Current or pending
        /// state, although the already allocated proposal sequence remains a legal hole.
        /// </remarks>
        public ConfigStageResult Stage(T candidate)
        {
            if (candidate is null)
            {
                throw new ArgumentNullException(nameof(candidate));
            }

            return Stage(BeginProposal(), candidate);
        }

        /// <summary>
        /// Validates a candidate on the caller thread and atomically attempts to make it the
        /// latest pending proposal according to the token's source sequence.
        /// </summary>
        /// <param name="proposal">A proposal token created by this slot.</param>
        /// <param name="candidate">The non-null candidate configuration root.</param>
        /// <returns>A frozen staged, superseded, or rejected result.</returns>
        /// <exception cref="ArgumentException">
        /// <paramref name="proposal"/> is default or was created by another slot.
        /// </exception>
        /// <exception cref="ArgumentNullException">
        /// <paramref name="candidate"/> is <see langword="null"/>.
        /// </exception>
        /// <exception cref="InvalidOperationException">
        /// The validator returns a null report or a report containing a null issue.
        /// </exception>
        /// <remarks>
        /// Validator exceptions propagate unchanged. They do not change Current or pending
        /// state. A valid candidate is superseded when a higher valid source sequence has
        /// already been staged, even if that newer candidate finished decoding first.
        /// </remarks>
        public ConfigStageResult Stage(ConfigProposalToken<T> proposal, T candidate)
        {
            if (!ReferenceEquals(proposal.Slot, this))
            {
                throw new ArgumentException(
                    "The proposal token was not created by this configuration slot.",
                    nameof(proposal));
            }

            if (candidate is null)
            {
                throw new ArgumentNullException(nameof(candidate));
            }

            long sequence = proposal.ProposalSequence;
            IReadOnlyList<ConfigValidationIssue> issues = ValidateAndFreeze(candidate);
            if (issues.Count != 0)
            {
                return new ConfigStageResult(ConfigStageStatus.Rejected, sequence, issues);
            }

            StageState observed = Volatile.Read(ref _stageState);
            if (sequence <= observed.HighestStagedValidSequence)
            {
                return new ConfigStageResult(
                    ConfigStageStatus.Superseded,
                    sequence,
                    issues);
            }

            // Apply is an exact-zero-allocation path. Preallocate its snapshot, change, and
            // immutable CAS successor here on the explicitly allocatable Stage path.
            var pending = new PendingProposal(candidate, sequence);
            var staged = new ConfigStageResult(ConfigStageStatus.Staged, sequence, issues);
            StageState replacement = StageState.CreateWithPending(sequence, pending);

            while (true)
            {
                if (sequence <= observed.HighestStagedValidSequence)
                {
                    return new ConfigStageResult(
                        ConfigStageStatus.Superseded,
                        sequence,
                        issues);
                }

                StageState winner =
                    Interlocked.CompareExchange(ref _stageState, replacement, observed);
                if (ReferenceEquals(winner, observed))
                {
                    return staged;
                }

                observed = winner;
            }
        }

        /// <summary>
        /// Detaches the latest pending proposal at one CAS linearization point and publishes
        /// it as the next revision.
        /// </summary>
        /// <param name="change">
        /// When this method returns <see langword="true"/>, receives the complete publication
        /// change.
        /// </param>
        /// <returns>
        /// <see langword="true"/> when a pending proposal was applied; otherwise
        /// <see langword="false"/>.
        /// </returns>
        /// <exception cref="InvalidOperationException">
        /// Another writer is concurrently executing this method.
        /// </exception>
        /// <exception cref="OverflowException">The current revision is already at its maximum.</exception>
        /// <remarks>
        /// The caller designates a single writer. Stage may run concurrently. A proposal whose
        /// CAS occurs after this method's detach remains pending for the next boundary.
        /// </remarks>
        public bool TryApplyLatest([MaybeNullWhen(false)] out ConfigChange<T> change)
        {
            if (Interlocked.CompareExchange(ref _applyInProgress, 1, 0) != 0)
            {
                throw new InvalidOperationException(
                    "Only one writer may execute TryApplyLatest at a time.");
            }

            try
            {
                while (true)
                {
                    StageState observed = Volatile.Read(ref _stageState);
                    PendingProposal? pending = observed.Pending;
                    if (pending is null)
                    {
                        change = null!;
                        return false;
                    }

                    ConfigSnapshot<T> previous = Volatile.Read(ref _current);
                    long revision = checked(previous.Revision + 1);
                    if (!ReferenceEquals(
                            Interlocked.CompareExchange(
                                ref _stageState,
                                observed.DetachedState,
                                observed),
                            observed))
                    {
                        continue;
                    }

                    // Nothing after the detach invokes user code or allocates. The staged
                    // objects become immutable before the single atomic Current publication.
                    pending.Snapshot.SetRevisionBeforePublication(revision);
                    pending.Change.SetPreviousBeforePublication(previous);
                    Volatile.Write(ref _current, pending.Snapshot);
                    change = pending.Change;
                    return true;
                }
            }
            finally
            {
                Volatile.Write(ref _applyInProgress, 0);
            }
        }

        private long AllocateProposalSequence()
        {
            while (true)
            {
                long observed = Volatile.Read(ref _lastProposalSequence);
                long next = checked(observed + 1);
                if (Interlocked.CompareExchange(ref _lastProposalSequence, next, observed) == observed)
                {
                    return next;
                }
            }
        }

        private IReadOnlyList<ConfigValidationIssue> ValidateAndFreeze(T value)
        {
            IReadOnlyList<ConfigValidationIssue>? report = _validator(value);
            return FrozenValidationReport.Copy(report);
        }

        private sealed class PendingProposal
        {
            internal PendingProposal(T value, long sequence)
            {
                Snapshot = new ConfigSnapshot<T>(0, value);
                Change = new ConfigChange<T>(Snapshot, sequence);
            }

            internal ConfigSnapshot<T> Snapshot { get; }

            internal ConfigChange<T> Change { get; }
        }

        private sealed class StageState
        {
            private StageState(
                long highestStagedValidSequence,
                PendingProposal? pending,
                StageState? detachedState)
            {
                HighestStagedValidSequence = highestStagedValidSequence;
                Pending = pending;
                DetachedState = detachedState ?? this;
            }

            internal long HighestStagedValidSequence { get; }

            internal PendingProposal? Pending { get; }

            internal StageState DetachedState { get; }

            internal static StageState CreateWithoutPending(long highestStagedValidSequence)
            {
                return new StageState(highestStagedValidSequence, null, null);
            }

            internal static StageState CreateWithPending(
                long highestStagedValidSequence,
                PendingProposal pending)
            {
                StageState detached = CreateWithoutPending(highestStagedValidSequence);
                return new StageState(highestStagedValidSequence, pending, detached);
            }
        }
    }

    internal static class FrozenValidationReport
    {
        private static readonly IReadOnlyList<ConfigValidationIssue> Empty =
            new ReadOnlyCollection<ConfigValidationIssue>(Array.Empty<ConfigValidationIssue>());

        internal static IReadOnlyList<ConfigValidationIssue> Copy(
            IReadOnlyList<ConfigValidationIssue>? report)
        {
            if (report is null)
            {
                throw new InvalidOperationException("The configuration validator returned null.");
            }

            if (report.Count == 0)
            {
                return Empty;
            }

            var copy = new ConfigValidationIssue[report.Count];
            for (int index = 0; index < copy.Length; index++)
            {
                copy[index] = report[index]
                    ?? throw new InvalidOperationException(
                        "The configuration validator returned a null issue.");
            }

            return new ReadOnlyCollection<ConfigValidationIssue>(copy);
        }
    }
}
