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
| `Isolation.cs` | Whether Simulacra.Isolation is referenced (the `Simulacra.Isolation.SimulacrumHooks` type), whether proxies are isolated (`SimulacraIsolatedProxies`, as assembly metadata), and the package diagnostics name (`Simulacra.Isolation.Package` metadata, which Doppelganger's build targets write) |
| `AssemblyMetadata.cs` | Reading `[AssemblyMetadata]` settings that build targets write into the compilation |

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

Resolved 2026-12-08, a variant of the earlier recommendation: Simulacra's SIMULACRA003 message for a sealed class
without isolation says "reference Simulacra.Isolation and set the MSBuild property SimulacraIsolatedProxies to true" by
default, and "reference <package>" when the compilation's assembly carries
`[AssemblyMetadata("Simulacra.Isolation.Package", "<package>")]`. Doppelganger's `buildTransitive/Doppelganger.targets`
writes it as an `AssemblyAttribute` item, so Doppelganger users keep "reference Doppelganger.Isolation to mock sealed
classes" (`ClassMockTests.Generate_SealedClassWithoutIsolation_PointsToThePackage`). Assembly metadata rather than a
`CompilerVisibleProperty` keeps every rule a function of the `Compilation`, as the isolated-proxies opt-in is too.
SIMULACRA006's example of naming a constructor works the same way (resolved 2026-12-13): `Simulacrum.Create<T>(constructor,
...)` by default, and the compilation's `[AssemblyMetadata("Simulacra.ConstructorExample", "<example>")]`, with `{0}` for
the class, when present. Doppelganger's build targets write `new Mock<{0}>(x => x.New(...))`, so its users keep their own
API in the message. Simulacra's diagnostics no longer name Doppelganger anywhere.

## Doppelganger-only code

Doppelganger's generator and analyzer share no source today. (`src/Doppelganger.Shared` held the
`[assembly: StaticMock]` reading until that attribute was removed on 2026-11-27.) Keep `src/Shared` free of
Doppelganger code, so the move is a plain cut.

## Steps when splitting

1. Create the Simulacra repo with the projects above, its tests, and the platform matrix and pack check from
   `build.yml`; add the `Simulacra.SourceGeneration.Sources` package.
2. Release Simulacra.
3. In Doppelganger: replace the project references with package references (`Simulacra`, `Simulacra.Isolation`,
   `Simulacra.SourceGeneration.Sources`), with one shared version; drop the profiler build, the platform matrix's
   NativeAOT steps and the profiler check; point the test projects that reference `Simulacra.Generators` as an analyzer
   at the package instead.
4. Move `tests/Simulacra.Isolation.Tests` to the Simulacra repo, with copies of the few classes it uses from
   `Doppelganger.Isolation.Target` (`Calculator`, `InvoiceService`, `Mailer`, `ExchangeRates`).

## Done in preparation

- Simulacra.Isolation's own tests are in `Simulacra.Isolation.Tests` (2026-12-08), which its `InternalsVisibleTo`
  names; no Simulacra project names a Doppelganger assembly any more.
- Isolated proxies are an MSBuild opt-in (`SimulacraIsolatedProxies`, set by Doppelganger.Isolation's build targets)
  instead of following from Simulacra.Isolation being referenced, and the package SIMULACRA003 names comes from
  Doppelganger's build targets (`Simulacra.Isolation.Package` assembly metadata) (2026-12-08).
- SIMULACRA006's constructor example is Simulacra's own by default; Doppelganger's build targets pass theirs as
  `Simulacra.ConstructorExample` assembly metadata (2026-12-13).

- `Simulacra.Isolation` is its own package, and Doppelganger.Isolation builds on its public API only.
- The Doppelganger-only files moved out of `src/Shared` (to `src/Doppelganger.Shared`, since removed with the
  `[assembly: StaticMock]` attribute).
