# Building USV Planner on Windows

USV Planner is the Roboteering fork of ArduPilot Mission Planner. Phase 1 builds
the unchanged Mission Planner application (apart from the items in
[HANDOVER.md](HANDOVER.md#differences-from-upstream)) as a portable Windows ZIP.

There are two ways to produce the ZIP. Both run the same script,
`Windows\build-portable.ps1`.

| | Local build | GitHub Release |
|---|---|---|
| Where | Any Windows 10/11 x64 PC | GitHub Actions `windows-latest` runner |
| Trigger | Run the script | Push a `usv-v*` tag, or run the workflow by hand |
| Result | `dist\USV-Planner-<label>-win-portable.zip` + `.sha256` | Release asset (tags) or workflow artifact (manual runs) |

## 1. One-time setup

1. **Windows 10 or 11, 64-bit**, with about 15 GB free disk space (source,
   NuGet packages and build output).
2. **Git for Windows**: <https://git-scm.com/download/win> (defaults are fine).
3. **Visual Studio 2022** (Community is enough):
   - Download from <https://visualstudio.microsoft.com/downloads/>.
   - In the Visual Studio Installer choose **More > Import configuration** and
     select `vs2022.vsconfig` from the repository root. It selects the .NET
     desktop workload, the .NET Framework 4.6.1 / 4.7.2 / 4.8 targeting packs,
     the .NET SDK and the other components the solution needs.
   - Visual Studio 2022 *Build Tools* with the same configuration also works;
     the script finds either through `vswhere`.
4. **Internet access** during the first build (NuGet packages and the
   `ExtLibs/mono` submodule are downloaded).

No other SDKs, installers or environment variables are needed.

## 2. Get the exact source

```bat
git clone https://github.com/roboteering-usv/USV-Planner.git
cd USV-Planner
git checkout <commit-or-tag>        :: e.g. usv-v0.1.0, as listed in BUILD-INFO.txt
git submodule update --init         :: the script also does this if it was skipped
```

## 3. Build and package

From a normal (not administrator) command prompt in the repository folder:

```bat
powershell -ExecutionPolicy Bypass -File Windows\build-portable.ps1
```

`-ExecutionPolicy Bypass` applies to this one command only; it does not change
the machine's policy. PowerShell 7 (`pwsh`) works too.

The script prints each step. The first build downloads all NuGet packages and
compiles about 90 projects, so expect it to take a while (typically well over
ten minutes); later builds are faster. When it finishes it shows:

```
ZIP    : ...\dist\USV-Planner-g<commit>-win-portable.zip
SHA256 : <hash>
Folder : ...\dist\USV-Planner-g<commit>-win-portable
```

Useful options:

| Option | Effect |
|---|---|
| `-Label usv-v0.1.0` | Name the package explicitly (default: the `usv-v*` tag on HEAD, else `g<commit>`) |
| `-OutputDir D:\builds` | Write the ZIP somewhere other than `dist\` |
| `-SkipBuild` | Re-package the existing `bin\Release\net461` without building |
| `-AllowDirty` | Allow uncommitted changes (test builds only; the package is marked `-dirty`) |
| `-ClearNuGetCache` | Clear NuGet caches first (CI does this) |
| `-Configuration Debug` | Debug build (output `bin\Debug\net461`) |

Building from Visual Studio also works (open `MissionPlanner.sln`, select
*Release*, **Build > Build Solution**); the output is `bin\Release\net461\`.
Run the script with `-SkipBuild` afterwards to package it.

### What the script does

1. Records the commit, branch, `usv-v*` tags and submodule revisions. It stops if
   tracked files have uncommitted changes, so a package always matches a commit.
2. Initialises submodules if needed.
3. Finds MSBuild with `vswhere` and runs the same command as upstream CI:
   `msbuild -v:m -restore -t:Build -p:Configuration=Release MissionPlanner.sln`.
4. Copies `bin\Release\net461` to a staging folder, removes duplicate plugin DLLs
   (same rule as upstream) and any leftovers from running the exe from `bin\`.
5. Adds `COPYING.txt`, `BUILD-INFO.txt` (source revision and toolchain),
   `THIRD-PARTY-FILES.csv` (every DLL/EXE/SYS with its version and copyright
   resource) and these notes (`USV-Planner-docs\`).
6. Zips the staging folder and writes a SHA-256 checksum.

## 4. Launch alongside the installed Mission Planner

1. If the ZIP was downloaded from GitHub, right-click it > **Properties** >
   tick **Unblock** > OK *before* extracting. (Otherwise Windows marks every
   extracted file as coming from the internet; plugins may then fail to load.)
2. Extract it to a user-writable folder of its own, e.g.
   `C:\USV-Planner\USV-Planner-usv-v0.1.0-win-portable\`. Do not extract into
   `C:\Program Files (x86)\Mission Planner\`.
3. Run `MissionPlanner.exe` from that folder. The binary is not code-signed, so
   SmartScreen may show "Windows protected your PC": choose **More info > Run anyway**.
4. To tell the two copies apart while both are open, use Task Manager >
   **Details** > right-click `MissionPlanner.exe` > **Open file location**.
   `BUILD-INFO.txt` next to the USV Planner exe names the source commit.

The installed Mission Planner is not modified. Both can be open at the same time;
read [SIDE-BY-SIDE.md](SIDE-BY-SIDE.md) for the settings, folders and network
ports they share.

## 5. Publishing a release from GitHub

1. Merge the work to the branch to release (normally `master`).
2. Create and push a tag:
   ```bat
   git tag -a usv-v0.1.0 -m "USV Planner Phase 1"
   git push origin usv-v0.1.0
   ```
3. The **USV Planner Windows Release** workflow builds the tag on
   `windows-latest` and publishes a GitHub Release named `USV Planner usv-v0.1.0`
   with the ZIP and `.sha256`. The release notes state the commit SHA. Tags such
   as `usv-v0.1.0-rc1` are published as pre-releases.
4. To build without releasing, open **Actions > USV Planner Windows Release >
   Run workflow**; the ZIP is attached to the run as an artifact for 30 days.

The repository's existing upstream workflows (`DotNet Build`, `Linux Build`,
`Android`, `Mac`) are unchanged and still run on pushes.

## Troubleshooting

| Symptom | Fix |
|---|---|
| `vswhere.exe not found` / `MSBuild was not found` | Install Visual Studio 2022 and import `vs2022.vsconfig` |
| Missing `ExtLibs\mono` files | `git submodule update --init` |
| `Tracked files have uncommitted changes` | Commit/stash, or add `-AllowDirty` for a throw-away test build |
| NuGet restore errors | Re-run with `-ClearNuGetCache`; check proxy/firewall access to nuget.org |
| Error `MSB3021`/files locked | Close any running `MissionPlanner.exe` started from `bin\` and rebuild |
| Plugins fail to load after extracting a downloaded ZIP | Unblock the ZIP before extracting (step 4.1) |
