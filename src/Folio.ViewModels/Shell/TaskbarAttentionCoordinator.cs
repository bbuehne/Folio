namespace Folio.ViewModels.Shell;

/// <summary>
/// Lets several prompts share one <see cref="ITaskbarAttention"/> (folio-ddc): the taskbar flashes while <b>any</b> owner waits and
/// stops only when none does, so answering the connection prompt does not stop the flash while a screenshot question still waits.
/// Each prompt gets its own <see cref="Owner"/> from <see cref="CreateOwner"/> and uses it exactly as it used the shared object:
/// <c>Flash()</c> takes the owner's hold (and flashes again, as a new request should), <c>Stop()</c> releases it, and the inner
/// <c>Stop()</c> runs only when the last hold is released. Disposing an owner releases its hold. Thread-safe; it never activates a
/// window (that stays the inner implementation's contract).
/// </summary>
public sealed class TaskbarAttentionCoordinator(ITaskbarAttention inner)
{
    private readonly ITaskbarAttention _inner = inner ?? throw new ArgumentNullException(nameof(inner));
    private readonly Lock _gate = new();
    private int _holds;

    /// <summary>A new requester; give each prompt its own.</summary>
    public Owner CreateOwner() => new(this);

    private void Flash(Owner owner)
    {
        lock (_gate)
        {
            if (!owner.Held)
            {
                owner.Held = true;
                _holds++;
            }

            _inner.Flash(); // a new request re-flashes even when another owner already holds
        }
    }

    private void Release(Owner owner)
    {
        lock (_gate)
        {
            if (!owner.Held)
            {
                return;
            }

            owner.Held = false;
            if (--_holds == 0)
            {
                _inner.Stop();
            }
        }
    }

    /// <summary>One requester's view of the shared attention.</summary>
    public sealed class Owner : ITaskbarAttention, IDisposable
    {
        private readonly TaskbarAttentionCoordinator _coordinator;

        internal Owner(TaskbarAttentionCoordinator coordinator) => _coordinator = coordinator;

        internal bool Held { get; set; } // guarded by the coordinator's lock

        /// <inheritdoc/>
        public void Flash() => _coordinator.Flash(this);

        /// <inheritdoc/>
        public void Stop() => _coordinator.Release(this);

        /// <summary>Releases this owner's hold, if any.</summary>
        public void Dispose() => _coordinator.Release(this);
    }
}
