# Moving Simulacra to its own repository

**Decision (2026-11-08): Simulacra and Doppelganger stay in one repository and are versioned together.** The two
generators share Simulacra's rules at compile time (see "The shared generator code" below), so every Doppelganger
version needs exactly the matching Simulacra version anyway; separate repositories would add a release step and a source
package without loosening that coupling. These notes are kept in case that changes. Nothing here is done beyond the
preparation listed at the end.

## What moves

| Project | Package | Goes to |
|---|---|---|
| `Simulacra` | `Simulacra` | Simulacra repo |
| `Simulacra.Generators` | inside `Simulacra` (analyzer) | Simulacra repo |
| `Simulacra.Isolation` | `Simulacra.Isolation` | Simulacra repo |
| `Simulacra.Isolation.Profiler` | inside `Simulacra.Isolation` (`runtimes/<rid>/native`) | Simulacra repo |
| `src/Shared` | none yet, see below | Simulacra repo |
| `Simulacra.Tests`, `Simulacra.Generators.Tests` | | Simulacra repo |

Doppelganger then references `Simulacra` and `Simulacra.Isolation` as packages instead of projects. The platform matrix
that builds the NativeAOT profiler per OS, and the "every profiler is packed" check in `.github/workflows/build.yml`,
move with `Simulacra.Isolation`. Doppelganger's own build no longer needs NativeAOT prerequisites.

`Simulacra.Isolation` is already its own package that `Doppelganger.Isolation` depends on (with `PrivateAssets="none"`,
so its startup-hook build targets flow on), and `Doppelganger.Isolation` uses only its public API
(`Interception.Intercept`, `Interception.Failure`). That part needs no further change.

## The shared generator code (`src/Shared`)

### Why it exists

`src/Shared` is not part of any runtime library or package. Its files are compiled into the two source generators,
`Simulacra.Generators` and `Doppelganger.Generators` (each csproj links them with `<Compile Include="..\Shared\*.cs" />`),
and run inside the C# compiler while it builds the test project. No test process ever loads them.

The Simulacra generator decides which members a simulacrum overrides or hooks, which constructors it gets, and which
types it can proxy at all. The Doppelganger generator must make exactly the same decisions, or it generates setup
members for members the simulacrum never intercepts (or misses ones it does). So both generators compile the same
rules. They are Simulacra's rules; Doppelganger only reads them:

| File | What both generators must agree on |
|---|---|
| `ClassMembers.cs` | Which members of a class a proxy handles, and how: overridden, hooked by the isolation profiler, or left alone |
| `Constructors.cs` | Which constructors a simulacrum can call (Simulacra gives it one per constructor, Doppelganger a `New` member for each) |
| `Signatures.cs` | Which signatures can pass through the pipeline boxed (no ref returns, ref structs or pointers) |
| `Parameters.cs` | How parameter defaults and nullability are written in generated signatures |
| `Proxyability.cs`, `ProxyCheck.cs` | Which types can be proxied at all (interfaces, a delegate, a class that can be derived from, or sealed with isolation) |
| `Isolation.cs` | Whether isolation is referenced, from the `Simulacra.Isolation.SimulacrumHooks` type |

If the two generators disagreed on any of these, Doppelganger would generate setups for members that Simulacra never
overrides, or miss ones it does. Generators can't easily share a DLL (see below), so both compile the same files in.

### Why not use them from a Simulacra assembly (such as Simulacra.Isolation)

In short: the code that needs these rules is the generators, at compile time, not the runtime libraries. A runtime
assembly like `Simulacra.Isolation` can't serve them, and two generators can't safely share a DLL either, so each
compiles in its own copy of the source. A source package is how that source travels once it lives in another repo.

In detail: these types are not runtime code. They run inside the C# compiler, against Roslyn symbols (`INamedTypeSymbol`,
`Compilation`), as part of a generator. That rules out the obvious options:

- **From `Simulacra` or `Simulacra.Isolation`:** those are net10.0 runtime libraries loaded into the test process. A
  generator targets netstandard2.0 and runs in the compiler (which in Visual Studio can be .NET Framework), can't
  reference net10.0 assemblies, and never sees the test project's references as loadable code. Moving the rules there
  would also make the runtime packages depend on Roslyn.
- **From `Simulacra.Generators.dll`:** a generator can only load assemblies shipped in its own package's analyzer folder.
  Doppelganger would have to ship a copy of `Simulacra.Generators.dll` next to its generator, and the compiler would then
  find and run the Simulacra generator twice. And where the compiler runs on .NET Framework (Visual Studio), analyzer
  assemblies share one AppDomain, so when a project has a different Simulacra version than the one Doppelganger
  shipped, the first copy loaded wins and the other generator runs against rules it wasn't built with.
- **A separate `Simulacra.SourceGeneration.dll` in both packages:** the same identity problem without the double
  generator, plus a third assembly to version.

Compiling the source into each generator avoids all of that: each generator carries its own private copy, and the
compiler has nothing to share or resolve. That is why it's linked source today.

### After the split: a source-only package

The Simulacra repo publishes the files as a source-only package, for example `Simulacra.SourceGeneration.Sources`:

- The `.cs` files under `contentFiles/cs/netstandard2.0/` (with `buildAction="Compile"`), all types `internal`.
- `<DevelopmentDependency>true</DevelopmentDependency>`, `<IncludeBuildOutput>false</IncludeBuildOutput>`, no
  assembly.
- Versioned and released together with `Simulacra`.

`Doppelganger.Generators` references it with `PrivateAssets="all"`, at exactly the same version as the `Simulacra` package
`Doppelganger` depends on (one property in `Directory.Packages.props` for both). Doppelganger then always compiles the
rules of the Simulacra version it ships with.

Alternatives considered: a git submodule or subtree of the Simulacra repo keeps today's linked files but couples the
two repositories' histories and builds; copying the files by hand drifts.

### The package name in SIMULACRA003

One Doppelganger name is left in Simulacra's rules: `Isolation.PackageName = "Doppelganger.Isolation"`, which
`Proxyability` puts in the SIMULACRA003 message for a sealed class without isolation ("reference
Doppelganger.Isolation to mock sealed classes"). Doppelganger users rely on that message (Doppelganger reports no
diagnostic of its own for an unmockable type; see `UnmockableTypeTests`), and
`ClassMockTests.Without_isolation_a_sealed_class_points_to_the_package` checks it.

When Simulacra moves, it can't name Doppelganger. Options:

1. **(Recommended)** Simulacra's message names `Simulacra.Isolation` by default, and reads an override from an MSBuild
   property, e.g. `<SimulacraIsolationPackageHint>Doppelganger.Isolation</SimulacraIsolationPackageHint>`, made visible
   to the generator with `<CompilerVisibleProperty>` and read through `AnalyzerConfigOptionsProvider`. Doppelganger's
   `buildTransitive/Doppelganger.targets` sets it, so Doppelganger users keep today's message.
2. Simulacra says `Simulacra.Isolation`, and the Doppelganger analyzer reports its own error for a sealed `Mock<T>`
   (the design doc's "Discoverability" plan), suppressing or duplicating SIMULACRA003.
3. A neutral message ("reference the isolation package"), which is less helpful.

## Doppelganger-only code

Doppelganger's generator and analyzer share no source today. (`src/Doppelganger.Shared` held the
`[assembly: StaticMock]` reading until that attribute was removed on 2026-11-27.) Keep `src/Shared` free of
Doppelganger code, so the move is a plain cut.

## Steps when splitting

1. Create the Simulacra repo with the projects above, its tests, and the platform matrix and pack check from
   `build.yml`; add the `Simulacra.SourceGeneration.Sources` package.
2. Resolve the SIMULACRA003 package name (option 1 above), in both repos.
3. Release Simulacra.
4. In Doppelganger: replace the project references with package references (`Simulacra`, `Simulacra.Isolation`,
   `Simulacra.SourceGeneration.Sources`), with one shared version; drop the profiler build, the platform matrix's
   NativeAOT steps and the profiler check; point the test projects that reference `Simulacra.Generators` as an analyzer
   at the package instead.
5. `InternalsVisibleTo` entries in Simulacra projects that name Doppelganger assemblies go away (today:
   `Simulacra.Isolation` grants `Doppelganger.Isolation.Tests`, for the spike's constructor replacement, whose tests
   would move to the Simulacra repo).

## Done in preparation

- `Simulacra.Isolation` is its own package, and Doppelganger.Isolation builds on its public API only.
- The Doppelganger-only files moved out of `src/Shared` (to `src/Doppelganger.Shared`, since removed with the
  `[assembly: StaticMock]` attribute).
