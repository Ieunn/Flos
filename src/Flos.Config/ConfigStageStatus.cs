namespace Flos.Config
{
    /// <summary>
    /// Describes how a validated configuration proposal affected the pending state.
    /// </summary>
    public enum ConfigStageStatus : byte
    {
        /// <summary>
        /// The proposal failed validation and did not change pending state.
        /// </summary>
        Rejected = 0,

        /// <summary>
        /// The valid proposal became the latest pending proposal.
        /// </summary>
        Staged = 1,

        /// <summary>
        /// The proposal was valid, but a higher valid proposal sequence was already staged.
        /// </summary>
        Superseded = 2,
    }
}
