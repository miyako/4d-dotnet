# Support matrix

| Area | net8.0 | net10.0 | Requires MAUI workload | Evidence |
| --- | --- | --- | --- | --- |
| FourD.Core | Yes | Yes | No | unit tests |
| FourD.Offline | Yes | Yes | No | SQLite tests |
| FourD.CodeGen | netstandard2.0 analyzer | — | No | generator tests |
| FourD.CodeGen.Tool | Yes | — | No | CLI build |
| FourD.Maui | Yes | Yes | No (seams only) | build |
| FourD.Maui.Controls | Yes | Yes | No | build |
| FourD.Templates | template pack | — | app heads need workload | build |
| QMobile | Gated | Gated | No | capability tests |
| Real 4D Server verification | Pending | Pending | — | no licensed server |

## Validation limitations

All tests use an in-memory fake transport or local SQLite. No licensed 4D Server, MAUI workload,
device or QMobile runtime was available in this repository. Builds and tests therefore validate
SDK behavior and contract assumptions, not server/device compatibility.
