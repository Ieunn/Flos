namespace Flos.Config
{
    /// <summary>
    /// Describes one successful pending-to-current configuration publication.
    /// </summary>
    /// <typeparam name="T">The deeply immutable project configuration root type.</typeparam>
    public sealed class ConfigChange<T>
        where T : class
    {
        private ConfigSnapshot<T>? _previous;

        internal ConfigChange(ConfigSnapshot<T> current, long proposalSequence)
        {
            Current = current;
            ProposalSequence = proposalSequence;
        }

        /// <summary>
        /// Gets the snapshot that was current immediately before this publication.
        /// </summary>
        public ConfigSnapshot<T> Previous => _previous!;

        /// <summary>
        /// Gets the snapshot published by this change.
        /// </summary>
        public ConfigSnapshot<T> Current { get; }

        /// <summary>
        /// Gets the proposal sequence associated with the published value.
        /// </summary>
        public long ProposalSequence { get; }

        internal void SetPreviousBeforePublication(ConfigSnapshot<T> previous)
        {
            _previous = previous;
        }
    }
}
