using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace Flos
{

/// <summary>Starts one Module with its bounded ownership context and linked startup token.</summary>
/// <param name="context">The context that transfers start-created resource ownership.</param>
/// <param name="startupCancellation">The caller/internal-stop linked startup token.</param>
public delegate ValueTask ModuleStartHook(
    ModuleStartContext context,
    CancellationToken startupCancellation);

/// <summary>Stops one successfully started Module before its resources are released.</summary>
public delegate ValueTask ModuleStopHook();

/// <summary>Names the lifecycle states observed by Runtime diagnostics.</summary>
public enum RuntimeState : byte
{
    /// <summary>The Runtime is built but has not started.</summary>
    Ready = 0,

    /// <summary>Module startup is in progress.</summary>
    Starting = 1,

    /// <summary>Startup committed successfully.</summary>
    Running = 2,

    /// <summary>A Runtime fault committed before shutdown.</summary>
    Faulted = 3,

    /// <summary>Shutdown cleanup is in progress.</summary>
    Stopping = 4,

    /// <summary>Shutdown or startup rollback completed.</summary>
    Stopped = 5,

    /// <summary>Ensure-stop completed with a Disposed terminal target.</summary>
    Disposed = 6
}

/// <summary>
/// Transfers ownership of resources created by one Module Start hook.
/// </summary>
/// <remarks>
/// The Context belongs to the structured execution of its Start hook. Ownership calls admitted
/// before the hook's terminal seal transfer immediately. Retained or concurrently racing use has
/// no supported lifetime; retain <see cref="Operations"/> for work started after startup.
/// </remarks>
public sealed class ModuleStartContext
{
    private readonly GameRuntime _runtime;
    private readonly CompiledModule _module;
    private readonly ModuleOperations _operations;
    private Task? _hookCompletion;
    private bool _isSealed;

    internal ModuleStartContext(GameRuntime runtime, CompiledModule module)
    {
        _runtime = runtime;
        _module = module;
        _operations = module.Operations!;
    }

    /// <summary>
    /// Gets this Module's stable Runtime-owned asynchronous operation set.
    /// </summary>
    /// <remarks>
    /// The operation set may be retained after this ownership Context becomes terminal.
    /// </remarks>
    public ModuleOperations Operations => _operations;

    /// <summary>Transfers a created reference for synchronous LIFO release.</summary>
    /// <typeparam name="T">A reference type with an explicit synchronous disposal path.</typeparam>
    /// <param name="created">The resource whose ownership transfers before this method returns.</param>
    /// <returns>The same reference.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="created"/> is null.</exception>
    /// <exception cref="InvalidOperationException">
    /// The Context is terminal, or this Runtime already owns the same reference.
    /// </exception>
    public T Own<T>(T created) where T : class, IDisposable
    {
        if (created is null)
        {
            throw new ArgumentNullException(nameof(created));
        }

        _runtime.RegisterStartOwned(this, _module, created, isAsync: false);
        return created;
    }

    /// <summary>Transfers a created reference for asynchronous LIFO release.</summary>
    /// <typeparam name="T">A reference type with an explicit asynchronous disposal path.</typeparam>
    /// <param name="created">The resource whose ownership transfers before this method returns.</param>
    /// <returns>The same reference.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="created"/> is null.</exception>
    /// <exception cref="InvalidOperationException">
    /// The Context is terminal, or this Runtime already owns the same reference.
    /// </exception>
    public T OwnAsync<T>(T created) where T : class, IAsyncDisposable
    {
        if (created is null)
        {
            throw new ArgumentNullException(nameof(created));
        }

        _runtime.RegisterStartOwned(this, _module, created, isAsync: true);
        return created;
    }

    internal bool IsSealedOrHookTerminal()
    {
        if (_isSealed)
        {
            return true;
        }

        if (_hookCompletion?.IsCompleted == true)
        {
            _isSealed = true;
            return true;
        }

        return false;
    }

    internal void TrackHookCompletion(Task completion)
    {
        _hookCompletion = completion;
        if (completion.IsCompleted)
        {
            _isSealed = true;
        }
    }

    internal void Seal()
    {
        _isSealed = true;
    }
}

/// <summary>Reports a startup primary failure together with complete rollback failures.</summary>
public sealed class LifecycleStartException : Exception
{
    internal LifecycleStartException(
        Exception primaryException,
        IReadOnlyList<Exception> rollbackExceptions)
        : base("Runtime startup failed and completed rollback.", primaryException)
    {
        PrimaryException = primaryException ??
            throw new ArgumentNullException(nameof(primaryException));
        RollbackExceptions = FrozenList.Copy(rollbackExceptions);
    }

    /// <summary>Gets the original startup failure, also exposed as InnerException.</summary>
    public Exception PrimaryException { get; }

    /// <summary>Gets rollback failures in deterministic cleanup-attempt order.</summary>
    public IReadOnlyList<Exception> RollbackExceptions { get; }
}

internal sealed class CompiledModule
{
    internal CompiledModule(
        ModuleStartHook? startHook,
        ModuleStopHook? stopHook,
        OwnedResource[] resources)
    {
        StartHook = startHook;
        StopHook = stopHook;
        Resources = new List<OwnedResource>(resources);
    }

    internal ModuleStartHook? StartHook { get; private set; }

    internal ModuleStopHook? StopHook { get; private set; }

    internal List<OwnedResource> Resources { get; }

    internal ModuleOperations? Operations { get; set; }

    internal bool IsStarted { get; set; }

    internal void ReleaseTerminalReferencesUnderLock()
    {
        StartHook = null;
        StopHook = null;
        Resources.Clear();
        Operations?.ReleaseTerminalReferencesUnderLock();
        Operations = null;
    }
}

internal sealed class OwnedResource
{
    internal OwnedResource(object value, bool isAsync, bool isPrebuilt)
    {
        Value = value;
        IsAsync = isAsync;
        IsPrebuilt = isPrebuilt;
    }

    internal object? Value { get; set; }

    internal bool IsAsync { get; }

    internal bool IsPrebuilt { get; }

    internal bool IsReleased { get; set; }
}

internal sealed class ReferenceIdentityComparer : IEqualityComparer<object>
{
    internal static readonly ReferenceIdentityComparer Instance =
        new ReferenceIdentityComparer();

    private ReferenceIdentityComparer()
    {
    }

    public new bool Equals(object? x, object? y) => ReferenceEquals(x, y);

    public int GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
}

}
