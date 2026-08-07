using System;
using System.Threading;

namespace Flos.Config
{
    /// <summary>
    /// Represents one source-ordered, single-use configuration proposal.
    /// </summary>
    /// <typeparam name="T">The deeply immutable project configuration root type.</typeparam>
    /// <remarks>
    /// Create a proposal when the source event arrives, before asynchronously decoding or
    /// loading its candidate. Complete it exactly once by calling <see cref="Stage"/> or
    /// <see cref="Discard"/>.
    /// </remarks>
    public sealed class ConfigProposal<T>
        where T : class
    {
        private ConfigSlot<T>? _slot;

        internal ConfigProposal(ConfigSlot<T> slot, long proposalSequence)
        {
            _slot = slot;
            ProposalSequence = proposalSequence;
        }

        /// <summary>Gets the monotonically assigned source proposal sequence.</summary>
        public long ProposalSequence { get; }

        /// <summary>
        /// Validates the candidate and atomically attempts to make it the latest pending value.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="candidate"/> is null.</exception>
        /// <exception cref="InvalidOperationException">
        /// This proposal was already completed, or the validator returns an invalid report.
        /// </exception>
        /// <remarks>
        /// A non-null Stage attempt completes this proposal even when validation rejects the
        /// candidate or the validator throws. A null argument is rejected before completion.
        /// </remarks>
        public ConfigStageResult Stage(T candidate)
        {
            if (candidate is null)
            {
                throw new ArgumentNullException(nameof(candidate));
            }

            ConfigSlot<T> slot = Consume();
            return slot.StageProposal(ProposalSequence, candidate);
        }

        /// <summary>Completes this proposal without staging a candidate.</summary>
        /// <exception cref="InvalidOperationException">This proposal was already completed.</exception>
        public void Discard() => _ = Consume();

        private ConfigSlot<T> Consume() =>
            Interlocked.Exchange(ref _slot, null) ??
            throw new InvalidOperationException(
                "A configuration proposal can be completed only once.");
    }
}
