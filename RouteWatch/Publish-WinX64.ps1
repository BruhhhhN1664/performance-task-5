# Run from the RouteWatch folder (the one containing RouteWatch.sln) on Windows x64.
dotnet restore RouteWatch.sln
dotnet test RouteWatch.sln
if ($LASTEXITCODE -ne 0) { Write-Error "Tests failed - fix before publishing."; exit 1 }
dotnet publish .\RouteWatch.Desktop\RouteWatch.Desktop.csproj -c Release -r win-x64 --self-contained true -o .\publish\win-x64
Get-ChildItem .\publish\win-x64 | Select-Object Name, Length | Format-Table
