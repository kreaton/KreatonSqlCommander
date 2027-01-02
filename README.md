# SqlDb Commander

[![Release](https://img.shields.io/github/v/release/kreaton/SqlDbCommander)](https://github.com/kreaton/SqlDbCommander/releases/latest)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)
![Windows](https://img.shields.io/badge/platform-Windows-lightgrey)
![.NET 10](https://img.shields.io/badge/.NET-10-lightgrey)
![WPF](https://img.shields.io/badge/UI-WPF-lightgrey)
[![GitHub stars](https://img.shields.io/github/stars/kreaton/SqlDbCommander?style=flat&logo=github&color=yellow)](https://github.com/kreaton/SqlDbCommander/stargazers)

⭐ If SqlDb Commander earns a place on your machine, [star it on GitHub](https://github.com/kreaton/SqlDbCommander). It's free, made by one developer, and stars are how other people find it. I'd also be grateful if you <a href="https://www.buymeacoffee.com/phejndorf"><img src="https://img.shields.io/badge/buy%20me%20a%20coffee-FFDD00?style=flat&logo=buymeacoffee&logoColor=black" alt="buy me a coffee ☕" align="top"></a> to show your appreciation.

⬇️ **[Download the installer](https://github.com/kreaton/SqlDbCommander/releases/latest/download/SqlDbCommander-win-Setup.exe)** · [How to install](#install)

![SqlDb Commander with the explorer on the left, a query on the sample database and its result](images/screenshot.png)

**A SQL IDE for SQLite and MariaDB, for Windows.**

Write queries with suggestions that know your tables, build them by dragging, edit data in a grid, import CSV files as new tables and export results to Excel, JSON and more. With your own API key, Claude can write, explain and repair SQL for your database.

## Install

**[Download the installer](https://github.com/kreaton/SqlDbCommander/releases/latest/download/SqlDbCommander-win-Setup.exe)** and run it. If your PC doesn't have the .NET 10 Desktop Runtime yet, the installer adds it.

The installer isn't code-signed and not many people have downloaded it yet, so expect warnings along the way.

The [illustrated install guide](https://kreaton.github.io/WindowsApps/#install) shows each step, and also covers [other blockers](https://kreaton.github.io/WindowsApps/#blocked) such as Smart App Control, antivirus and work PCs.

**You only need to install it once: the app updates itself.** It checks for a newer version each time it starts, downloads it in the background and installs it when you close the app.

**Coming from Kreaton SQL Commander?** That is what SqlDb Commander was called up to version 1.0.4. An installed Kreaton SQL Commander updates itself to SqlDb Commander, and keeps its settings, connections, saved passwords and history. Old links to `github.com/kreaton/KreatonSqlCommander` lead here.

## What it does

- **Explorer** with databases, tables, columns, indexes, views, triggers, routines and events. Scripting, drop and refresh on right-click.
- **Query tabs**, each with its own connection, so transactions and temporary tables stay in the tab. Run all, the selection or one statement. Several results, messages, stop, query plan, history.
- **Suggestions** for tables, columns through aliases, CTEs, functions and keywords. `JOIN` offers related tables with a finished `ON`.
- **Claude**: ask, explain, repair, speed up, or continue the SQL at the caret. Needs your own API key.
- **Query builder** with drag and drop joins, filters, totals and sorting.
- **Data editor** with filter, paging, preview of the SQL and saving in one transaction.
- **CSV import** as a new table with type detection, and **export** of selected cells or all rows to CSV, TSV, Excel, JSON, SQL, Markdown, HTML and XML.
- **Help** for each dialect. `F1` looks up the word at the caret.

Start with **File > Create sample database**. Everything under **Samples** and in the help uses it.

## Keyboard shortcuts

| Key | Action |
| --- | --- |
| F5 | Run the selection, or the whole script |
| Ctrl+Enter | Run the statement at the caret |
| Shift+F5 | Stop |
| Ctrl+L | Show the query plan |
| Ctrl+Space | Suggestions |
| Ctrl+Alt+Space | Let Claude continue the SQL at the caret |
| F1 | Help for the word at the caret |
| Ctrl+/ | Comment lines on or off |
| Ctrl+Shift+U | Keywords in upper case |
| Ctrl+F, F3 | Find in the editor, find the next |
| Ctrl+N, Ctrl+O, Ctrl+S, Ctrl+W | New, open, save, close the tab |
| Ctrl+Shift+Q | Query builder |
| Ctrl+E | Export the result |
| Ctrl+Shift+S | Save changes in the data editor |
| Alt+1, Alt+2, Alt+3 | Explorer, help, Claude |

## Good to know

- Settings, connections and history are in `%APPDATA%\Kreaton\SqlCommander`. Passwords and the API key are encrypted with Windows DPAPI for your user. The history holds the text of your queries as plain text and can be turned off in Settings.
- Claude gets your question, the SQL you ask about, error messages, and names and types from the current database. It never gets rows from your tables, but values you have written in the SQL itself are part of it. Nothing from Claude is run automatically.
- The network traffic is to the servers you connect to, to Claude's API when you use it, and the update check against this repository's releases.
- Make a backup before you change a database that matters. The program is new.
- An export holds the rows that were read, up to the row limit in Settings.
- Not included: a graphical table designer (**New table** opens a `CREATE TABLE` template), and SSH tunnels to MariaDB.
- The version is shown in **About**, with the build time and commit.

## Credits

Made by Per Hejndorf, with Claude (Anthropic). **About** lists the libraries too.

- [AvalonEdit](https://github.com/icsharpcode/AvalonEdit) (MIT), the SQL editor
- [Markdig](https://github.com/xoofx/markdig) (BSD-2-Clause), for the help pages
- [Microsoft.Data.Sqlite](https://learn.microsoft.com/dotnet/standard/data/sqlite/) and [MySqlConnector](https://mysqlconnector.net) (MIT), for the databases
- [Velopack](https://velopack.io) (MIT), for installs and updates

© 2026 Per Hejndorf

---

## For developers

The app is built with WPF on .NET 10. Installs and updates use Velopack.

| Folder | What's there |
|---|---|
| `src/SqlDbCommander.Core` | Connections, schema, script splitter, suggestions, editor SQL, query builder, CSV, export, Claude client. No UI |
| `src/SqlDbCommander` | The WPF program: `Views`, `Controls`, `Themes`, and settings and connections in `Services` |
| `src/SqlDbCommander/Help` | Help pages. Add an `.md` file to `sqlite`, `mariadb` or `general` and it appears in the program |
| `src/SqlDbCommander/Samples` | Sample SQL for the Samples menu. Files need a two-digit number in front |
| `src/SqlDbCommander/BuildInfo`, `Updater`, `Program` | Version stamping, background updates and Velopack's start-up hook |
| `tests/SqlDbCommander.Tests` | xUnit tests, including every sample and every SQL block in the help |

### Build and run

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). You can also open `SqlDbCommander.slnx` in a Visual Studio version that supports .NET 10, or in Rider.

```powershell
dotnet build SqlDbCommander.slnx
```

```powershell
dotnet run --project src/SqlDbCommander
```

### Test

```powershell
dotnet test tests/SqlDbCommander.Tests
```

The MariaDB tests run only when a server is given, as `host;port;user;password`. They create and delete the database `kreaton_sample` on it, so use a test server:

```powershell
$env:KREATON_TEST_MARIADB = "127.0.0.1;3307;user;password"
```

### Releases

Every push to `main` runs the tests, also against a MariaDB server (`.github/workflows/mariadb-tests.yml`), and, if they pass, builds and publishes the next version as a GitHub release (`.github/workflows/release.yml`, which runs `src/SqlDbCommander/BuildRelease.ps1` with [Velopack](https://velopack.io)). To push without releasing, add `[skip ci]` to the commit message. To build an installer locally without publishing, run `src\SqlDbCommander\BuildRelease.ps1 -LocalOnly`. It needs the vpk tool at the same version as the Velopack package:

```powershell
dotnet tool install -g vpk --version 1.3.39-g8d2844f
```

The repository must stay public, because the update check reads its releases without logging in.

### Versioning

Major.Minor is set by hand in [`Directory.Build.props`](Directory.Build.props). `BuildRelease.ps1` continues the patch number from the latest GitHub release with that Major.Minor; local builds are x.y.0. The .NET SDK adds the git commit, and `Directory.Build.props` stamps the build time.

## Changelog

See [CHANGELOG.md](https://github.com/kreaton/SqlDbCommander/blob/changelog/CHANGELOG.md) for what changed in each release. It is rebuilt from the commit history after every release (`.github/workflows/changelog.yml`).

## License & Authorship

This project is distributed under the terms of the [MIT License](LICENSE).

**AI authorship note:** Most of the source code in this repository was generated with AI coding agents (Claude Code), under my direction and review. Purely AI-generated material may not be eligible for copyright protection in some jurisdictions. To the extent any part of this project is protected by copyright, it is licensed under the MIT License, and the license's warranty and liability disclaimers apply to the project as a whole.

<!-- notices:start -->
### Independent development

SqlDb Commander is an independent, personal project developed by Per Hejndorf. It is not affiliated with, endorsed by or sponsored by MariaDB, the SQLite project, Anthropic, Microsoft or any other rights holder. Product names and logos are trademarks of their respective owners and are used only to identify the services and tools the project works with.

### Third-party notices and asset provenance

[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) lists every third-party library the project uses, with version, licence, source and whether it was modified. It also records where the icon and images came from and how they are licensed.
<!-- notices:end -->
