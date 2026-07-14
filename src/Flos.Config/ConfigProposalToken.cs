namespace Flos.Config
{
    /// <summary>
    /// Identifies the source ordering of one configuration proposal.
    /// </summary>
    /// <typeparam name="T">The deeply immutable project configuration root type.</typeparam>
    /// <remarks>
    /// Create a token when the source event arrives, before asynchronously decoding or
    /// loading its candidate. A token may only be staged through the slot that created it.
    /// </remarks>
    public readonly struct ConfigProposalToken<T>
        where T : class
    {
        internal ConfigProposalToken(ConfigSlot<T> slot, long proposalSequence)
        {
            Slot = slot;
            ProposalSequence = proposalSequence;
        }

        /// <summary>
        /// Gets the monotonically assigned source proposal sequence.
        /// </summary>
        public long ProposalSequence { get; }

        internal ConfigSlot<T>? Slot { get; }
    }
}
