using Xunit;

// UI tests drive real windows, the mouse and the keyboard; running them in parallel would make them fight over
// focus. One at a time (xUnit v3 4.x: ParallelizationAttribute replaces CollectionBehavior.DisableTestParallelization).
[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]
