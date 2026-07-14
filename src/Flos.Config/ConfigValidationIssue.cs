using System;

namespace Flos.Config
{
    /// <summary>
    /// Describes one immutable, project-defined configuration validation issue.
    /// </summary>
    public sealed class ConfigValidationIssue
    {
        /// <summary>
        /// Initializes a configuration validation issue.
        /// </summary>
        /// <param name="path">
        /// The project-defined location of the issue, or an empty string for the root.
        /// </param>
        /// <param name="code">The non-empty project-defined issue code.</param>
        /// <param name="message">The non-empty human-readable issue message.</param>
        /// <exception cref="ArgumentNullException">
        /// <paramref name="path"/>, <paramref name="code"/>, or <paramref name="message"/> is
        /// <see langword="null"/>.
        /// </exception>
        /// <exception cref="ArgumentException">
        /// <paramref name="code"/> or <paramref name="message"/> is empty.
        /// </exception>
        public ConfigValidationIssue(string path, string code, string message)
        {
            if (path is null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            if (code is null)
            {
                throw new ArgumentNullException(nameof(code));
            }

            if (message is null)
            {
                throw new ArgumentNullException(nameof(message));
            }

            if (code.Length == 0)
            {
                throw new ArgumentException("The validation issue code cannot be empty.", nameof(code));
            }

            if (message.Length == 0)
            {
                throw new ArgumentException("The validation issue message cannot be empty.", nameof(message));
            }

            Path = path;
            Code = code;
            Message = message;
        }

        /// <summary>
        /// Creates an issue associated with the configuration root.
        /// </summary>
        /// <param name="code">The non-empty project-defined issue code.</param>
        /// <param name="message">The non-empty human-readable issue message.</param>
        /// <returns>A root-level validation issue.</returns>
        public static ConfigValidationIssue Root(string code, string message)
        {
            return new ConfigValidationIssue(string.Empty, code, message);
        }

        /// <summary>
        /// Creates an issue associated with a project-defined configuration path.
        /// </summary>
        /// <param name="path">The project-defined location of the issue.</param>
        /// <param name="code">The non-empty project-defined issue code.</param>
        /// <param name="message">The non-empty human-readable issue message.</param>
        /// <returns>A validation issue at <paramref name="path"/>.</returns>
        public static ConfigValidationIssue At(string path, string code, string message)
        {
            return new ConfigValidationIssue(path, code, message);
        }

        /// <summary>
        /// Gets the project-defined location, with an empty string representing the root.
        /// </summary>
        public string Path { get; }

        /// <summary>
        /// Gets the project-defined stable issue code.
        /// </summary>
        public string Code { get; }

        /// <summary>
        /// Gets the human-readable issue message.
        /// </summary>
        public string Message { get; }
    }
}
