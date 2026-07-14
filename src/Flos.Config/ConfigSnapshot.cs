namespace Flos.Config
{
    /// <summary>
    /// Represents one atomically published configuration root and its revision.
    /// </summary>
    /// <typeparam name="T">The deeply immutable project configuration root type.</typeparam>
    public sealed class ConfigSnapshot<T>
        where T : class
    {
        private long _revision;

        internal ConfigSnapshot(long revision, T value)
        {
            _revision = revision;
            Value = value;
        }

        /// <summary>
        /// Gets the monotonically increasing applied revision, starting at zero.
        /// </summary>
        public long Revision => _revision;

        /// <summary>
        /// Gets the project-owned configuration root. Flos does not clone its object graph.
        /// </summary>
        public T Value { get; }

        internal void SetRevisionBeforePublication(long revision)
        {
            _revision = revision;
        }
    }
}
