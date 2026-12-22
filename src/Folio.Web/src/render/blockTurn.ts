/**
 * How a page block renderer that draws one block at a time tells its waiting time from its working time (folio-927.8,
 * ADR 0864). `AsyncBlockHost` limits a block's own work; time spent behind other blocks does not count as work.
 */

/** A block's clock, given to `PageBlockRenderer.mount`. A renderer without a queue ignores it: its work starts at mount. */
export interface BlockClock {
  /** The block waits for others: its work limit stands still. */
  queued(): void;
  /** The block's own work starts now. Only the first call counts. */
  started(): void;
}

/** What a queue needs to know of a job: when to drop it, and whom to tell that it waits or starts. */
export interface QueueTurn extends BlockClock {
  /** Aborted when nobody wants the result any more. */
  readonly signal: AbortSignal;
}

/**
 * One job drawn for several blocks (the same diagram twice on a page, a block rebuilt while its first copy waits). It is
 * wanted as long as one of them is.
 */
export class SharedTurn implements QueueTurn {
  readonly #controller = new AbortController();
  readonly #clocks = new Map<AbortSignal, BlockClock>();
  #state: 'new' | 'waiting' | 'started' = 'new';
  #kept = false;

  get signal(): AbortSignal {
    return this.#controller.signal;
  }

  /** Adds a block; `signal` is aborted when the block no longer wants the result. */
  join(signal: AbortSignal, clock: BlockClock): void {
    this.#clocks.set(signal, clock);
    if (this.#state === 'waiting') clock.queued();
    signal.addEventListener(
      'abort',
      () => {
        this.#clocks.delete(signal);
        if (!this.#kept && this.#clocks.size === 0) this.#controller.abort();
      },
      { once: true },
    );
  }

  /** The result is wanted whatever becomes of the blocks. */
  keep(): void {
    this.#kept = true;
  }

  queued(): void {
    if (this.#state !== 'new') return;
    this.#state = 'waiting';
    for (const clock of this.#clocks.values()) clock.queued();
  }

  started(): void {
    if (this.#state === 'started') return;
    this.#state = 'started';
    for (const clock of this.#clocks.values()) clock.started();
  }
}
