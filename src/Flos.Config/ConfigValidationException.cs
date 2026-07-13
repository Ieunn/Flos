using System;
using System.Collections.Generic;

namespace Flos.Config
{
    /// <summary>
    /// Reports that a non-null initial configuration value failed validation.
    /// </summary>
    /// <remarks>
    /// Stage rejection is represented by <see cref="ConfigStageResult"/> and does not throw
    /// this exception.
    /// </remarks>
    public sealed class ConfigValidationException : ArgumentException
    {
        internal ConfigValidationException(IReadOnlyList<ConfigValidationIssue> issues)
            : base("The initial configuration value failed validation.", "initialValue")
        {
            Issues = issues;
        }

        /// <summary>
        /// Gets the non-empty frozen validation report for the initial value.
        /// </summary>
        public IReadOnlyList<ConfigValidationIssue> Issues { get; }
    }
}
