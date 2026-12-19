# Class mocking and non-virtual members (design notes)

Status (updated 2026-12-19): **mostly built.** Plain class mocking (section 1) and the profiler route for
non-overridable members, sealed classes, statics and extension methods (section 3) are in the code; see "Still open"
at the end for what isn't. The `[Mockable]` interceptor design in section 2 was not built: the profiler replaced it.
Started 2026-11-03 as discussion notes; the decisions below are kept as the record of why.
Naming and syntax follow the current code: `new Mock<T>()`, `.Instance`, Simulacra / simulacrum,
`[SimulacrumGenerator]`, `IMockedMembers<T>`, `using static Doppelganger.Arguments;`.

Interfaces, delegates and classes can be mocked. A class is subclassed (section 1); with Doppelganger.Isolation its
non-virtual members and sealed classes can be set up too (section 3). Records are still SIMULACRA003, and so are sealed
classes without Isolation.

---

## 1. Plain class mocking (virtual members, by subclassing)

**Built (2026-11-04)** as described below, with loose defaults and no `CallBase`, `New` as the name, and the pipeline
handed over through a thread-static so base-constructor virtual calls go through the mock. See the README's
"Creating" rules.

The simulacrum derives from the class and overrides what it can.

- Setup members on `IMockedMembers<T>` are generated **only for overridable members** (virtual, abstract, non-sealed
  `override`). Setting up a non-virtual member is a compile error (Moq only fails at runtime).
- Non-virtual members run real code on `Instance`, including when called from virtual members, and `Verify` can't see
  them.
- The class's constructor runs, so the mock needs constructor arguments (below).
- Open: loose behavior for members without a setup: return defaults, or call the base implementation (Moq's `CallBase`).
- Sealed classes: diagnostic, like SIMULACRA003 today. `internal virtual` needs `InternalsVisibleTo`. `protected`
  members stay out (earlier decision).
- Virtual calls from the base constructor run before the simulacrum has its pipeline (a derived field initializer
  can't see constructor parameters): hand it over through a thread-static, or accept loose defaults there.

### Constructor arguments, compile-time type safe

Reuse the `Setup` trick: a lambda over generated extension members.

```csharp
var repo = new Mock<Repository>(c => c.New(conn, logger));
Mock<Repository> _repo = new(c => c.New(conn, logger), MockBehavior.Strict);
```

- One more `Mock<T>` constructor, also `[SimulacrumGenerator]`:
  `Mock(Func<IMockConstructors<T>, IConstructorCall<T>> constructor, MockBehavior behavior = MockBehavior.Loose)`.
- For each accessible constructor of `Repository` the Doppelganger generator emits a `New(...)` extension on
  `IMockConstructors<Repository>` with exactly that constructor's parameters. The compiler does overload resolution,
  inference, IntelliSense and type errors. Works for abstract classes, since nothing writes `new Repository(...)`.
- `New` returns a token (constructor index + arguments). `Simulacrum.Create<T>` gets an overload taking it; the
  simulacrum has one constructor per base constructor, passing the arguments to `: base(...)`.
- `new Mock<Repository>()` stays valid with an accessible parameterless constructor, otherwise a diagnostic.
- `New` is a placeholder name (`Constructor` also reads fine).

Rejected alternatives: `new Mock<T>(params object?[] args)` checked by the generator (no IntelliSense),
`Mock.Of(() => new Repository(...))` (doesn't work for abstract classes).

---

## 2. Non-virtual members

### Options considered

| Approach | Verdict |
|---|---|
| Interceptors in the **test** project | Doesn't work: interceptors only rewrite call sites in their own compilation, and the code under test is in another assembly. |
| Interceptors in production, opted in per type (`[Mockable]`) | **Current favourite**, see below. |
| Build-time IL rewriting (Cecil) of the test output copies | Possible, but PDB / incremental build / ReadyToRun / trimming headaches; a different kind of project. |
| Harmony / MonoMod runtime detours | Reaches everything (properties, constructors, BCL), but breaks "nothing at runtime"; JIT inlining and ReadyToRun can bypass patches; must follow every runtime and architecture (Pose died this way); process-wide patches. Would be a separate opt-in package if ever. |
| Microsoft Fakes shims | Needs Visual Studio Enterprise for every user and CI agent (also `Microsoft.Testing.Extensions.Fakes`, Enterprise 17.11+); believed Windows-only; closed source. |
| Profiler API (JustMock Elevated, Typemock, Fakes) | Best engineered of the runtime options, but native per-platform builds and a one-profiler-per-process conflict with coverage tools. See section 3. |
| Generated interface + adapter for the class | Niklas doesn't want generated interfaces. |

### What interceptors can and can't reach

- **Can:** ordinary method calls: instance methods on sealed / non-virtual types, static methods, extension and
  generic methods. Where the member is defined doesn't matter (BCL is fine); the **call site** must be in source the
  generator compiles.
- **Can't (per the Roslyn spec, not tested):** properties (`DateTime.Now`), constructors, operators, events,
  indexers, fields, method groups converted to delegates, expression trees, reflection / `dynamic`.
- **Can't by construction:** calls inside other assemblies, and calls in other generators' output.
- `DateTime.Now`: use `TimeProvider` (not mockable today either: abstract class, not an interface).

### The `[Mockable]` design

```csharp
// production, owning assembly (references a lightweight package, e.g. Doppelganger.Hooks)
[Mockable]
public class Repository
{
    public Customer Load(int id) { ... }   // non-virtual
}

// generated into every project that calls it (shape)
[InterceptsLocation(1, "...")]
public static Customer Load(this Repository @this, int id)
    => @this is ISimulacrum s ? /* run s's pipeline */ : @this.Load(id);

// test
var repo = new Mock<Repository>(c => c.New(conn));
repo.Setup(b => b.Load(1).Returns(customer));
```

- Interceptors are needed in the owning assembly **and every consumer**, since the code under test is usually in
  another project. Package analyzers flow to consumers transitively.
- No instance registry: the mock's `Instance` is already a simulacrum deriving from the class, so the check is
  `@this is ISimulacrum`. Real objects pay one type check. Sealed types would need a `ConditionalWeakTable` and an
  uninitialized instance (`RuntimeHelpers.GetUninitializedObject`), which is fragile because properties can't be
  intercepted.
- Test side: the Doppelganger generator sees `[Mockable]` in metadata and also emits setup members for non-virtual
  members. Both generators key members by documentation comment ID (`M:Ns.Repository.Load(System.Int32)`), so no
  reflection.
- Limits: non-virtual **properties and constructors** stay unreachable (no setup members, so a compile error, not a
  silent miss); projects without the generator, or reflection calls, aren't caught; statics can't be named
  (`Mock<File>` doesn't compile); build time needs care (only resolve invocations whose name matches a `[Mockable]`
  member, avoiding the 7.5 s problem of the static-extension prototype).
- Counter-question still open: if you own the class, `virtual` gives the same with plain subclassing. This is for
  classes that should stay non-virtual by design.

### Keeping hooks out of production

Default would be interceptors in every build (cost: one type check per call, plus the hooks reference). Options:

1. **Configuration switch:** only emit for non-Release, or behind `<DoppelgangerHooks>`. Downside: tests run a
   different build than what ships, and `dotnet test -c Release` would silently lose hooks.
2. **Marker check (combine with any option):** a hooked assembly gets `[assembly: DoppelgangerHooks]`. The test-side
   generator only emits non-virtual setup members for assemblies with the marker, so a missing hook is a compile
   error, never a passing test that mocks nothing.
3. **Preferred, to prototype first: hooked copies built only for tests.** Doppelganger's `buildTransitive` targets in
   the test project add `AdditionalProperties="DoppelgangerHooks=true"` to its ProjectReferences. The different global
   property makes MSBuild build those projects again as a separate instance, and global properties flow down the
   reference chain (`App` → `Data`). The hooks package redirects `OutputPath` / `IntermediateOutputPath` (e.g.
   `bin/Debug-hooks/`) when the property is set. A normal build or publish never contains hooks; only what the tests
   load does.
   - Costs: referenced production projects compile twice in a solution build; ProjectReferences only (fine, since
     `[Mockable]` types are your own).
   - To prove: IDE design-time builds with two instances, incremental builds, no project loaded both hooked and
     unhooked.

Harmony was the fallback for "only when needed", but option 3 keeps it compile-time.

---

## 3. Runtime routes (if compile-time isn't enough)

Both reach what interceptors can't: properties (getters are methods), constructors, statics, sealed types, BCL, and
calls made inside other assemblies. Both give up "nothing at runtime". From knowledge of Harmony, MonoMod and CoreCLR,
not built or tested.

### Duplicating the parts of Harmony we'd need (native detours)

We need much less than Harmony (no prefixes, transpilers or IL copying): send method M to a generated method R, and let
R call the original.

1. **Find the real native code.** `RuntimeHelpers.PrepareMethod` + `MethodHandle.GetFunctionPointer` return a precode
   stub, not the code; decoding it is per architecture and its format changed in .NET 7.
2. **Write the jump.** Make the page writable (VirtualProtect / mprotect; .NET 7+ has W^X on by default; macOS ARM64
   needs MAP_JIT handling), write the jump (14 bytes x64, 16 bytes ARM64), flush the instruction cache on ARM, and be
   safe against threads running that code.
3. **Call the original.** The jump overwrote its first instructions, so a trampoline with relocated instructions is
   needed: an x64 instruction-length decoder with RIP-relative fixups, and ARM64's PC-relative cases. The nastiest part.
4. **Tiering and inlining.** Tier-up recompiles the method and drops the patch; inlining bypasses it. For our own
   `[Mockable]` types in Debug builds the JIT doesn't optimize, so both mostly disappear; BCL targets keep the problem.

What it means: unsafe native code and per-OS P/Invokes in a test library, re-testing on every .NET release, and
failures that are access violations crashing the test host, not exceptions. MonoMod.Core (MIT, the detour layer under
Harmony) is years of exactly these fixes; copying it saves a dependency but buys its maintenance. **If ever, depend on
MonoMod.Core rather than duplicating it.**

### Profiler API

The supported route, used by JustMock Elevated, Typemock and Microsoft Fakes.

- **How:** a native DLL implements `ICorProfilerCallback`; the runtime loads it at startup. When a target method is
  JIT-compiled (or via ReJIT), it rewrites the method's IL with a prologue: "if a mock is active, call Doppelganger's
  hook and return its result".
- **Why it's more robust than detours:**
  - It can turn off inlining globally (`COR_PRF_DISABLE_INLINING`) and ignore ReadyToRun images, so nothing bypasses
    the rewrite. It works on IL, so there's no machine code, trampolines or W^X.
  - Documented, stable API: much less churn per .NET release.
  - "Only when needed": the test generator knows which members are mocked and can hand the profiler that list, so
    only those get rewritten.
- **What makes it hard:**
  - **Native binaries per platform** (win-x64/arm64, linux-x64/arm64/musl, osx-arm64), built in a CI matrix.
  - **IL rewriting through the metadata API:** add references to Doppelganger's hook into the target module, fix up
    branches and exception clauses, handle generics.
  - **Activation:** `CORECLR_ENABLE_PROFILING`, `CORECLR_PROFILER`, `CORECLR_PROFILER_PATH` must be set before the
    process starts: runsettings for VSTest, or a Microsoft.Testing.Platform extension that relaunches the process (the
    Fakes extension does this). IDE runners must cooperate.
  - **One profiler per process:** conflicts with profiler-based coverage (VS Code Coverage, dotCover) and APM agents.
    A real problem for users.
  - **Slower test start-up:** with inlining and ReadyToRun off, more of the BCL gets JIT-compiled.
  - A bug crashes the test host.
- **Language:** C++ is traditional (runtime samples, CLR Instrumentation Engine), but a profiler only has to be a
  native DLL exporting `DllGetClassObject` and implementing the COM interfaces, so **C# with NativeAOT works**:
  Kevin Gosse's Silhouette library provides the `ICorProfilerCallback` / `ICorProfilerInfo` definitions and COM
  plumbing (https://github.com/kevingosse/Silhouette; intro by Andrew Lock, Dec 2025:
  https://andrewlock.net/creating-a-dotnet-profiler-using-csharp-with-silhouette). Setup per that post: .NET 10,
  `PublishAot`, `AllowUnsafeBlocks`, derive from e.g. `CorProfilerCallback5Base` with `[Profiler]` and a GUID; a source
  generator emits `DllGetClassObject`. The post doesn't cover IL rewriting; the IL rewriter itself would be ours.
  Rust is another option. With C#: NativeAOT can't cross-compile between operating systems (still a CI
  matrix), and the profiler can't use the runtime it instruments, so it runs its own NativeAOT runtime in the process:
  very low-level C# (pointers, function pointers, no exceptions across the COM boundary).
- **Size:** a prototype on one platform rewriting one method is perhaps a few weeks; product quality across platforms
  and runners is months, plus owning native packaging permanently.

- **Design details (and corrections to an AI-assisted research thread, 2026-11-03):**
  - Rewrite once in `JITCompilationStarted` (`GetILFunctionBody` / `SetILFunctionBody`; `RequestReJIT` only for
    methods already compiled before the profiler knows about them). The rewrite is a fixed prologue that asks the
    registry; per-test behavior lives in managed code. No need to re-JIT per test or revert.
  - The registry is `MockCore`, in the normal managed Doppelganger assembly. No IPC: the profiler and the tests are
    the same process, and the profiler only rewrites.
  - **Parallel tests are fine with `AsyncLocal`**, static methods included: it follows the ExecutionContext, not the
    thread. It only misses work with suppressed flow, or work started outside the test (a timer or singleton created
    earlier). Thread-ID mapping or forcing sequential tests is not needed.
  - Rewriting call sites in the *test* method doesn't help; the calls happen in the code under test.
  - **ReadyToRun:** set `COR_PRF_DISABLE_ALL_NGEN_IMAGES`, or precompiled BCL methods (`DateTime.Now`) never reach
    `JITCompilationStarted`. Plus `COR_PRF_DISABLE_INLINING`.
  - **Metadata tokens are the hard part:** the injected `call` needs a MemberRef in the *target module's* metadata,
    emitted with `IMetaDataEmit` (AssemblyRef → TypeRef → MemberRef), and the target usually doesn't reference
    Doppelganger. Fine for our own assemblies; painful for System.Private.CoreLib.
  - **The hook needs the arguments:** pass `this` (instance members) and all arguments, not just a method token,
    otherwise matchers and `Verify` can't work. Identify the method by module + token (tokens aren't unique across
    modules) or by documentation ID. Handle generics (instantiation), `void`, and `ref` / `out` (write back).
  - The rewrite adds a local, so the method header must be rewritten too (fat header, new LocalVarSig, code size,
    branch offsets and exception clauses shifted).
  - Mono.Cecil inside a NativeAOT profiler isn't realistic; write a small in-memory method-body rewriter.
  - Which members to rewrite: the test-side generator knows the mocked members and can emit the list; the profiler
    reads it when the test assembly loads, and uses `RequestReJIT` for any target already compiled.

Verdict: the best engineered runtime option. The coverage conflict and native builds are the main hesitations.

### Why it's worth it, and how to keep it maintainable

It could make Doppelganger stand out: as far as we know there's no maintained, free, cross-platform library that
mocks non-virtual and static members on modern .NET (JustMock Elevated and Typemock are commercial, Fakes needs
Enterprise, Pose and Prig are dead). Maintainability is the condition:

1. **Keep the profiler dumb.** It knows exactly one rewrite shape: a prologue that calls a managed hook with the
   method id, `this` and the arguments, and either returns the hook's result or continues. All logic (matching,
   setups, verify, `AsyncLocal` scope) stays in `MockCore`, in normal C#. The unsafe code stays small and rarely
   changes.
2. **Stand on stable ground.** The profiler API is versioned and additive; Datadog, New Relic and OpenTelemetry's
   auto-instrumentation depend on it. Datadog's dd-trace-dotnet (Apache-2.0) does exactly this prologue rewriting
   ("CallTarget"), including metadata token injection: a proven reference to learn from rather than inventing it.
3. **Keep it out of the core.** A separate opt-in package. Without the profiler attached, a setup on a non-virtual
   member throws a clear "profiler not active" error, never a silent pass. Core Doppelganger stays as maintainable
   as today.
4. **Narrow v1:** your own assemblies only (no CoreLib), Windows + Linux x64, Microsoft.Testing.Platform and VSTest.
   ARM64, macOS and BCL targets once that's solid.
5. **CI against .NET previews,** so a runtime change shows up months before release, not as user crash reports.

### Why nobody has built this on Silhouette yet

- **Silhouette is new.** 1.0.0 shipped 2024-12-28; 4.2.0 on 2026-04-02; about 3.4K NuGet downloads in total. Before
  it, a profiler meant C++, which C# mocking-library authors mostly avoided. A quick search found no mocking library
  on it. Older open-source attempts (Smocks, Prig, Pose) predate it and are dead.
- **Low mainstream demand:** the C# culture is interfaces + DI ("refactor instead of mocking statics"); people who
  need it are often on legacy code and buy JustMock Elevated or Typemock.
- **Commercial vendors own the niche** (JustMock Elevated, Typemock, Fakes): valuable, but expensive to build and
  support.
- **Operational pain** (profiler env vars, one profiler per process, native builds) puts off hobby maintainers.

Hard, not impossible, and the timing is good: the C# tooling only just arrived.

### Silhouette's health (checked 2026-11-03 by cloning the repo)

- **Not dead, bursty.** Last commits: Silhouette 4.2.0 (2026-04-02) and Silhouette.IL 0.6.1 (2026-04-10). Bursts:
  2023-05 (17 commits), 2024-12 (21), 2025-10 (20), 2025-11 (11), 2026-03/04 (20). Recent work: attach-profiler
  support, IL rewriting that preserves exception-handling sections, CorLib type / AssemblyRef resolution.
- **Bus factor 1:** 129 of 133 commits by Kevin Gosse; 209 stars, 17 forks.
- **Size:** Silhouette ~9,400 lines (mostly interop definitions for the stable profiler API), source generator ~120,
  **Silhouette.IL ~735 lines**: an `IlRewriter` on top of **dnlib** (the IL library behind de4dot / dnSpy) plus CorLib
  type and token resolution. The hard IL work sits on a mature library, which may cover the method-header / branch /
  exception-clause rewriting listed above. First thing to check in the spike.
- **Mitigation:** pin versions and keep Silhouette behind a thin internal layer. If it stops, forking or vendoring is
  realistic; the main ongoing work would be adding new `ICorProfilerInfo` versions as .NET adds them.

### Building for multiple platforms

NativeAOT can't cross-compile between operating systems, but can between architectures on the same OS. So the CI
matrix is three build jobs plus a pack job (from the NativeAOT docs as remembered; not set up yet):

| Runner | Builds |
|---|---|
| windows-latest | win-x64, win-arm64 (needs the MSVC ARM64 build tools) |
| ubuntu-latest | linux-x64; linux-arm64 and linux-musl-x64/arm64 via the .NET cross-build Docker images (or the free `ubuntu-24.04-arm` runner) |
| macos-latest | osx-arm64, osx-x64 |

- A final job downloads the artifacts and packs one NuGet with `runtimes/<rid>/native/`; Doppelganger's test
  launcher picks the right binary for `CORECLR_PROFILER_PATH`.
- Free on GitHub Actions for a public repo; roughly 60 to 100 lines of YAML, written once.
- Day to day you only build and debug your own platform locally.
- **The real ongoing cost is testing, not building:** run the test suite under the profiler on each OS and
  architecture, on the same three runners. v1 scoped to Windows + Linux x64 keeps this small.

### Pose, and why its approach isn't the way

From memory of tonerdo/pose, not checked:

```csharp
var shim = Shim.Replace(() => DateTime.Now).With(() => new DateTime(2004, 1, 1));
PoseContext.Isolate(() => new Sut().Run(), shim);   // in the test, not in production code
```

- **How:** `Isolate` reads the lambda's IL (`MethodBody.GetILAsByteArray`), emits a `DynamicMethod` copy with every
  `call` / `callvirt` / `newobj` replaced by a stub. The stub runs a matching shim, or rewrites the callee the same
  way and calls that copy. The whole call graph reachable from the lambda is rewritten lazily; getters are calls, so
  `DateTime.Now` works. Call-site rewriting at runtime, a runtime cousin of the interceptor idea.
- **Why it died:** async (after the first real `await` the builder calls the *original* `MoveNext`, so the rest runs
  unshimmed), slow (everything reachable, BCL included, runs as emitted copies), methods it can't copy (intrinsics,
  internal calls, some generic and visibility cases), unmaintained since around 2018 and broken on newer .NET Core.
- **Could it be fixed for async?** Only by emitting a copy of each state-machine *type* (`TypeBuilder`, same fields,
  rewritten `MoveNext`, private access via `IgnoresAccessChecksToAttribute`) and creating it from the rewritten stub.
  The same is needed for lambdas / local functions (`ldftn` closures passed to `Task.Run`, LINQ, events) and
  iterators, plus a long IL tail (exception filters, ref structs / `Span`, function pointers, generic virtual methods,
  static constructors, intrinsics). Work started outside the lambda (hosted services, timers, singletons) stays
  unshimmed. It becomes a runtime recompiler for most of .NET.
- **One nice property:** isolation comes free, since shims only apply inside each `Isolate` call graph, with no
  `AsyncLocal`.
- **Takeaway:** rewriting the callee (profiler) scales better than rewriting call sites: it doesn't matter who calls
  the method, from which thread or continuation.

### Activation without environment variables

Consumers should never set `CORECLR_*` variables themselves. Three ways to hide them (not verified unless noted):

1. **Self-attach at runtime (preferred, if it works).** .NET can attach a profiler to a running process through the
   diagnostics port. A module initializer in the test assembly (or Doppelganger.Isolation's first use) attaches the
   profiler to its own process, then uses `RequestReJIT` to rewrite the mocked methods. No env vars, no relaunch, no
   runner support needed.
   - **Verified in Silhouette's source:** commit d45557f "Add support for attach profiler (#46)" (2026-03-22) adds
     `InitializeForAttach` / `ProfilerAttachComplete`, and its test app **self-attaches**:
     `DiagnosticsClient.AttachProfiler(...)` on its own PID (`src/TestApp/AttachTest.cs`), then sets an event mask
     limited to `COR_PRF_ALLOWABLE_AFTER_ATTACH`.
   - **Catch:** inlining and ReadyToRun can only be disabled at startup (`COR_PRF_DISABLE_INLINING` and
     `COR_PRF_DISABLE_ALL_NGEN_IMAGES` aren't allowed after attach). What matters is **who calls** the target, not
     where it's defined:
     - **Works:** calls from Debug-built (unoptimized) code, which never inlines, including calls to BCL members like
       `DateTime.Now` or `File.ReadAllText` from your own code under test. The call really reaches the method, so the
       ReJIT'd body runs. This assumes ReJIT can replace ReadyToRun code after attach (believed yes, as tiered
       compilation does the same; to verify).
     - **Not reliable:** calls from optimized code, where a small target may already be inlined into the caller:
       Release-built production assemblies, NuGet packages, and the BCL calling itself (CoreLib's precompiled code
       inlines within its own image). ReJIT of the callee can't reach those copies.
     - Corrected 2026-11-03: an earlier version said BCL members don't work with self-attach at all.
   - To check in the spike: ReJIT after attach (believed supported on .NET Core 3.0+), and attach timing (the
     module initializer must run before the code under test calls the targets, or ReJIT covers it).
   - Needs `Microsoft.Diagnostics.NETCore.Client` (or its IPC protocol) in the package.
2. **Microsoft.Testing.Platform extension (full capability).** MTP test host controllers relaunch the test host with
   extra env vars; the Fakes and hang-dump extensions do this. Registered through MSBuild, so consumers only add the
   NuGet. Works for xUnit v3, MSTest, NUnit and TUnit on MTP. Cost: one extra process start per run. This is the way
   to get startup flags (no inlining, no ReadyToRun) when the calls come from optimized code (Release builds, packages,
   the BCL calling itself).
3. **VSTest data collector (older setups).** An out-of-process data collector can supply env vars for the testhost
   (how coverage collectors inject their profiler). Usually needs `--collect` or runsettings; whether a package can
   enable it by itself via `buildTransitive` props is unverified.

**Self-attach from a startup hook (to verify).** A startup hook runs managed code before `Main`, so the profiler
attaches before almost any app or test code is JIT-compiled.
- No env vars: besides `DOTNET_STARTUP_HOOKS`, the host is believed to read a `STARTUP_HOOKS` property from
  runtimeconfig.json, which the package can write from `buildTransitive` targets:
  `<RuntimeHostConfigurationOption Include="STARTUP_HOOKS" Value="Doppelganger.Isolation.StartupHook" />`. Both MTP
  and VSTest's testhost run with the test project's runtimeconfig.
- Targets compiled after attach are rewritten in `JITCompilationStarted`; ReJIT only for the few already compiled, and
  no race with the first test.
- If JIT-compilation callbacks are allowed after attach (to verify), the profiler can veto inlining of targets via
  `JITInlining`, which also covers Release-built project code.
- Still an attach: startup-only flags stay unavailable, so ReadyToRun-precompiled callers (the BCL calling itself,
  R2R packages) can still have targets inlined.

**Scope rule (proposed 2026-11-03, not decided; Niklas is unsure): mock calls made from your own code.** Mocking controls what the code under test
sees, and those calls come from your code: `DateTime.Now`, `File.ReadAllText`, or a non-virtual member of your own
class, called from your project. Calls a dependency makes internally (the BCL calling itself, a package reading the
clock) are out of scope; mocking inside a dependency is mocking at the wrong level, and things like time already have
seams (`TimeProvider`). This is one explainable rule, and it is exactly what self-attach from a startup hook covers.

Plan if the scope rule holds: self-attach from a startup hook, with no env vars and no relaunch. The MTP relaunch mode (startup flags) is not
needed for v1 and only comes back if the scope rule turns out to be too narrow. VSTest needs nothing extra if the
runtimeconfig startup hook works there.

### Direction (2026-11-03): profiler over interceptors

Even if we only mock calls made from our own code, interceptors still only reach method calls:

| | Interceptors (hooked test build) | Profiler (self-attach) |
|---|---|---|
| Methods: static, sealed, non-virtual, BCL | yes | yes |
| Properties (`DateTime.Now`, non-virtual properties on your classes) | no | yes |
| Constructors (`new SmtpClient()` becomes a fake, like Typemock's `Swap.NextInstance`) | no | yes |
| Method groups / delegates, other generators' output (LoggerMessage, Regex, Razor) | no | yes |
| Production projects | package + generator + second hooked build | untouched, normal build |
| What you maintain | C# generator + MSBuild tricks | native profiler (Silhouette), packaging, CI matrix |

Properties decide it: with interceptors `repo.Setup(b => b.Name.Returns("x"))` would compile for virtual properties
and not for non-virtual ones, an uneven rule, and `DateTime.Now` stays out of reach. Niklas agreed: **the profiler is
the direction**, pending the spike. The `[Mockable]` interceptor design in section 2 stays as a possible methods-only
fallback (same test-side API) if the spike says no-go.

Typemock Isolator for comparison (from memory): a CLR profiler enabled by its VS integration or `TMockRunner` on CI;
`Isolate.Fake.Instance<T>()`, `Isolate.WhenCalled(() => DateTime.Now).WillReturn(...)`,
`Isolate.Fake.StaticMethods(typeof(X))`, `Isolate.Verify.WasCalledWithAnyArguments(...)`, `[Isolated]` cleanup,
recursive fakes by default, and `Isolate.Swap.NextInstance<T>().With(fake)` for objects created inside the code under
test (constructor rewriting). It fakes calls from anywhere, which is the argument for a wider scope than the proposed
rule.

### Test syntax sketch

Your own classes, non-virtual members included: no new API.

```csharp
var repo = new Mock<InvoiceRepository>(c => c.New(connectionString));
repo.Setup(b => b.Load(42).Returns(invoice));    // Load is non-virtual
repo.Verify(c => c.MarkSent(42), t => t.Once);
```

### Static mocking (decided 2026-11-08)

Two kinds of disposable mock, both in the `Doppelganger.Isolation` assembly (they do nothing without the profiler), on
one engine (`StaticMockEngine`): a mock is active in the async flow that created it until disposed, a static is taken
over once it has a setup and otherwise runs its real code, calls to the statics the test project's lambdas name are
recorded from the mock's creation (so `Verify` works without a setup), and the latest active mock with a matching setup
answers. Static classes can't be type arguments (CS0718), hence the two kinds.

```csharp
// Types that can be type arguments: setup members generated from T's statics, exactly like Mock<T>
using var clock = new StaticMock<DateTime>();
clock.Setup(s => s.Now.Returns(new DateTime(2026, 11, 7)));

// Static classes: a mock class generated for every referenced static class, in its namespace, with the same setup members
using var file = new FileStaticMock();                           // System.IO.FileStaticMock
file.Setup(s => s.ReadAllText(Any<string>()).ReturnsUsing(path => "template"));
file.Setup(s => s.Delete("a.txt"));                              // void: does nothing
file.Verify(s => s.ReadAllText("invoice.txt"), t => t.Once);
```

Both are source-generated and typed like `Mock<T>`: completion on the statics, a missing `Returns` is a compile error,
and callbacks get the static's parameter types. The generated class derives from `StaticClassMock<TMembers>`, whose
nested `Members` class holds the setup members. Extension methods are statics of their static class, receiver first:
`settings.Setup(s => s.Shout(Any<string>()))`. Analyzer rule: `DOPPEL003` (`StaticMock<T>` names a static class;
use its mock class).

**Changed 2026-11-27:** the mock classes were first declared with `[assembly: StaticMock(typeof(File))]`, which
generated a `FileMock` in the `Doppelganger` namespace. The attribute is gone: declarations are what this library exists
to avoid. Mock classes are now generated up front, as shells (the class and its constructor, an empty `Members`), for
every proper static class the test project references: top-level, not generic, accessible, with at least one static
method or property of its own that gets a setup member (only extension methods, only constants or nothing: no shell). On a
scratch xUnit v3 project that was 188 such classes among 189 references, about 75 ms to enumerate, with no measurable
build-time difference. The setup members, the expensive part, are generated as a second part of `Members` once the
project names the mock class, as `Mock<T>`'s members are once it names `Mock<T>`. The class is named `<Class>StaticMock`
and lives in the class's namespace, so two classes with the same name don't clash and no `Name` is needed. The
referenced classes are found once per referenced assembly and cached while the references don't change. Only static
classes of referenced assemblies (the code under test and the framework) get one, not the test project's own helpers
such as `TestData`, and not classes marked `[EditorBrowsable(EditorBrowsableState.Never)]`, which keeps plumbing such
as `MockSupport` out of completion. `DOPPEL003` is a warning: the compiler's `CS0718` already fails the build at
`StaticMock<File>`, so it only adds the line that says to use `FileStaticMock`.
Rejected alternatives:
- **Use-triggered `new FileMock()`:** generated only once written, so typed blind, without completion; the name is a
  naming trick the generator has to recognize.
- **A `File.StaticMock()` static extension stub:** works in C# 14, but adds nothing once the mock class exists up front.
- **`s.Call(File.ReadAllText, args)` with method groups:** needs no generation, but optional parameters, `params`,
  value types converted to `object` and `null` arguments all need workarounds.
- **A generic `extension<T>(T)` for `DateTime.StaticMock()`:** ordinary types already have `StaticMock<T>`.

Created in test setup (checked 2026-11-15 on xUnit v3, the only framework tested): a mock created in the test class
constructor, or in an `InitializeAsync` that doesn't await, is active in the test. One created after an `await` in
`InitializeAsync` isn't: an async method's `AsyncLocal` changes end when it returns, and `Setup` then throws.
`DOPPEL005` warns about a static mock that isn't disposed.

The generated mock class isn't part of the compilation the generator sees, so its Setup and Verify lambdas are unbound
there: the generator finds them by the name of the receiver's (error) type and binds each member call on the static
class itself, for the matcher-position interceptors and the registration of named statics.

Rejected for static classes (2026-11-05 to 2026-11-08):
- **`StaticMock` with `s.Call(() => File.ReadAllText(...))`** (built, then replaced): compile-safe, since C# picks the
  `Call` overload from the inner lambda alone, but callbacks took a plain `Delegate` (explicit parameter types, no
  completion, an analyzer rule to check them).
- **The Moq 4 shape, NSubstitute-style `Returns` on every value, and a response lambda**
  (`Setup(() => X, r => r.Returns(...))`): each needs a void overload taking `Action`, which a value-returning call also
  fits, so a forgotten response compiles.
- **`new StaticMock(typeof(File))` with generated `s.File` handles:** typed, but `s` is the same for every mock, so
  every declared class shows on every mock, and the `typeof` list mostly tells the generator what to generate.
- **`s.File` handles found from usage, without a declaration:** the members of every used type on every mock, and no
  completion until a type has been used once.
`using` is needed in every variant: statics are process-wide, so the mock must end its scope; relying on each test
having its own ExecutionContext doesn't hold for synchronous tests.

### Extension methods (decided 2026-11-27)

Extension methods called on a mock's `Instance` are set up and verified through two methods on every `Mock<T>`, C# 14
extension members in Doppelganger.Isolation (they need the profiler):

```csharp
var numbers = new Mock<IEnumerable<int>>();
numbers.SetupExtension(e => e.Any().Returns(true));
numbers.VerifyExtension(e => e.Any(), t => t.Once);
numbers.VerifyNoOtherCalls();          // one method for the mock's own members and its extension calls
```

`e` is an `IMockedExtensions<out T>`. Its setup members are generated on use: once the project calls `SetupExtension`
or `VerifyExtension` on a `Mock<T>` (the receiver is bound, so an unfinished `numbers.SetupExtension(e => e.` already
has them, which is what makes completion work the first time), the generator emits a setup member for every extension
method of the referenced assemblies that applies to `T`, one C# 14 extension block per receiver type on
`IMockedExtensions<TReceiver>`. Covariance makes a `Mock<IList<int>>` see the `IEnumerable<int>` block, and where two
receivers have the same signature (`Enumerable.Any` and `Queryable.Any` on `IQueryable<int>`) C# picks the more
specific, as on a real object. The runtime is unchanged from the attribute version: an extension method is intercepted
for the mock's instance only, taken over once it has a setup, and the ones the project's lambdas name are recorded from
the mock's creation.

**Changed 2026-11-27:** extension methods were first declared with `[assembly: MockExtensions(typeof(Enumerable))]`,
which put the setup members on `IMockedMembers<T>` next to the mocked type's own. The attribute is gone, for the same
reason as `[assembly: StaticMock]`: declarations are what this library exists to avoid. With it went the rule that
dropped an extension method whose name clashed with a property of some mocked type (`Count()` beside
`ICollection<int>.Count`): `e.Count()` and `b.Count` are on different receivers. Chosen over:
- **A `b.Extensions` accessor:** `SetupExtension` is found next to `Setup` in completion, its lambda reads like the real
  call, and nothing is added to `b.`.
- **Typing `b.Any()` blind, generated once written:** no completion until the member has been used once.
- **The extension methods in scope at the call site** (the compiler's lookup with the file's usings, as first built):
  the test file usually doesn't call the extension method itself, the code under test does, so the `using` it would
  need looks unused, the IDE greys it out and "remove unused usings" deletes it, which breaks the test. Usings now only
  break ties between duplicates (below).

How the members are found: each referenced assembly that might contain extension methods is read once for its
top-level, non-generic, accessible static classes and their extension members, indexed by the definition of their
receiver type, and kept per assembly symbol like the static class mocks' index (an assembly that gives the project
its internals is read again per compilation). A receiver type's extensions are worked out from those indexes and kept
by its name while the compilation's referenced assemblies and name are the same, so an edit doesn't redo them. The
test project's own extension methods are not included, as for static class mocks.

Duplicates: two classes with an extension method of the same name and parameters for the same receiver type (two
libraries with `ToHashSet<T>(this IEnumerable<T>)`) would make the member ambiguous. The one imported where the project
calls `SetupExtension` or `VerifyExtension` for the mocked type wins; when neither or both are, neither is generated,
and a lambda that names it gets `DOPPEL007` from the generator, naming both classes. Of the same signature with fewer
type parameters (`Sum(this IEnumerable<int>)` and `Sum<T>(this IEnumerable<T>)`), the one C# prefers is kept.

Measured in Doppelganger.Isolation.Tests, whose 197 references include 195 assemblies that may have extension methods,
with 1,635 extension members of the kinds that can apply to a mocked type: `IEnumerable<int>` gets 138 setup members,
136k characters (the extension methods in scope with the project's global usings would be 122, 119k: 1.14 times),
`IList<string>` 139 (121 in scope), `IQueryable<int>` 230 (214), `string` 147 (126), `Stream` 4 (1) and `HttpClient`
14 (none in scope: `System.Net.Http.Json` isn't imported, which is the case this rule is for). Every type also gets the
two extension methods on `object` of the references, `Xunit.Internal.ObjectExtensions` and Simulacra's
`SimulacrumExtensions`. Reading all referenced assemblies takes about 0.7 s in a fresh process; in the generator, after
the static class mocks have read the same assemblies, the extension steps together took 38 ms on the first run (60 ms
with the attribute), then about 60 ms for each further mocked type's first use (4 ms for `HttpClient`) and 1.3 ms on
later compilations, as the receivers' extensions are kept. An edit doesn't redo them: the extension steps stayed cached
on every edit, where the attribute version's step ran on every compilation (8 to 16 ms), and the generator's total per
edit was the same before and after within the machine's noise (134 to 167 ms).

**To investigate: make extension methods behave more like the mock's own members.** Today they differ:

| | The mock's own members | Extension methods |
|---|---|---|
| Recorded for `Verify` | Every call | Calls of the extension methods a lambda in the test project names, from the mock's creation |
| No setup, loose mock | Returns a default | Runs the real method |
| No setup, strict mock | Throws | Runs the real method |
| Has a setup, the call doesn't match | A default; strict throws | The same |
| `VerifyNoOtherCalls` | Sees every call | Sees only the named ones, and the real method's calls to the mocked type's own members |

Candidate directions, not decided:
- Now that the generator knows every extension method that applies to a mocked type, register all of them, not only
  the named ones, so every extension call is recorded and `VerifyNoOtherCalls` sees them all. Cost: one profiler hook
  per extension method per process (over a hundred for `IEnumerable<int>`), each a ReJIT of the method.
- Whether a strict mock should throw for an extension call without a setup, as for its own members.
- Make "named" per mock instead of project-wide, so one test's setup can't change what another test's
  `VerifyNoOtherCalls` reports.
- Whether the real method's inner calls to the mock's own members (`GetEnumerator` under `Any()`) should count once the
  extension call itself was recorded, or be hidden behind it.

**Added 2026-11-28: static extension members.** C# 14 extension blocks can declare static members for a type
(`extension(DateTime) { public static DateTime Tomorrow => ... }`, called as `DateTime.Tomorrow`). They are set up on
the static mock of the type they extend, with the same verbs as on `Mock<T>`:

```csharp
using var clock = new StaticMock<DateTime>();
clock.SetupExtension(e => e.Tomorrow.Returns(new DateTime(2026, 1, 2)));

using var file = new FileStaticMock();
file.SetupExtension(e => e.ReadAllJson(Any<string>()).Returns("{}"));
file.VerifyExtension(e => e.ReadAllJson("a.json"), t => t.Once);
file.VerifyNoOtherCalls();             // own statics and static extension members together
```

- **The same verb as on `Mock<T>`:** for the test writer, "an extension of this type" is one idea whether it is called
  on an instance or on the type, and `SetupExtension` is found next to `Setup` in completion. `Mock<T>.SetupExtension`
  stays for instance extension members only; static ones are on the static mock, because that's the mock whose scope,
  flow and lifetime they share.
- **Unlike instance extension methods, they behave exactly like the type's own statics:** a static extension member
  compiles to an ordinary static method of its declaring class (a property to `get_X`/`set_X`), so it goes through the
  same `StaticMockEngine` and `MockCore` as the own statics. Real code until its first setup, taken over from then on,
  loose and strict as for own statics, latest mock with a matching setup answers, recorded from the mock's creation
  when a lambda in the project names it, and covered by the mock's `VerifyNoOtherCalls`. None of the differences in
  the table above apply. Exactly the implementation method is intercepted (the generated member hands over a delegate
  to it, as for instance extensions), not every method of that name on the declaring class, which may also hold own
  statics and instance extension implementations with the same name. Calls to them are interceptable for matcher
  positions like own statics, so values and matchers mix freely.
- **The marker is typed by the shell's `Members`:** the lambdas get `IMockedStaticExtensions<T>`. A static class can't
  be a type argument, so for a generated mock class `T` is its nested `Members` class (`FileStaticMock.Members`), which
  `StaticClassMock<TMembers>` already has as its type argument. `SetupExtension` and `VerifyExtension` are written once
  in `StaticClassMock<TMembers>` and `StaticMock<T>`, so the up-front shells are unchanged, byte for byte: a project
  that never uses static extensions pays nothing.
- **On use only, as for instance extensions:** the receiver of `SetupExtension` is bound (a `StaticMock<T>`, or the
  unbound `XStaticMock` resolved like the static mock classes), so an unfinished `file.SetupExtension(e => e.` already
  has its members. Static block members are indexed per assembly in the same walk as the instance ones, keyed by the
  exact type, and a type's set is kept by its name while the references are the same.
- **Exact type:** an extension declared for `Stream` is on `StaticMock<Stream>` only, not on `StaticMock<MemoryStream>`:
  a static mock mocks one type's statics, and `IMockedStaticExtensions<T>` is invariant, so a member generated for one
  type never shows on another. One with the name and parameters of an own static is left out, as `X.Name(...)` calls
  the own static. Generic blocks and members aren't supported, as for own statics.

Measured in Doppelganger.Isolation.Tests with 16 tests using both kinds of static mock, editing that test file: the
generator's total per edit stayed within the machine's noise (medians 114 to 134 ms before, 117 to 127 ms after). The
new per-node steps took 0.6 to 0.9 ms (the `SetupExtension` uses) and 0.3 ms (the names in lambdas), and the
interceptor step 2 ms more (7 to 9 ms), for binding the matcher calls on the declaring classes.

### Spike before committing

Time-boxed, about a week, go/no-go at the end: Silhouette (and Silhouette.IL) on Windows x64, rewrite one
non-virtual instance method and one static method in a user assembly, dispatch to `MockCore` with `AsyncLocal`, run
under `dotnet test`, with one parallel and one async test. Activate it by self-attach from a startup hook set
through runtimeconfig.json; fall back to runsettings env vars only if attach fails. The question it answers: how much native-ish code it took, and how painful crashes were to debug.

### Spike results (2026-11-04, Windows x64, branch `profiler-based-mocking`)

**Works:** a non-virtual instance method on a plain class, called from another (production) assembly, is replaced per
instance under `dotnet test` (VSTest, xUnit v2), with no setup beyond referencing the package. Tested: a method already
JIT-compiled before the replacement (ReJIT), one not compiled yet, `void`, arguments, and across `await` / `Task.Run`.

- **Activation:** `<RuntimeHostConfigurationOption Include="STARTUP_HOOKS" Value="Doppelganger.Isolation" />` in the
  package's targets puts the startup hook in runtimeconfig.json. The hook self-attaches the profiler with
  `DiagnosticsClient.AttachProfiler` on its own PID. No env vars, no runsettings. Verified with VSTest only so far.
- **Rewrite:** `COR_PRF_ENABLE_REJIT` is allowed after attach. `RequestReJIT` + `GetReJITParameters` prepend
  `if (ShouldIntercept(id, this)) return (T)Intercept(id, this, new object[] { args });`.
- **Metadata tokens avoided:** both hooks are managed static methods called with `calli` through function pointers the
  managed side hands to the profiler (`ldc.i8 <ptr>; conv.i; calli`). The target module needs no AssemblyRef / TypeRef
  to Doppelganger; only CorLib TypeRefs for `box` / `newarr` / `unbox.any` (Silhouette.IL resolves CorLib types the
  module doesn't reference to a token-less placeholder, so the profiler adds the TypeRef itself).
- **Managed ↔ profiler:** after attach the managed side `NativeLibrary.Load`s the same profiler file (same instance)
  and calls `[UnmanagedCallersOnly]` exports. Methods are found by module path + metadata token.
- **Size:** profiler ~200 lines of C# (Silhouette + Silhouette.IL did the IL / header / EH work); managed side ~200.
- **Build:** NativeAOT on Windows needs the "Desktop development with C++" workload. VS 2026's vcvarsall.bat calls
  `vswhere.exe` from PATH, so the build adds the VS Installer folder to PATH for the publish.
- **Linux (2026-11-04, Ubuntu 24.04 x64, Ubuntu's .NET SDK 10.0.114):** the same 4 tests pass in Debug and Release
  with no changes to the profiler: NativeAOT builds the .so with clang, the startup hook self-attaches through the
  diagnostics socket, ReJIT works. One fix: a distro-built SDK and runtime report a distro RID (`ubuntu.24.04-x64`),
  so the build now uses `NETCoreSdkPortableRuntimeIdentifier` (`linux-x64`) for `runtimes/<rid>/native`, and
  `ProfilerBridge` also looks under the portable RID. Without it a package shipping `runtimes/linux-x64` isn't found.
- **Statics and constructors (2026-11-04, Windows x64 and Ubuntu 24.04 x64, 7/7 in Debug and Release on both):** same prologue, no profiler changes beyond one token fix.
  - `DateTime.Now` called from the service: ReJIT of a System.Private.CoreLib (ReadyToRun) method works after attach.
    CoreLib has no AssemblyRef to itself, so `newarr object` there needs the `System.Object` TypeDef, not a TypeRef.
  - Scoping: a static replacement holds an `AsyncLocal<bool>`; the hook matches it only in the test's async flow.
    Tested: flows into `await` / `Task.Run`, and work queued with `UnsafeQueueUserWorkItem` (no ExecutionContext,
    like a parallel test) sees the real clock. Every `DateTime.Now` in the process now pays one dictionary lookup.
  - Note: this rewrites the BCL method itself (in memory, through ReJIT), not the call sites in your code, so every
    caller in the process goes through the hook, and callers inside the test's async flow (xUnit, the BCL) see the
    replacement too. The alternative, rewriting `call DateTime::get_Now` in your own assemblies only, leaves CoreLib
    untouched but means scanning every method of your assemblies at JIT time; kept as a fallback.
  - Constructors: the prologue on `.ctor` skips the body (base constructor call included) and hands the new,
    uninitialized object to the replacement, which can register instance replacements on it. Tested with
    `new Mailer(host)` inside the service, whose real constructor and `Send` throw: the code under test talks to a
    fake it created itself (Typemock's `Swap.NextInstance`, without a different type).
- **Not covered yet:** value types, constructors of structs, field initializers (they run in the skipped body), calls from optimized callers that already inlined the target (the Release test run passed, probably only because
  callers were still tier-0), coverage profilers in the same process.
- **By-reference parameters (2026-11-29):** the prologue passes a `ref`, `out` or `in` argument as the value it points
  to (`ldobj`, boxed), and after `Intercept` assigns each `ref` and `out` one from what the hooks left in its place in
  the arguments array. The prologue has no local to keep the array in (adding one means a new LocalVarSig), so the
  managed side keeps it per thread and hands the values back through a third hook, `GetOutput(index)`. `Rewrite` gets a
  bit mask of the parameters to assign, worked out by reflection: not `in` and `ref readonly` ones, whose location the
  caller may not be able to write. Mocked calls record a copy of the arguments, so `Verify` matches what was passed in.
- **Generic methods (2026-11-29):** a generic method definition is rewritten once (ReJIT of the MethodDef covers every
  instantiation, also those compiled before the rewrite). Its prologue calls a fourth hook, `InterceptGeneric`, which
  also takes `new RuntimeTypeHandle[] { ldtoken !!0, ... }` for the method's own type parameters. In code shared by
  reference types, `ldtoken !!0` goes through the generic dictionary, so it gives the exact type argument, not
  `__Canon`. The managed side makes the instantiation with `MakeGenericMethod`, and invocations, recorded calls and
  `CallOriginal` use it, so setups match per type argument (derived reference types included) as on any mock.
  `ShouldIntercept` needs no type arguments (instance or scope decide), so only intercepted calls pay for the array.
  Non-generic methods keep the old prologue byte for byte. Still not hooked: members of generic classes, since all
  constructions of a class share one MethodDef token and the hooks key on it.

### Profiler API for non-overridable members (decided 2026-11-04)

**Built (2026-11-04, branch `profiler-based-mocking`)**: steps 1, 2 and 4 of the build order below, decisions 1–3, and
the packaging and discoverability decisions in the next section. Not built: setup members for `Equals`, `GetHashCode` and
`ToString` (they keep the real implementation, but `IMockedMembers<T>` already has instance members with those names,
which win over generated extension members, so they need another syntax), protected members and constructors.

**Constructor calls (2026-11-07):** a sealed class's factory creates the instance with
`RuntimeHelpers.GetUninitializedObject`, registers it with its pipeline, and only then runs the chosen constructor on it
(`ConstructorInfo.Invoke(instance, arguments)`, an exception from it rethrown unwrapped). The calls the constructor makes
on its own members therefore go through the mock, as they already did for a derived mock, whose pipeline is set by a
field initializer before the base constructor runs: a loose mock returns defaults, a strict one throws from the
constructor, and `Verify` sees them. Before, the instance was registered after `new` returned, so they ran the real code.

**No new API.** Non-overridable members get setup members on `IMockedMembers<T>` like virtual ones, and a mock is
created, set up and verified the same way: `Mock<T>(x => x.New(...))`, `Setup`, `Verify`.

```csharp
public class InvoiceRepository
{
    public InvoiceRepository(string connectionString) { ... }

    public Invoice Load(int id) { ... }          // non-virtual
    public string Name { get; set; }             // non-virtual property
    public virtual void MarkSent(int id) { ... }
}

var repository = new Mock<InvoiceRepository>(x => x.New(connectionString));
repository.Setup(b => b.Load(42).Returns(invoice));   // hooked by the profiler
repository.Setup(b => b.Name.Returns("main"));        // hooked by the profiler
repository.Verify(c => c.MarkSent(42), t => t.Once);   // overridden by the simulacrum, as today
```

Decided:

1. **Compile-time opt-in.** Setup members for non-overridable members are only generated when the test project
   references the isolation package. Without it they stay compile errors, as today, never a setup that silently
   mocks nothing.
2. **Same behavior as every mock member.** With the package, a non-overridable member without a setup behaves like any
   other: a loose mock returns defaults, a strict mock throws. This is a visible change for existing class mocks, whose
   non-virtual members run real code today; accepted.
3. **Sealed classes.** With the package, sealed classes become mockable through `x => x.New(...)`. `Instance` is a real
   instance created through the chosen constructor, so its code runs, and the hook finds the mock for an instance
   through a `ConditionalWeakTable`. Without the package, sealed classes stay `SIMULACRA003`.

Member rules:

- **public:** included.
- **internal:** included when the test project has `[InternalsVisibleTo]`, so the generator sees them.
- **protected:** possible, since they are in reference assemblies; their setup members record through the method's
  identity rather than by calling the member, which the test can't. Still open: Niklas's call.
- **`Equals`, `GetHashCode`, `ToString`:** get setup members, but run the real implementation unless set up, so a mock
  still works as a key, in `Assert.Equal` and in argument matching. Needs a fall-back-to-real mechanism: a base call for
  subclass mocks, and continuing into the original body for the profiler hook.
- **private:** excluded (decided). The generator can't see private members of referenced assemblies, which it gets
  through reference assemblies and a public-only metadata import. Reading the real DLLs instead was rejected as too much
  machinery.
- **Statics:** built as `StaticMock<T>` and generated static class mocks, see "Static mocking" above. **Constructor interception:** on
  hold.

Suggested build order:

1. The fall-back-to-real mechanism (base call for subclass mocks, continue-into-the-original-body for the hook).
2. `Equals`, `GetHashCode` and `ToString` through it.
3. Internal members with `[InternalsVisibleTo]`.
4. Protected members later, if decided.

#### Where the code goes, and packaging (decided 2026-11-04)

The split follows the existing layering: Simulacra owns how a call is intercepted and routed, Doppelganger what a mock
does with it.

- **Simulacra (isolation projects):** the native profiler, the startup hook, self-attach and ReJIT (moved from the
  spike's `Doppelganger.Isolation`). A `SimulacrumHooks` entry point turns a hooked call into the same
  `IMethodInvocation` a generated override makes and runs it through the instance's `BehaviorPipeline`; for sealed
  classes the instance is found through a `ConditionalWeakTable`. Also: creating sealed class instances (run the chosen
  constructor, register the pipeline), and the fall-back-to-real primitive `invocation.CallOriginal()` (a base call for a
  subclass simulacrum, continuing into the original body for the hook). The Simulacra generator widens the shared
  `ClassMembers` rule and emits hook registrations instead of overrides for members that can't be overridden, plus the
  list of methods for the profiler to rewrite.
- **Doppelganger:** setup members for the newly mockable members, from the same shared `ClassMembers` rule, so both
  generators agree. Mock semantics stay in `MockCore` (loose / strict, `Equals` / `GetHashCode` / `ToString` calling the
  original unless set up). `Mock<T>` doesn't change. `StaticMock<T>` and the generated static class mocks are Doppelganger API
  over Simulacra's static interception, in the `Doppelganger.Isolation` assembly.
- **First step from the spike:** its hook dispatches straight into Doppelganger. Move it into Simulacra's pipeline, so
  `MockCore` sees a hooked call like any other, which keeps "no new API" true.
- **Opt-in marker:** both generators detect the package from one type in the Simulacra isolation assembly: Simulacra to
  generate hook registrations, Doppelganger to generate the extra setup members. Users never see it. As built, the type
  is `Simulacra.Isolation.SimulacrumHooks`, public but hidden from IntelliSense, rather than an internal attribute: the
  compiler only imports the public types of a referenced assembly, so a generator can't see an internal one. It is also
  the entry point the generated code calls. Since 2026-12-08 the type only says Simulacra.Isolation is there: proxies
  are isolated when the project also sets the MSBuild property `SimulacraIsolatedProxies`, which Doppelganger.Isolation's
  build targets do and Simulacra.Isolation's write into the assembly as `[AssemblyMetadata("Simulacra.Isolation.Proxies",
  "true")]` for the generators to read. Code under test that uses Simulacra.Isolation for attribute interception brings
  it to its test project transitively, and that alone must not change the project's class mocks.
- **Discoverability:** without the package, the Doppelganger analyzer reports its own error instead of a bare CS1061 when
  a non-virtual member is set up ("'Load' is not virtual. Reference Doppelganger.Isolation to set up non-virtual
  members."), and the same for a sealed class instead of `SIMULACRA003`.

**Packaging: split into `Simulacra.Isolation` and `Doppelganger.Isolation` (2026-11-08).** `Simulacra.Isolation` holds
the assembly, the native profilers under `runtimes/<rid>/native` and the startup-hook build targets (in `build` and
`buildTransitive`). `Doppelganger.Isolation` holds `StaticMock<T>` and depends on it with `PrivateAssets="none"`, so the
build targets flow on (a project reference's default leaves out build assets, `buildTransitive` included). Users still
add only `Doppelganger.Isolation`, and the docs and error messages keep naming it. `Doppelganger.Isolation` builds only
on `Simulacra.Isolation`'s public API, `Interception.Intercept` and `Interception.Failure`, which others can build on
too; the spike's constructor and instance replacement stays internal.

Until then it was one package, `Doppelganger.Isolation`, packing the Simulacra isolation assembly and the profilers
inside it. The comparison the split was decided from:

| | Together (before) | Split (now) |
|---|---|---|
| Packages | `Doppelganger.Isolation`, containing `Simulacra.Isolation.dll`, the native profilers under `runtimes/<rid>/native` and the build targets | `Simulacra.Isolation` (assembly, native profilers, startup-hook targets, marker) and a thin `Doppelganger.Isolation` that depends on it and adds the Doppelganger docs and messages |
| What users add | `Doppelganger.Isolation` | Still `Doppelganger.Isolation`; `Simulacra.Isolation` comes transitively |
| Plain Simulacra users | Can't use isolation without Doppelganger | Can add `Simulacra.Isolation` alone |
| Native binaries | Packed once, in `Doppelganger.Isolation` | Packed in `Simulacra.Isolation` only |
| Versioning | One version | Same version for both, like `Simulacra` / `Doppelganger` today |
| Build targets | One `.targets` | The startup hook moves to `Simulacra.Isolation`'s `buildTransitive`, so it still reaches a project that only references `Doppelganger.Isolation` |
| CI pack step | The per-RID profiler artifacts are packed into one package | The same artifacts go into `Simulacra.Isolation`; `Doppelganger.Isolation` is packed without native files |
| Cost | Nothing extra | A second package to publish and keep in sync; the opt-in marker must be in `Simulacra.Isolation` (already planned) |

The code layout is the same in both, so the split was only a packaging change.

---

## Still open

1. **`Equals`, `GetHashCode` and `ToString` setups.** No syntax yet: `IMockedMembers<T>` already has instance members
   with those names, which win over generated extension members. They keep the real implementation until then.
2. **Protected members.** Excluded today; awaiting Niklas's decision (see "Member rules" above).
3. **Constructor interception (`NextInstance`-style mocking of `new`).** A spike works, with one test, but there is no
   public API.
4. **Generic static classes under Isolation.** Members of generic classes, members inherited from generic bases and
   `StaticMock` of a constructed generic type work: the prologue passes the type's type arguments, as it does a generic
   method's, and a mock only answers its own instantiation. A generic static class (`static class Holder<T>`) still
   gets no generated mock class, and mocks created in generic code (`Mock<Repo<T>>`, `StaticMock<Defaults<T>>`) get no
   setup members.
