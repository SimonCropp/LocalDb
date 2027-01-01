# Puts every file LocalDB opens on a volume with a physical sector size of 4 KB, the largest
# SQL Server supports. For a GitHub Actions job on a hosted Windows runner, before LocalDB is used.
#
# The volume is on a VHDX, whose physical sector size is 4 KB whatever the disk under it reports.
# It gets:
#  * the LocalDB install folder, which holds mssqlsystemresource next to sqlservr.exe. A volume is
#    mounted at that folder, so the paths LocalDB has registered stay the same.
#  * the instance folder (master, msdb, tempdb, error logs), through a junction, since LocalDB
#    derives it from LOCALAPPDATA.
#  * the data folder, through LocalDBData.
#  * the temp folder, through TEMP and TMP, for the databases tests put there themselves.
$ErrorActionPreference = 'Stop'

if ($env:GITHUB_ACTIONS -ne 'true') {
    throw 'This moves the LocalDB install and every instance, and is only for a GitHub Actions job.'
}

# C: holds Program Files, LOCALAPPDATA and TEMP, where these files would otherwise be
fsutil fsinfo sectorinfo C:

# The newest installed version, which is the one the LocalDb package uses
$versions = 'HKLM:\SOFTWARE\Microsoft\Microsoft SQL Server Local DB\Installed Versions'
$latest = Get-ChildItem $versions |
    Sort-Object { [version] $_.PSChildName } |
    Select-Object -Last 1
$install = Split-Path (Split-Path $latest.GetValue('InstanceAPIPath'))
"LocalDB $($latest.PSChildName) is installed in $install"

# Nothing may hold LocalDB files while they move
Get-Process sqlservr -ErrorAction SilentlyContinue |
    Stop-Process -Force -PassThru |
    Wait-Process

# A volume can only be mounted at an empty folder, so the install moves aside first
$original = "$install.original"
Move-Item $install $original
New-Item -ItemType Directory $install | Out-Null

$vhd = Join-Path $env:RUNNER_TEMP 'localdb.vhdx'
$script = Join-Path $env:RUNNER_TEMP 'localdb-diskpart.txt'
Set-Content $script @(
    "create vdisk file=`"$vhd`" maximum=20480 type=expandable",
    "select vdisk file=`"$vhd`"",
    'attach vdisk',
    'create partition primary size=1024',
    'format fs=ntfs quick label=LocalDbInstall',
    'assign letter=K',
    "assign mount=`"$install`"",
    'create partition primary',
    'format fs=ntfs quick label=LocalDb',
    'assign letter=L'
)
diskpart /s $script
if ($LASTEXITCODE -ne 0) { throw "diskpart failed: $LASTEXITCODE" }
fsutil fsinfo sectorinfo K:
fsutil fsinfo sectorinfo L:

# A new volume's root only grants non-admin tokens limited rights. sqlservr runs with one, and
# needs to read the install (as Program Files lets Users) and write the instance and data files
# (it fails to open master.mdf with OS error 5 otherwise)
icacls K:\ /grant '*S-1-5-32-545:(OI)(CI)RX'
if ($LASTEXITCODE -ne 0) { throw "icacls failed: $LASTEXITCODE" }
icacls L:\ /grant '*S-1-1-0:(OI)(CI)F'
if ($LASTEXITCODE -ne 0) { throw "icacls failed: $LASTEXITCODE" }

Copy-Item (Join-Path $original '*') $install -Recurse
# Had the mount not taken, the copy would have landed back on C:
if (-not (Test-Path 'K:\Binn\sqlservr.exe')) {
    throw 'The LocalDB install is not on the VHDX'
}

$instances = Join-Path $env:LOCALAPPDATA 'Microsoft\Microsoft SQL Server Local DB\Instances'
$target = 'L:\Instances'
New-Item -ItemType Directory -Force $target | Out-Null
if (Test-Path $instances) {
    Copy-Item (Join-Path $instances '*') $target -Recurse -Force
    Remove-Item $instances -Recurse -Force
}
New-Item -ItemType Directory -Force (Split-Path $instances) | Out-Null
New-Item -ItemType Junction -Path $instances -Target $target | Out-Null

# For the steps after this one. .NET reads TMP before TEMP
New-Item -ItemType Directory -Force 'L:\LocalDb', 'L:\Temp' | Out-Null
'LocalDBData=L:\LocalDb', 'TEMP=L:\Temp', 'TMP=L:\Temp' >> $env:GITHUB_ENV
