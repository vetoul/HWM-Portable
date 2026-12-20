# Build and test HWM Portable

Start from a clean checkout on Windows x64. Install the .NET 10 SDK and Python 3. Use Windows PowerShell 5.1 for the script tests and packaging. The commands below run from the repository root.

```powershell
dotnet test Hwm.slnx -c Release
.\tests\VirtualMachine.Tests.ps1
.\tests\Import.Tests.ps1
python -B tests/test_policy.py
dotnet list Hwm.slnx package --vulnerable --include-transitive
.\scripts\Package.ps1
```

Use `dotnet run --project src/Hwm` to check the workstation UI during development. Package before testing guest setup or service installation.

## Check a release candidate

1. Build from a clean checkout or a Git archive. The package script reads the version in `Directory.Build.props`, checks it against the executable and emits a self-contained Windows x64 ZIP plus a `.sha256` file in `artifacts`. The staging directory can contain unrelated files. Only distribute the explicit archive.
2. Compare the checksum, then extract to a fresh folder. Open the app on a PC without developer tools. Check the displayed version and verify memory, networks, storage and Hyper-V against Windows.
3. Check the read-only CLI. From the extracted folder run `.\Hwm.exe --check | ConvertFrom-Json`. An optional absolute folder argument checks storage. Read `Status` for Hyper-V readiness. A folder error exits with code 1. This summary omits adapter names and paths.
4. Follow the [hardware checklist](PILOT.md#repeat-the-checks) with disposable guests. Verify lighting with and without an installed provider. Record which actions ran against the candidate and which observations came from earlier versions.
5. Confirm the archive contains no pairing files, VM data, user profiles or debug symbols. Inspect release images and media metadata. Download every asset from the public release and compare it with the reviewed copy.

## Updating a release

Update the version, download links, packaged start guide and release notes together. When changing runtime or dependency versions, verify the licenses and notices in the ZIP. The SSH.NET license in this repository comes from the source revision recorded by its NuGet package.

An installer refresh requires independent review of the publisher’s checksum, byte length, download location and actual installation. Retest the disk boot and guest integration. Keep the last tested media identified in the [results](PILOT.md).

Keep commits focused. Explain what changed, why it matters and how to verify it. Use synthetic data in tests and documentation. Do not publish diagnostic dumps, credentials, machine-specific details, screenshots of real settings or private code.
