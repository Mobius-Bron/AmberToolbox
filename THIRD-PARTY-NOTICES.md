# Runtime dependencies

AmberToolbox source files are made available under MPL-2.0. The source tree accompanying this local distribution contains the corresponding source. Preserve the license, notices and source access when redistributing binaries.

| Package | Version | License | Source |
| --- | --- | --- | --- |
| System.Management | 10.0.6 | MIT | [NuGet](https://www.nuget.org/packages/System.Management/10.0.6) |
| System.CodeDom | 10.0.6 | MIT | [NuGet](https://www.nuget.org/packages/System.CodeDom/10.0.6) |

The [MIT notice](notices/dotnet-MIT.txt) and the [upstream third-party notices](notices/dotnet-third-party.txt) accompany both packages. The MSTest tools are build-time dependencies only.

The self-contained build also includes Microsoft.NETCore.App.Runtime.win-x64 and Microsoft.WindowsDesktop.App.Runtime.win-x64 10.0.16. See the [core license](notices/core-runtime-license.txt), [core notices](notices/core-runtime-third-party.txt) and [desktop license](notices/windowsdesktop-runtime-license.txt). Update notices when changing the runtime version. The framework-dependent build uses the separately installed desktop runtime.

NVIDIA CUDA and NVML libraries, Windows APIs, Ollama and external WMI sensor providers are optional system interfaces or separate components. They are not bundled.
