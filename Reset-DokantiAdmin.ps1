$ErrorActionPreference = 'Stop'
$project = (Get-Location).Path
$accounts = Join-Path $project 'App_Data\accounts.json'
if (-not (Test-Path -LiteralPath (Join-Path $project 'Dokanti.csproj'))) {
    throw 'Open PowerShell inside the Dokanti project folder, then run this file again.'
}
if (-not (Test-Path -LiteralPath $accounts -PathType Leaf)) {
    throw 'App_Data\accounts.json was not found. No data was changed.'
}
if (Get-Process -Name Dokanti -ErrorAction SilentlyContinue) {
    throw 'Dokanti is still running. Stop it with Ctrl+C in its terminal or Stop Debugging in Visual Studio, then run this file again.'
}
$listener = Get-NetTCPConnection -LocalPort 5180 -State Listen -ErrorAction SilentlyContinue
if ($listener) { throw 'Port 5180 is still in use. Stop the running server before resetting the password.' }
Write-Host 'Dokanti - Reset admin password' -ForegroundColor Cyan
$first = Read-Host 'Enter NEW admin password (12-128 characters)' -AsSecureString
$second = Read-Host 'Confirm NEW admin password' -AsSecureString
$p1 = [System.Net.NetworkCredential]::new('', $first).Password
$p2 = [System.Net.NetworkCredential]::new('', $second).Password
if ($p1.Length -lt 12 -or $p1.Length -gt 128 -or [string]::IsNullOrWhiteSpace($p1)) { throw 'Password must be 12-128 characters and not blank.' }
if ($p1 -cne $p2) { throw 'Passwords do not match. Run this file again.' }
$temp = Join-Path ([System.IO.Path]::GetTempPath()) ('DokantiReset-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $temp
try {
    @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup>
    <FrameworkReference Include="Microsoft.AspNetCore.App" />
  </ItemGroup>
</Project>
'@ | Set-Content -LiteralPath (Join-Path $temp 'Reset.csproj') -Encoding UTF8
    @'
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Identity;

if (args.Length != 1) throw new ArgumentException("Expected accounts file path.");
var path = Path.GetFullPath(args[0]);
var password = Environment.GetEnvironmentVariable("DOKANTI_ONE_TIME_RESET_PASSWORD");
if (password is null || password.Length < 12 || password.Length > 128 || string.IsNullOrWhiteSpace(password))
    throw new InvalidOperationException("Invalid password.");
var accounts = JsonNode.Parse(File.ReadAllText(path)) as JsonArray
    ?? throw new InvalidDataException("Invalid accounts file.");
var admins = accounts.OfType<JsonObject>().Where(a =>
    a["username"]?.GetValue<string>() == "admin" && a["role"]?.GetValue<string>() == "Admin").ToArray();
if (admins.Length != 1) throw new InvalidDataException("Expected exactly one admin account. No changes made.");
var admin = admins[0];
if (admin["enabled"]?.GetValue<bool>() != true) throw new InvalidOperationException("Admin account is disabled; no changes made.");
var hasher = new PasswordHasher<object>();
var user = new object();
var hash = hasher.HashPassword(user, password);
if (hasher.VerifyHashedPassword(user, hash, password) == PasswordVerificationResult.Failed)
    throw new InvalidOperationException("Password hash verification failed.");
admin["hash"] = hash;
admin["stamp"] = Guid.NewGuid().ToString("N");
var suffix = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..8];
var backup = path + ".backup-" + suffix;
var tmp = path + ".reset-" + suffix + ".tmp";
File.Copy(path, backup, false);
try {
    File.WriteAllText(tmp, accounts.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    File.Move(tmp, path, true);
} finally { if (File.Exists(tmp)) File.Delete(tmp); }
Console.WriteLine("Admin password reset successfully.");
Console.WriteLine("Backup: " + backup);
'@ | Set-Content -LiteralPath (Join-Path $temp 'Program.cs') -Encoding UTF8
    $env:DOKANTI_ONE_TIME_RESET_PASSWORD = $p1
    & dotnet run --project (Join-Path $temp 'Reset.csproj') -- $accounts
    if ($LASTEXITCODE -ne 0) { throw 'Password reset did not complete. Check the error above.' }
} finally {
    Remove-Item Env:DOKANTI_ONE_TIME_RESET_PASSWORD -ErrorAction SilentlyContinue
    $p1 = $null; $p2 = $null
    $first.Dispose(); $second.Dispose()
    Remove-Item -LiteralPath $temp -Recurse -Force -ErrorAction SilentlyContinue
}
Remove-Item Env:DOKANTI_RESET_ADMIN -ErrorAction SilentlyContinue
Remove-Item Env:Dokanti__AdminPassword -ErrorAction SilentlyContinue
Write-Host 'Username: admin' -ForegroundColor Green
Write-Host 'Starting Dokanti at http://localhost:5180 ...' -ForegroundColor Green
& dotnet run --urls http://localhost:5180
