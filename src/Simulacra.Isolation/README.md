# Simulacra.Isolation

[![CI](https://github.com/nwendel/Doppelganger/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/nwendel/Doppelganger/actions/workflows/ci.yml)

Lets [Simulacra](https://www.nuget.org/packages/Simulacra) simulate the non-virtual members of classes, and sealed classes, through a profiler that attaches itself to the test process. Used by [Doppelganger.Isolation](https://www.nuget.org/packages/Doppelganger.Isolation), which also mocks statics and extension methods with it.

Reference the package, and the generated simulacra pick it up. Its build targets add a startup hook to the test project's runtimeconfig.json, so no environment variables or runsettings are needed.

Runs on win-x64, win-arm64, linux-x64, linux-arm64, linux-musl-x64, osx-x64 and osx-arm64.
