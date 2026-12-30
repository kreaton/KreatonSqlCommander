# Third-party notices

**Kreaton SQL Commander** is © 2026 Per Hejndorf and is licensed under the [MIT License](LICENSE), except where stated below. This file lists the third-party components and assets it uses, each under its own licence. Licence texts and copyright notices are kept by the upstream projects at the *Source* links; where a licence requires its notice to travel with binaries, the upstream package already carries it.

_Last reviewed: 2026-12-30. Versions are the ones resolved in this repository at that date; Dependabot keeps them current, so check the project files for the exact version of a given release._

## Libraries included in the application

| Library | Version | Licence | Source | Modified |
|---|---|---|---|---|
| AvalonEdit | 6.3.1.120 | MIT | [NuGet](https://www.nuget.org/packages/AvalonEdit/6.3.1.120) · [source](https://github.com/icsharpcode/AvalonEdit) | No |
| Markdig | 1.8.0 | BSD-2-Clause | [NuGet](https://www.nuget.org/packages/Markdig/1.8.0) · [source](https://github.com/xoofx/markdig) | No |
| Microsoft.Data.Sqlite, with Microsoft.Data.Sqlite.Core | 10.0.16 | MIT | [NuGet](https://www.nuget.org/packages/Microsoft.Data.Sqlite/10.0.16) · [source](https://github.com/dotnet/efcore) | No |
| SQLitePCLRaw (bundle, core, lib and provider e_sqlite3) | 2.1.14 | Apache-2.0 | [NuGet](https://www.nuget.org/packages/SQLitePCLRaw.bundle_e_sqlite3/2.1.14) · [source](https://github.com/ericsink/SQLitePCL.raw) | No |
| SQLite, through SQLitePCLRaw | as resolved | Public domain | [source](https://sqlite.org) | No |
| MySqlConnector | 2.6.2 | MIT | [NuGet](https://www.nuget.org/packages/MySqlConnector/2.6.2) · [source](https://github.com/mysql-net/MySqlConnector) | No |
| Microsoft.Extensions.Logging.Abstractions and Microsoft.Extensions.DependencyInjection.Abstractions, through MySqlConnector | 8.0.2 | MIT | [NuGet](https://www.nuget.org/packages/Microsoft.Extensions.Logging.Abstractions/8.0.2) · [source](https://github.com/dotnet/dotnet) | No |
| Velopack | 1.3.39-g8d2844f | MIT | [NuGet](https://www.nuget.org/packages/Velopack/1.3.39-g8d2844f) · [source](https://github.com/velopack/velopack) | No |

## Services

| Service | Notes |
|---|---|
| [Claude API](https://platform.claude.com) (Anthropic) | Optional. Used only with your own API key, under Anthropic's terms |

## Assets

| Asset | Licence | Notes |
|---|---|---|
| App icon (`src/KreatonSqlCommander/app.ico`, `app.png`) | MIT, as this repository | Made for this project |
| Toolbar icons (`src/KreatonSqlCommander/Controls/Icon.cs`) | MIT, as this repository | Drawn for this project |
| Buy Me a Coffee button (`src/KreatonSqlCommander/Assets/bmc-button.png`) | Buy Me a Coffee brand asset | Used as a link to the author's page |
| Screenshot (`images/screenshot.png`) | MIT, as this repository | Taken of the app itself |

## Runtime requirements, not included

| Component | Licence | Source |
|---|---|---|
| .NET 10 Desktop Runtime | MIT | [dotnet.microsoft.com](https://dotnet.microsoft.com/download/dotnet/10.0); the installer adds it when missing |

## Development tools, not included

| Tool | Licence | Used for |
|---|---|---|
| xUnit, Microsoft.NET.Test.Sdk | Apache-2.0 / MIT | The test project |
| vpk (Velopack CLI) | MIT | Packing releases |
