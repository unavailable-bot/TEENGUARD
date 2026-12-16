$ErrorActionPreference = "Stop"

# Verify administrator privileges.

$identity = [System.Security.Principal.WindowsIdentity]::GetCurrent()

$principal = [System.Security.Principal.WindowsPrincipal]::new(
    $identity
)

if (-not $principal.IsInRole(
    [System.Security.Principal.WindowsBuiltInRole]::Administrator))
{
    throw "Run Windows PowerShell as administrator."
}

# ==================== PATHS ====================

$common = [Environment]::GetFolderPath(
    [Environment+SpecialFolder]::CommonApplicationData
)

$local = [Environment]::GetFolderPath(
    [Environment+SpecialFolder]::LocalApplicationData
)

$root = Join-Path $common "TeenGuard Data"

$primary = Join-Path $root "Backups"

$secondary = Join-Path $common "TeenGuard Recovery"

$oldRoot = Join-Path $local "TeenGuard\InstalledAdminLab"

$oldBackups = Join-Path $oldRoot "Backups"

$oldSettings = Join-Path $oldRoot `
    "Development\backup-settings.json"

# ==================== MIGRATION SOURCE ====================

if ((Test-Path -LiteralPath $root) -or
    (Test-Path -LiteralPath $secondary))
{
    throw "Destination already exists. Migration cancelled."
}

$backup = Get-ChildItem `
    -LiteralPath $oldBackups `
    -Filter "teenguard-backup-*.db" `
    -File |
    Sort-Object LastWriteTime -Descending |
    Select-Object -First 1

if ($null -eq $backup)
{
    throw "No source backup found. Migration cancelled."
}

Write-Host "Selected source backup:"
Write-Host $backup.FullName
Write-Host $backup.LastWriteTime

$confirmation = Read-Host "Is this the correct backup? Type YES"

if ($confirmation -cne "YES")
{
    throw "Migration cancelled."
}

# ==================== ACL ====================

function New-ProtectedDirectory([string]$path)
{
    if (Test-Path -LiteralPath $path)
    {
        throw "Directory already exists: $path"
    }

    $acl = [System.Security.AccessControl.DirectorySecurity]::new()

    $acl.SetAccessRuleProtection($true, $false)

    $inheritance =
        [System.Security.AccessControl.InheritanceFlags]::ContainerInherit `
        -bor
        [System.Security.AccessControl.InheritanceFlags]::ObjectInherit

    $propagation =
        [System.Security.AccessControl.PropagationFlags]::None

    $allow =
        [System.Security.AccessControl.AccessControlType]::Allow

    $admins =
        [System.Security.Principal.SecurityIdentifier]::new(
            "S-1-5-32-544"
        )

    $system =
        [System.Security.Principal.SecurityIdentifier]::new(
            "S-1-5-18"
        )

    $service =
        [System.Security.Principal.SecurityIdentifier]::new(
            "S-1-5-19"
        )

    $acl.SetOwner($admins)

    foreach ($sid in @($admins, $system))
    {
        $rule =
            [System.Security.AccessControl.FileSystemAccessRule]::new(
                $sid,
                [System.Security.AccessControl.FileSystemRights]::FullControl,
                $inheritance,
                $propagation,
                $allow
            )

        $acl.AddAccessRule($rule)
    }

    $serviceRule =
        [System.Security.AccessControl.FileSystemAccessRule]::new(
            $service,
            [System.Security.AccessControl.FileSystemRights]::Modify,
            $inheritance,
            $propagation,
            $allow
        )

    $acl.AddAccessRule($serviceRule)

    [System.IO.Directory]::CreateDirectory(
        $path,
        $acl
    ) | Out-Null
}

# ==================== COPY ====================

function Copy-NewFile(
    [string]$source,
    [string]$destination)
{
    $inputStream = [System.IO.File]::OpenRead($source)

    try
    {
        $outputStream = [System.IO.File]::Open(
            $destination,
            [System.IO.FileMode]::CreateNew,
            [System.IO.FileAccess]::Write,
            [System.IO.FileShare]::None
        )

        try
        {
            $inputStream.CopyTo($outputStream)

            $outputStream.Flush($true)
        }
        finally
        {
            $outputStream.Dispose()
        }
    }
    finally
    {
        $inputStream.Dispose()
    }
}

New-ProtectedDirectory $root

New-ProtectedDirectory $secondary

[System.IO.Directory]::CreateDirectory(
    $primary
) | Out-Null

Copy-NewFile `
    $backup.FullName `
    (Join-Path $root "teenguard.db")

Copy-NewFile `
    $backup.FullName `
    (Join-Path $primary $backup.Name)

Copy-NewFile `
    $backup.FullName `
    (Join-Path $secondary $backup.Name)

if (Test-Path -LiteralPath $oldSettings)
{
    Copy-NewFile `
        $oldSettings `
        (Join-Path $root "backup-settings.json")
}

# Harmless files for permission testing.

Set-Content `
    -LiteralPath (Join-Path $root "acl-test.txt") `
    -Value "ACL TEST"

Set-Content `
    -LiteralPath (Join-Path $secondary "acl-test.txt") `
    -Value "ACL TEST"

Write-Host ""
Write-Host "Storage initialized."
Write-Host "Original data preserved."
Write-Host ""

icacls.exe $root

icacls.exe (Join-Path $root "teenguard.db")

icacls.exe $primary

icacls.exe $secondary