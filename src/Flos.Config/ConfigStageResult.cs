using System.Collections.Generic;

namespace Flos.Config
{
    /// <summary>
    /// Describes the validation and latest-valid-wins outcome of one staged proposal.
    /// </summary>
    public sealed class ConfigStageResult
    {
        internal ConfigStageResult(
            ConfigStageStatus status,
            long proposalSequence,
            IReadOnlyList<ConfigValidationIssue> issues)
        {
            Status = status;
            ProposalSequence = proposalSequence;
            Issues = issues;
        }

        /// <summary>
        /// Gets the proposal outcome.
        /// </summary>
        public ConfigStageStatus Status { get; }

        /// <summary>
        /// Gets the monotonically assigned sequence allocated before proposal validation.
        /// </summary>
        public long ProposalSequence { get; }

        /// <summary>
        /// Gets the frozen validation report. Only rejected results contain issues.
        /// </summary>
        public IReadOnlyList<ConfigValidationIssue> Issues { get; }
    }
}
