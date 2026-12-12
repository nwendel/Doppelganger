# Simulacra.Isolation

[![CI](https://github.com/nwendel/Doppelganger/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/nwendel/Doppelganger/actions/workflows/ci.yml)

Intercepts calls of any method with a body, statics, non-virtual members and sealed classes included, through a profiler that attaches itself to the process. Used by [Doppelganger.Isolation](https://www.nuget.org/packages/Doppelganger.Isolation), which mocks statics and extension methods with it.

Reference the package, and methods that carry an attribute marked SimulacrumGenerator run through it from startup. Code can also intercept methods itself, with the Interception class. To have the generated simulacra simulate the non-virtual members of classes, and sealed classes, also set the MSBuild property `SimulacraIsolatedProxies` to `true` in the project that creates them (Doppelganger.Isolation sets it for you). It's a setting of its own so that a project that only gets the package through the code it references keeps its simulacra as they are. Its build targets add a startup hook to the app's runtimeconfig.json, so no environment variables are needed.

The profiler is a full CLR profiler, and a process can have only one: it can't run alongside another, such as an APM agent's, and it doesn't work with Native AOT.

Runs on win-x64, win-arm64, linux-x64, linux-arm64, linux-musl-x64, osx-x64 and osx-arm64.
