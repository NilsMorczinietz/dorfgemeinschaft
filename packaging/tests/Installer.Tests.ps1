#Requires -Version 5.1
# Tests for the pure helpers of the installer. No dependencies (runs on Windows PowerShell 5.1 and in CI):
#   powershell -NoProfile -ExecutionPolicy Bypass -File packaging\tests\Installer.Tests.ps1
# Exit code 0 = all passed.
Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'

$work = Join-Path ([System.IO.Path]::GetTempPath()) ('dorf-installer-tests-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
# Dot-sourcing binds the installer's parameters in this scope; only its functions run below.
. (Join-Path $PSScriptRoot '..\installer\Dorfgemeinschaft.Installer.ps1') -DataDirectory $work -Yes

$script:failures = 0
$script:count = 0

function Test([string] $Name, [scriptblock] $Body) {
    $script:count++
    try {
        & $Body
        Write-Host "  ok    $Name"
    }
    catch {
        $script:failures++
        Write-Host "  FAIL  $Name - $($_.Exception.Message)" -ForegroundColor Red
    }
}

function Assert-Equal($Expected, $Actual) {
    if ($Expected -is [array] -or $Actual -is [array]) {
        $e = @($Expected) -join '|'
        $a = @($Actual) -join '|'
        if ($e -cne $a) { throw "expected [$e], got [$a]" }
        return
    }
    if ($Expected -cne $Actual) { throw "expected [$Expected], got [$Actual]" }
}

function Assert-Throws([scriptblock] $Body) {
    $thrown = $false
    try { & $Body } catch { $thrown = $true }
    if (-not $thrown) { throw 'expected an exception' }
}

$crlf = "`r`n"

try {
    Write-Host 'Installer helpers'

    Test 'checksum lists accept the sha256sum format' {
        $list = Read-Sha256List @(
            (('a' * 64) + '  mscorlib.dll'),
            '',
            (('b' * 64) + ' *installer/Dorfgemeinschaft.Installer.ps1'))
        Assert-Equal @('mscorlib.dll', 'installer/Dorfgemeinschaft.Installer.ps1') @($list.Keys)
        Assert-Equal ('b' * 64) $list['installer/Dorfgemeinschaft.Installer.ps1']
    }

    Test 'checksum lists reject paths that leave the package' {
        Assert-Throws { Read-Sha256List @(('a' * 64) + '  ../winhttp.dll') }
        Assert-Throws { Read-Sha256List @(('a' * 64) + '  /etc/passwd') }
        Assert-Throws { Read-Sha256List @(('a' * 64) + '  plugin/./x.dll') }
    }

    Test 'checksum lists reject malformed lines' {
        Assert-Throws { Read-Sha256List @('abc  mscorlib.dll') }
        Assert-Throws { Read-Sha256List @(('A' * 64) + '  mscorlib.dll') }
        Assert-Throws { Read-Sha256List @(('a' * 64) + '  name with spaces.dll') }
    }

    Test 'Steam library folders are read from libraryfolders.vdf' {
        $vdf = "`"libraryfolders`"$crlf{$crlf`t`"0`"$crlf`t{$crlf`t`t`"path`"`t`t`"C:\\Program Files (x86)\\Steam`"$crlf`t`t`"label`"`t`t`"`"$crlf`t}$crlf`t`"1`"$crlf`t{$crlf`t`t`"path`"`t`t`"D:\\Spiele\\SteamLibrary`"$crlf`t}$crlf}$crlf"
        Assert-Equal @('C:\Program Files (x86)\Steam', 'D:\Spiele\SteamLibrary') (Get-SteamLibraryPath $vdf)
        Assert-Equal 0 @(Get-SteamLibraryPath '"libraryfolders" { }').Count
    }

    Test 'the install folder comes from the app manifest and must be a plain name' {
        Assert-Equal 'Dorfromantik' (Get-ManifestInstallDir "`"AppState`"$crlf{$crlf`t`"installdir`"`t`t`"Dorfromantik`"$crlf}")
        Assert-Equal $null (Get-ManifestInstallDir '"installdir" "..\..\Windows"')
        Assert-Equal $null (Get-ManifestInstallDir '"installdir" ".."')
        Assert-Equal $null (Get-ManifestInstallDir '"name" "Dorfromantik"')
    }

    Test 'Doorstop is pointed at the unstripped libraries, line endings kept' {
        $ini = "[General]${crlf}enabled = true${crlf}[UnityMono]${crlf}dll_search_path_override =${crlf}debug_enabled = false${crlf}"
        $patched = Set-DoorstopOverride $ini
        Assert-Equal "[General]${crlf}enabled = true${crlf}[UnityMono]${crlf}dll_search_path_override = BepInEx\unstripped_corlib${crlf}debug_enabled = false${crlf}" $patched
        Assert-Equal 'BepInEx\unstripped_corlib' (Get-DoorstopOverride $patched)
        Assert-Equal '' (Get-DoorstopOverride $ini)
        Assert-Equal $patched (Set-DoorstopOverride $patched)
        Assert-Equal "dll_search_path_override = BepInEx\unstripped_corlib`n" (Set-DoorstopOverride "dll_search_path_override = other`n")
    }

    Test 'Doorstop configuration without the entry is refused' {
        Assert-Throws { Set-DoorstopOverride "[General]${crlf}enabled = true${crlf}" }
    }

    Test 'HideManagerGameObject: new file matches tools/install-bepinex.sh' {
        Assert-Equal "[Chainloader]${crlf}${crlf}HideManagerGameObject = true${crlf}" (Set-HideManagerGameObject '')
    }

    Test 'HideManagerGameObject: existing value is switched on' {
        $cfg = "[Chainloader]${crlf}${crlf}## Hides the manager${crlf}# Default value: false${crlf}HideManagerGameObject = false${crlf}${crlf}[Logging]${crlf}"
        Assert-Equal ($cfg -replace 'HideManagerGameObject = false', 'HideManagerGameObject = true') (Set-HideManagerGameObject $cfg)
        Assert-Equal (Set-HideManagerGameObject $cfg) (Set-HideManagerGameObject (Set-HideManagerGameObject $cfg))
    }

    Test 'HideManagerGameObject: a file that is already right stays byte-identical' {
        $cfg = "[Caching]${crlf}${crlf}## Enable cache`n## Enabling this${crlf}[Chainloader]${crlf}HideManagerGameObject = true${crlf}"
        Assert-Equal $cfg (Set-HideManagerGameObject $cfg)
        Assert-Equal $cfg (Set-HideManagerGameObject ($cfg -replace '= true', '= false'))
    }

    Test 'HideManagerGameObject: added to an existing section or file' {
        Assert-Equal "[Logging]${crlf}x = 1${crlf}[Chainloader]${crlf}${crlf}HideManagerGameObject = true${crlf}y = 2${crlf}" (Set-HideManagerGameObject "[Logging]${crlf}x = 1${crlf}[Chainloader]${crlf}y = 2${crlf}")
        Assert-Equal "[Logging]${crlf}x = 1${crlf}${crlf}[Chainloader]${crlf}${crlf}HideManagerGameObject = true${crlf}" (Set-HideManagerGameObject "[Logging]${crlf}x = 1${crlf}")
        Assert-Equal "[Logging]`nx = 1`n`n[Chainloader]`n`nHideManagerGameObject = true`n" (Set-HideManagerGameObject "[Logging]`nx = 1`n")
        Assert-Equal "x = 1${crlf}${crlf}[Chainloader]${crlf}${crlf}HideManagerGameObject = true${crlf}" (Set-HideManagerGameObject 'x = 1')
        Assert-Equal "[Chainloader]${crlf}${crlf}HideManagerGameObject = true${crlf}" (Set-HideManagerGameObject '[Chainloader]')
    }

    Test 'archive entries must stay inside the known layout' {
        $allowed = @('BepInEx', 'winhttp.dll', 'doorstop_config.ini', '.doorstop_version', 'changelog.txt')
        Assert-Equal $true (Test-SafeArchiveEntry 'BepInEx/core/BepInEx.dll' $allowed)
        Assert-Equal $true (Test-SafeArchiveEntry 'BepInEx/' $allowed)
        Assert-Equal $true (Test-SafeArchiveEntry 'winhttp.dll' $allowed)
        Assert-Equal $false (Test-SafeArchiveEntry '../winhttp.dll' $allowed)
        Assert-Equal $false (Test-SafeArchiveEntry 'BepInEx/../../evil.dll' $allowed)
        Assert-Equal $false (Test-SafeArchiveEntry 'BepInEx\..\evil.dll' $allowed)
        Assert-Equal $false (Test-SafeArchiveEntry '/BepInEx/core/x.dll' $allowed)
        Assert-Equal $false (Test-SafeArchiveEntry 'C:/Windows/x.dll' $allowed)
        Assert-Equal $false (Test-SafeArchiveEntry 'Dorfromantik_Data/Managed/mscorlib.dll' $allowed)
        Assert-Equal $false (Test-SafeArchiveEntry '' $allowed)
    }

    Test 'versions are read with or without a commit suffix' {
        Assert-Equal ([version] '5.4.23.6') (ConvertTo-Version '5.4.23.6')
        Assert-Equal ([version] '5.4.23.6') (ConvertTo-Version '5.4.23.6+4865251c')
        Assert-Equal ([version] '0.1.0') (ConvertTo-Version '0.1.0')
        Assert-Equal $null (ConvertTo-Version 'unknown')
    }

    Test 'files are compared against their checksums' {
        $folder = Join-Path $work 'files'
        New-Item -ItemType Directory -Path (Join-Path $folder 'sub') -Force | Out-Null
        [System.IO.File]::WriteAllText((Join-Path $folder 'sub\a.txt'), 'abc')
        $hashes = [ordered]@{ 'sub/a.txt' = 'ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad' }
        Assert-Equal $true (Test-FilesMatch $folder $hashes)
        [System.IO.File]::WriteAllText((Join-Path $folder 'sub\a.txt'), 'abd')
        Assert-Equal $false (Test-FilesMatch $folder $hashes)
        Assert-Equal $false (Test-FilesMatch $folder ([ordered]@{ 'missing.txt' = 'ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad' }))
    }

    Test 'the install record survives a round trip' {
        $game = Join-Path $work 'game'
        Write-InstallRecord $game '0.1.0' $true $false
        $record = Read-InstallRecord $game
        Assert-Equal '0.1.0' $record['Version']
        Assert-Equal 'true' $record['BepInExInstalledByInstaller']
        Assert-Equal 'false' $record['Shortcuts']
        Assert-Equal 0 (Read-InstallRecord (Join-Path $work 'nothing')).Count
    }

    Test 'groups are saved on removal and restored once into an empty folder' {
        $game = Join-Path $work 'game-groups'
        $groups = Join-Path $game 'BepInEx\Dorfgemeinschaft\groups'
        New-Item -ItemType Directory -Path $groups -Force | Out-Null
        [System.IO.File]::WriteAllText((Join-Path $groups 'a.dgroup'), 'A')
        [System.IO.File]::WriteAllText((Join-Path $groups 'a.dgroup.bak'), 'old')
        Assert-Equal 1 (Save-Groups $game)
        Remove-Item -LiteralPath $groups -Recurse -Force
        Assert-Equal 1 (Restore-SavedGroups $game)
        Assert-Equal 'A' ([System.IO.File]::ReadAllText((Join-Path $groups 'a.dgroup')))
        Assert-Equal $false (Test-Path -LiteralPath (Get-SavedGroupsFolder))
        Assert-Equal 0 (Restore-SavedGroups $game)
    }

    Test 'saved groups never overwrite groups that are already there' {
        $game = Join-Path $work 'game-keep'
        $groups = Join-Path $game 'BepInEx\Dorfgemeinschaft\groups'
        New-Item -ItemType Directory -Path $groups -Force | Out-Null
        [System.IO.File]::WriteAllText((Join-Path $groups 'a.dgroup'), 'new')
        New-Item -ItemType Directory -Path (Get-SavedGroupsFolder) -Force | Out-Null
        [System.IO.File]::WriteAllText((Join-Path (Get-SavedGroupsFolder) 'a.dgroup'), 'old')
        Assert-Equal 0 (Restore-SavedGroups $game)
        Assert-Equal 'new' ([System.IO.File]::ReadAllText((Join-Path $groups 'a.dgroup')))
        Remove-Item -LiteralPath (Get-SavedGroupsFolder) -Recurse -Force
    }

    Test 'the multiplayer shortcut starts the game through Steam' {
        $link = Join-Path $work 'test.lnk'
        New-MultiplayerShortcut $link 'C:\Program Files (x86)\Steam\steam.exe' 'C:\Games\Dorfromantik'
        $shell = New-Object -ComObject WScript.Shell
        $shortcut = $shell.CreateShortcut($link)
        Assert-Equal 'C:\Program Files (x86)\Steam\steam.exe' $shortcut.TargetPath
        Assert-Equal '-applaunch 1455840 -dorf-multiplayer' $shortcut.Arguments
        Assert-Equal 'C:\Games\Dorfromantik\Dorfromantik.exe,0' $shortcut.IconLocation
        [void] [Runtime.InteropServices.Marshal]::ReleaseComObject($shell)
    }

    Test 'update requests: SemVer version, lower-case SHA-256, a URL of exactly that package' {
        $sha = 'ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad'
        $official = 'https://github.com/NilsMorczinietz/dorfgemeinschaft/releases/download/v0.2.0/Dorfgemeinschaft-0.2.0.zip'
        Assert-Equal '' (Test-UpdateRequest $official '0.2.0' $sha)
        Assert-Equal '' (Test-UpdateRequest 'http://127.0.0.1:8123/Dorfgemeinschaft-0.2.0-test.1.zip' '0.2.0-test.1' $sha)
        Assert-Equal 'version' (Test-UpdateRequest $official '0.2' $sha)
        Assert-Equal 'version' (Test-UpdateRequest $official '0.2.0+abc' $sha)
        Assert-Equal 'version' (Test-UpdateRequest $official "0.2.0`n" $sha)
        Assert-Equal 'version' (Test-UpdateRequest $official '00.2.0' $sha)
        Assert-Equal 'sha256' (Test-UpdateRequest $official '0.2.0' $sha.ToUpperInvariant())
        Assert-Equal 'sha256' (Test-UpdateRequest $official '0.2.0' $sha.Substring(1))
        Assert-Equal 'url' (Test-UpdateRequest ($official -replace '0\.2\.0\.zip$', '0.2.1.zip') '0.2.0' $sha)
        Assert-Equal 'url' (Test-UpdateRequest ($official -replace '^https', 'http') '0.2.0' $sha)
        Assert-Equal 'url' (Test-UpdateRequest 'http://127.0.0.2/Dorfgemeinschaft-0.2.0.zip' '0.2.0' $sha)
        Assert-Equal 'url' (Test-UpdateRequest 'file://C:/Dorfgemeinschaft-0.2.0.zip' '0.2.0' $sha)
        Assert-Equal 'url' (Test-UpdateRequest 'https://example.org/../Dorfgemeinschaft-0.2.0.zip?x' '0.2.0' $sha)
        Assert-Equal 'url' (Test-UpdateRequest 'https://example.org/a b/Dorfgemeinschaft-0.2.0.zip' '0.2.0' $sha)
        Assert-Equal 'url' (Test-UpdateRequest 'https://user@example.org/Dorfgemeinschaft-0.2.0.zip' '0.2.0' $sha)
        Assert-Equal 'url' (Test-UpdateRequest '' '0.2.0' $sha)
    }

    Test 'the installer copy finds its game folder' {
        Assert-Equal 'C:\Games\Dorfromantik' (Get-GameFromInstallerCopy 'C:\Games\Dorfromantik\BepInEx\plugins\Dorfgemeinschaft\installer')
        Assert-Equal 'C:\Games\Dorfromantik' (Get-GameFromInstallerCopy 'C:\Games\Dorfromantik\BepInEx\Plugins\Dorfgemeinschaft\installer\')
        Assert-Equal $null (Get-GameFromInstallerCopy 'C:\Users\x\Downloads\Dorfgemeinschaft-0.1.0\installer')
    }

    Test 'update packages are extracted only below their own folder' {
        $archive = Join-Path $work 'update.zip'
        $zip = [System.IO.Compression.ZipFile]::Open($archive, [System.IO.Compression.ZipArchiveMode]::Create)
        try {
            $entry = $zip.CreateEntry('Dorfgemeinschaft-0.2.0/installer/a.txt')
            $writer = New-Object System.IO.StreamWriter ($entry.Open())
            $writer.Write('a')
            $writer.Dispose()
        }
        finally {
            $zip.Dispose()
        }
        $stage = Join-Path $work 'update-stage'
        Expand-ArchiveSafely $archive $stage @('Dorfgemeinschaft-0.2.0') 'test'
        Assert-Equal 'a' ([System.IO.File]::ReadAllText((Join-Path $stage 'Dorfgemeinschaft-0.2.0\installer\a.txt')))
        Assert-Throws { Expand-ArchiveSafely $archive (Join-Path $work 'other-stage') @('Dorfgemeinschaft-0.2.1') 'test' }
        Assert-Equal $false (Test-Path -LiteralPath (Join-Path $work 'other-stage\Dorfgemeinschaft-0.2.0'))
    }

    $config = "`"UserLocalConfigStore`"`n{`n`t`"Software`"`n`t{`n`t`t`"Valve`"`n`t`t{`n`t`t`t`"Steam`"`n`t`t`t{`n" +
        "`t`t`t`t`"apps`"`n`t`t`t`t{`n`t`t`t`t`t`"1455840`"`n`t`t`t`t`t{`n`t`t`t`t`t`t`"LastPlayed`"`t`t`"1766000000`"`n" +
        "`t`t`t`t`t}`n`t`t`t`t`t`"620`"`n`t`t`t`t`t{`n`t`t`t`t`t`t`"LaunchOptions`"`t`t`"-novid -dorf-multiplayerx`"`n`t`t`t`t`t}`n" +
        "`t`t`t`t}`n`t`t`t}`n`t`t}`n`t}`n`t`"friends`"`n`t{`n`t`t`"name`"`t`t`"Mara \`"Big\`" \\ Tim`"`n`t}`n}`n"

    Test 'launch option is added to the game only, the rest stays byte for byte' {
        $changed = Edit-SteamLaunchOption $config '1455840' '-dorf-multiplayer'
        Assert-Equal '-dorf-multiplayer' (Get-SteamLaunchOptions $changed '1455840')
        Assert-Equal '-novid -dorf-multiplayerx' (Get-SteamLaunchOptions $changed '620')
        $line = "`t`t`t`t`t`t`"LaunchOptions`"`t`t`"-dorf-multiplayer`""
        Assert-Equal $config ($changed.Replace("$line`n", ''))
        Assert-Equal $changed (Edit-SteamLaunchOption $changed '1455840' '-dorf-multiplayer')
    }

    Test 'launch option goes after options the player has, and comes out again alone' {
        $own = Edit-SteamLaunchOption $config '620' '-dorf-multiplayer'
        Assert-Equal '-novid -dorf-multiplayerx -dorf-multiplayer' (Get-SteamLaunchOptions $own '620')
        $back = Edit-SteamLaunchOption $own '620' '-dorf-multiplayer' -Remove
        Assert-Equal $config $back
        Assert-Equal $config (Edit-SteamLaunchOption $config '620' '-dorf-multiplayer' -Remove)
    }

    Test 'launch option for a game Steam has no entry for yet' {
        $changed = Edit-SteamLaunchOption $config '999' '-dorf-multiplayer'
        Assert-Equal '-dorf-multiplayer' (Get-SteamLaunchOptions $changed '999')
        $bare = "`"UserLocalConfigStore`"`r`n{`r`n`t`"Software`" { `"Valve`" { `"Steam`" { } } }`r`n}`r`n"
        $created = Edit-SteamLaunchOption $bare '1455840' '-dorf-multiplayer'
        Assert-Equal '-dorf-multiplayer' (Get-SteamLaunchOptions $created '1455840')
        Assert-Equal $false ($created -match "[^`r]`n")
    }

    Test 'launch options keep quotes and backslashes of the player' {
        $quoted = $config.Replace('-novid -dorf-multiplayerx', '-path \"C:\\Spiele\"')
        Assert-Equal '-path "C:\Spiele"' (Get-SteamLaunchOptions $quoted '620')
        $changed = Edit-SteamLaunchOption $quoted '620' '-dorf-multiplayer'
        Assert-Equal '-path "C:\Spiele" -dorf-multiplayer' (Get-SteamLaunchOptions $changed '620')
        $tokens = Get-VdfTokens $changed
        Assert-Equal 'Mara "Big" \ Tim' ($tokens | Where-Object { $_.Value -like 'Mara*' } | ForEach-Object { $_.Value })
    }

    Test 'files that are not a Steam user configuration are left alone' {
        Assert-Equal $null (Edit-SteamLaunchOption '"UserLocalConfigStore" { "Software" { "Valve" {' '1455840' '-dorf-multiplayer')
        Assert-Equal $null (Edit-SteamLaunchOption '"something" { "else" "1" }' '1455840' '-dorf-multiplayer')
        Assert-Equal $null (Edit-SteamLaunchOption '"UserLocalConfigStore" { "Software" "x }' '1455840' '-dorf-multiplayer')
        Assert-Equal $null (Get-SteamLaunchOptions '' '1455840')
    }

    Test 'the most recent Steam user is found in loginusers.vdf' {
        $users = "`"users`"`n{`n`t`"76561198000000001`"`n`t{`n`t`t`"AccountName`"`t`t`"a`"`n`t`t`"MostRecent`"`t`t`"0`"`n`t}`n" +
            "`t`"76561198000000002`"`n`t{`n`t`t`"AccountName`"`t`t`"b`"`n`t`t`"MostRecent`"`t`t`"1`"`n`t}`n}`n"
        Assert-Equal '39734274' (Get-RecentSteamAccount $users)
        Assert-Equal $null (Get-RecentSteamAccount $users.Replace('"1"', '"0"'))
        Assert-Equal $null (Get-RecentSteamAccount $users.Replace('76561198000000002', '..\evil'))
    }

    Test 'Copy-Tree merges into an existing folder' {
        $source = Join-Path $work 'copy-src'
        $target = Join-Path $work 'copy-dst'
        New-Item -ItemType Directory -Path (Join-Path $source 'BepInEx\core') -Force | Out-Null
        New-Item -ItemType Directory -Path (Join-Path $target 'BepInEx\plugins') -Force | Out-Null
        [System.IO.File]::WriteAllText((Join-Path $source 'BepInEx\core\a.dll'), 'a')
        [System.IO.File]::WriteAllText((Join-Path $target 'BepInEx\plugins\keep.dll'), 'k')
        Copy-Tree $source $target
        Assert-Equal 'a' ([System.IO.File]::ReadAllText((Join-Path $target 'BepInEx\core\a.dll')))
        Assert-Equal 'k' ([System.IO.File]::ReadAllText((Join-Path $target 'BepInEx\plugins\keep.dll')))
        Assert-Equal $false (Test-Path -LiteralPath (Join-Path $target 'BepInEx\BepInEx'))
    }
}
finally {
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host ''
if ($script:failures -gt 0) {
    Write-Host "$($script:failures) of $($script:count) tests failed." -ForegroundColor Red
    exit 1
}
Write-Host "All $($script:count) tests passed." -ForegroundColor Green
exit 0
