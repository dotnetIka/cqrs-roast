# User Creation Benchmark

This project benchmarks two ways to execute the same simple "Create User" operation:

- Direct call: `Controller -> Service -> Repository`
- MediatR call: `Controller -> MediatR -> Handler -> Service -> Repository`

The goal is not to argue against CQRS or MediatR. The goal is to measure the overhead they add in a very small, controlled scenario.

## What the benchmark does

For each operation, the code:

1. Creates a new `User`
2. Stores it in an in-memory repository
3. Returns the created entity

There is:

- No database
- No HTTP
- No logging
- No file I/O

## Shared rules for fairness

Both benchmark paths use:

- The same `UserRepository`
- The same `UserService`
- The same pre-generated input names
- The same benchmark loop size
- The same async method shape

The repository is cleared between iterations so each benchmark starts from the same state.

## Project structure

The project intentionally keeps everything in one small file:

- `Program.cs`

Key types inside it:

- `User`
- `IUserRepository`
- `UserRepository`
- `UserService`
- `DirectUserController`
- `CreateUserCommand`
- `CreateUserHandler`
- `CqrsUserController`
- `UserCreationBenchmark`

## How to run

```bash
dotnet run -c Release
```

## Runtime note

The project is configured to target:

- `net10.0` when a .NET 10 SDK is installed
- `net9.0` as a local fallback when .NET 10 is not available

This machine ran the benchmark on `.NET 9.0.0` because `.NET 10` SDK was not installed locally.

## Current results

Results from the latest local run on April 9, 2026:

Environment:

- Apple M2
- .NET SDK `9.0.100-preview.1.24101.2`
- Runtime `.NET 9.0.0`
- BenchmarkDotNet `0.14.0`
- Job: standard BenchmarkDotNet job
- Inner loop: `100,000` operations per benchmark method
- Reused name pool: `1,024` names
- Repository storage is pre-sized to reduce resize noise
- Both paths are fully async to keep the comparison fair

Summary:

| Method | Mean | StdDev | Allocated | Relative cost |
|---|---:|---:|---:|---:|
| DirectServiceCall | 56.38 ns | 1.92 ns | 104 B | 1.00x |
| MediatRCall | 159.04 ns | 4.93 ns | 320 B | 2.82x |

## Interpretation

- The direct service call is much cheaper in this tiny scenario.
- The MediatR path adds measurable dispatch overhead.
- The MediatR path also allocates more managed memory.

In this run, MediatR was approximately:

- `2.8x` slower
- `3.08x` higher in allocations

## Important caveat

This version is more stable and fairer than the previous versions because it now does much more work per benchmark method and avoids some extra noise:

- `100,000` operations per benchmark method
- Reused name pool instead of building huge input arrays
- Pre-sized repository storage to avoid list growth during measurement
- Both paths now use asynchronous calls, so the benchmark is no longer comparing a synchronous direct call against an asynchronous MediatR pipeline

BenchmarkDotNet still warns that the iteration time is smaller than ideal, especially for the direct call path, so these results are improved but still not "maximum rigor" microbenchmark numbers.

If you want even stronger measurements later, increase:

- `OperationsPerInvoke`
- Or the BenchmarkDotNet job duration / iteration counts

## BenchmarkDotNet artifacts

BenchmarkDotNet also writes reports here after a run:

- `BenchmarkDotNet.Artifacts/results/UserCreationBenchmark-report.html`
- `BenchmarkDotNet.Artifacts/results/UserCreationBenchmark-report-github.md`
- `BenchmarkDotNet.Artifacts/results/UserCreationBenchmark-report.csv`
