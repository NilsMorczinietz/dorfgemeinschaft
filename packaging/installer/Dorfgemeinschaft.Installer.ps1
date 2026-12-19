#Requires -Version 5.1
<#
.SYNOPSIS
    Installs or removes Dorfgemeinschaft, the unofficial co-op multiplayer mod for Dorfromantik.

.DESCRIPTION
    Install:
      1. Verifies this package against SHA256SUMS.txt.
      2. Finds the game through Steam (or -GamePath) and checks that it is closed and built with the
         Unity version the mod is made for.
      3. Installs BepInEx 5 (pinned release from GitHub, SHA-256 checked) unless it is already there.
      4. Provides the unstripped .NET core libraries BepInEx needs on this game. They belong to Unity
         and may not be redistributed, so they are taken from an installed Unity editor of the same
         version or streamed once from Unity's own download server; only 15 files are kept, each
         checked against a pinned SHA-256.
      5. Installs the mod and creates a "Dorfromantik - Multiplayer" shortcut that starts the game
         through Steam in multiplayer mode.
      6. Adds the launch option -dorf-multiplayer to the game in Steam (localconfig.vdf of the
         Steam user who was logged in last), so the game starts in multiplayer mode from the Steam
         library too. Steam keeps that file open, so it is closed for a moment and started again;
         only that one value changes, the rest of the file stays byte for byte.
    Everything is prepared in a staging folder and verified before anything in the game folder
    changes; nothing outside the game's BepInEx folder, its four loader files, the shortcuts, the
    launch option and %LOCALAPPDATA%\Dorfgemeinschaft is written.

    With -Gui the same runs in a window in the style of the game (Dorfgemeinschaft.InstallerWindow.ps1);
    Install.cmd and Uninstall.cmd start it that way.

    Update (-UpdateUrl, started by the mod from the copy of this script it installs next to itself):
    downloads the package of a newer release, checks it against the SHA-256 from the release's
    signed manifest (verified by the mod), waits for the game to close, runs the new package's
    installer and starts the game again in multiplayer mode.

    Uninstall (-Uninstall): removes the mod, its shortcuts and its launch option. BepInEx is removed as well when this
    installer put it there and no other mod uses it. Group progress is kept in
    %LOCALAPPDATA%\Dorfgemeinschaft\saved-groups and restored by the next installation
    (-RemoveData deletes it instead).

.EXAMPLE
    Install.cmd
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File Dorfgemeinschaft.Installer.ps1 -GamePath "D:\Games\Dorfromantik"
.EXAMPLE
    Uninstall.cmd
#>
[CmdletBinding()]
param(
    # Game folder; found through Steam when omitted.
    [string] $GamePath,
    # Remove the mod instead of installing it.
    [switch] $Uninstall,
    # Folder of an installed Unity 2021.3.45f2 editor to take the core libraries from (no download).
    [string] $UnityEditorPath,
    # Do not create (install) or look for (uninstall) the multiplayer shortcuts.
    [switch] $NoShortcuts,
    # Do not add (install) or remove (uninstall) the Steam launch option -dorf-multiplayer.
    [switch] $NoLaunchOption,
    # Show the installer's window instead of the console.
    [switch] $Gui,
    # Development: save a picture of every page of the window into this folder and quit.
    [string] $UiPreview,
    # Uninstall: also delete the saved group progress.
    [switch] $RemoveData,
    # Answer every question with yes (unattended use).
    [switch] $Yes,
    # Wait for Enter before closing (used by Install.cmd / Uninstall.cmd, which open their own window).
    [switch] $PauseAtEnd,
    # Downloads, cache, saved groups and the log. Changeable for tests.
    [string] $DataDirectory = (Join-Path $env:LOCALAPPDATA 'Dorfgemeinschaft'),
    # Update: the package of the newer release (https, or http on 127.0.0.1 for tests).
    [string] $UpdateUrl,
    # Update: its version and SHA-256, from the release's signed manifest.
    [string] $UpdateVersion,
    [string] $UpdateSha256,
    # Update: the game's process, which closes after starting the update.
    [int] $WaitForProcessId,
    # Start the game in multiplayer mode after a successful installation (used by updates).
    [switch] $Restart,
    # Update: this process no longer belongs to the game (see Start-DetachedUpdate). Set by the installer itself.
    [switch] $Detached
)

Set-StrictMode -Version 3.0
$ErrorActionPreference = 'Stop'

# --- Pinned versions ---------------------------------------------------------------------------
# Keep in step with tools/common.sh and tools/install-bepinex.sh (tools/package-release.sh checks it).

$script:AppId = 1455840
$script:GameExe = 'Dorfromantik.exe'
$script:UnityVersion = '2021.3.45f2'
$script:UnityHash = '88f88f591b2e'
$script:BepInExVersion = '5.4.23.6'
$script:BepInExUrl = 'https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.6/BepInEx_win_x64_5.4.23.6.zip'
$script:BepInExSha256 = '6c57a714a892efb4e9e1fef63d608a3391f30ec984031c465404e4ee381a0755'
$script:CorlibArchiveUrl = "https://download.unity3d.com/download_unity/$($script:UnityHash)/LinuxEditorInstaller/Unity-$($script:UnityVersion).tar.xz"
$script:CorlibArchivePrefix = 'Editor/Data/MonoBleedingEdge/lib/mono/unityjit-win32/'
# The libraries sit in the first fifth of the 3.3 GB archive; the download stops once all are found.
$script:CorlibDownloadMegabytes = 690
$script:CorlibFolder = 'BepInEx\unstripped_corlib'
# Files BepInEx adds to the game root; everything else lives in BepInEx\.
$script:BepInExRootFiles = @('winhttp.dll', 'doorstop_config.ini', '.doorstop_version', 'changelog.txt')
$script:LaunchOption = '-dorf-multiplayer'
$script:ShortcutArguments = "-applaunch $($script:AppId) $($script:LaunchOption)"
# SteamID64 of account 0; an account id is the SteamID64 minus this.
$script:SteamIdBase = [uint64] 76561197960265728
$script:ShortcutNames = @('Dorfromantik - Mehrspieler.lnk', 'Dorfromantik - Multiplayer.lnk')
# Where the mod keeps the copy of this script that runs its updates.
$script:InstallerCopyFolder = 'BepInEx\plugins\Dorfgemeinschaft\installer'

Add-Type -AssemblyName System.Net.Http, System.IO.Compression, System.IO.Compression.FileSystem
$script:German = (Get-UICulture).TwoLetterISOLanguageName -eq 'de'
$script:Utf8 = New-Object System.Text.UTF8Encoding $false

# --- Output ------------------------------------------------------------------------------------

function L([string] $German, [string] $English) {
    if ($script:German) { $German } else { $English }
}

# The installer's window (-Gui) runs the work in a second runspace and sets this queue there; the
# lines then go to the window (and the log) instead of the console.
$script:UiQueue = $null
$script:UiLog = $null

function Send-Ui([string] $Kind, [string] $Text, [int] $Percent = -1) {
    if ($null -eq $script:UiQueue) { return $false }
    $script:UiQueue.Enqueue([pscustomobject]@{ Kind = $Kind; Text = $Text; Percent = $Percent })
    if ($script:UiLog -and $Kind -ne 'progress') {
        try { [System.IO.File]::AppendAllText($script:UiLog, "[$Kind] $Text`r`n", $script:Utf8) } catch { Write-Verbose 'No log.' }
    }
    return $true
}

function Write-Step([string] $Text) { if (Send-Ui 'step' $Text) { return }; Write-Host ''; Write-Host "> $Text" -ForegroundColor Cyan }
function Write-Done([string] $Text) { if (Send-Ui 'done' $Text) { return }; Write-Host "  $Text" -ForegroundColor Green }
function Write-Note([string] $Text) { if (Send-Ui 'note' $Text) { return }; Write-Host "  $Text" }
function Write-Caution([string] $Text) { if (Send-Ui 'caution' $Text) { return }; Write-Host "  $Text" -ForegroundColor Yellow }
function Write-Blank { if ($null -eq $script:UiQueue) { Write-Host '' } }

function Show-Progress([string] $Activity, [string] $Status, [int] $Percent) {
    if (Send-Ui 'progress' $Status $Percent) { return }
    if ($Percent -lt 0) { Write-Progress -Activity $Activity -Completed }
    else { Write-Progress -Activity $Activity -Status $Status -PercentComplete $Percent }
}

# A failure the player can act on: shown without a stack trace.
function Stop-Installer([string] $Text) {
    $exception = New-Object System.InvalidOperationException $Text
    $exception.Data['DorfgemeinschaftMessage'] = $true
    throw $exception
}

function Confirm-Step([string] $Question) {
    if ($Yes) { return $true }
    $answer = Read-Host ("  $Question " + (L '[J/n]' '[Y/n]'))
    return ($answer -eq '' -or $answer -match '^(j|ja|y|yes)$')
}

# --- Pure helpers (covered by packaging/tests/Installer.Tests.ps1) ------------------------------

# "<sha256>  <name>" lines -> ordered name => hash. Names are plain file names or relative paths.
function Read-Sha256List([string[]] $Lines) {
    $list = [ordered]@{}
    foreach ($line in $Lines) {
        if ($line.Trim() -eq '') { continue }
        if ($line -cnotmatch '^([0-9a-f]{64}) [ *]([A-Za-z0-9._/-]+)$') {
            Stop-Installer ((L 'Ungültige Prüfsummenzeile: {0}' 'Invalid checksum line: {0}') -f $line)
        }
        $name = $Matches[2]
        if ($name -match '(^/|(^|/)\.\.?(/|$))') {
            Stop-Installer ((L 'Ungültiger Pfad in der Prüfsummenliste: {0}' 'Invalid path in checksum list: {0}') -f $name)
        }
        $list[$name] = $Matches[1]
    }
    return $list
}

# Library folders listed in Steam's libraryfolders.vdf (KeyValues text format).
function Get-SteamLibraryPath([string] $VdfText) {
    $paths = New-Object System.Collections.Generic.List[string]
    foreach ($match in [regex]::Matches($VdfText, '"path"\s+"((?:[^"\\]|\\.)*)"')) {
        $paths.Add(($match.Groups[1].Value -replace '\\(.)', '$1'))
    }
    return $paths.ToArray()
}

# One token of a KeyValues text; Match is the partner of a brace (-1 for strings).
class VdfToken {
    [string] $Kind
    [string] $Value
    [int] $Start
    [int] $End
    [int] $Match = -1

    VdfToken([string] $kind, [string] $value, [int] $start, [int] $end) {
        $this.Kind = $kind
        $this.Value = $value
        $this.Start = $start
        $this.End = $end
    }
}

# Tokens of a KeyValues text (Steam's .vdf): strings (quoted or bare) and braces, each with where it
# starts and ends in the text, so that one value can be changed without touching anything else.
# $null for text that is not KeyValues (an unterminated string, braces that do not pair up).
function Get-VdfTokens([string] $Text) {
    $tokens = New-Object System.Collections.Generic.List[VdfToken]
    $open = New-Object System.Collections.Generic.Stack[VdfToken]
    # A quoted string (escapes inside), a brace, a comment, a bare string, or a quote that never closes.
    foreach ($match in [regex]::Matches($Text, '"((?:[^"\\]|\\.)*)"|([{}])|//[^\n]*|([^\s{}"]+)|(")')) {
        if ($match.Groups[4].Success) { return $null }
        if ($match.Groups[2].Success) {
            # Each brace knows its partner, so that a block is skipped in one step.
            $brace = [VdfToken]::new($match.Groups[2].Value, $null, $match.Index, $match.Index + 1)
            if ($brace.Kind -eq '{') { $open.Push($brace) }
            else {
                if ($open.Count -eq 0) { return $null }
                $open.Pop().Match = $tokens.Count
            }
            $tokens.Add($brace)
            continue
        }
        if ($match.Groups[1].Success) {
            $value = $match.Groups[1].Value
            if ($value.Contains('\')) {
                $value = [regex]::Replace($value, '\\(.)', {
                        param($escape)
                        $next = $escape.Groups[1].Value
                        if ($next -ceq 'n') { "`n" } elseif ($next -ceq 't') { "`t" } else { $next }
                    }, [System.Text.RegularExpressions.RegexOptions]::Singleline)
            }
        }
        elseif ($match.Groups[3].Success) { $value = $match.Groups[3].Value }
        else { continue }
        $tokens.Add([VdfToken]::new('s', $value, $match.Index, $match.Index + $match.Length))
    }
    if ($open.Count -gt 0) { return $null }
    return , $tokens.ToArray()
}

# The entries between token $From and token $To (a block's braces, or the whole text): key, value
# token and, for a block, the index of its closing brace. $null when the tokens do not pair up.
function Get-VdfEntries($Tokens, [int] $From, [int] $To) {
    $entries = New-Object System.Collections.Generic.List[object]
    $j = $From
    while ($j -lt $To) {
        if ($Tokens[$j].Kind -ne 's' -or $j + 1 -ge $To) { return $null }
        $value = $Tokens[$j + 1]
        if ($value.Kind -eq 's') {
            $entries.Add([pscustomobject]@{ Key = $Tokens[$j].Value; KeyIndex = $j; ValueIndex = $j + 1; Close = -1 })
            $j += 2
            continue
        }
        if ($value.Kind -ne '{') { return $null }
        $k = $value.Match
        if ($k -ge $To) { return $null }
        $entries.Add([pscustomobject]@{ Key = $Tokens[$j].Value; KeyIndex = $j; ValueIndex = $j + 1; Close = $k })
        $j = $k + 1
    }
    return , $entries.ToArray()
}

# The first entry named $Key (case as Steam ignores it); blocks only with -Block. $null if missing.
function Find-VdfEntry($Entries, [string] $Key, [switch] $Block) {
    foreach ($entry in $Entries) {
        if ($entry.Key -ieq $Key -and (($entry.Close -ge 0) -eq [bool] $Block)) { return $entry }
    }
    return $null
}

function ConvertTo-VdfString([string] $Value) {
    return '"' + $Value.Replace('\', '\\').Replace('"', '\"') + '"'
}

# Where the launch options of app $AppId sit in a Steam localconfig.vdf: the tokens, the blocks
# found on the way (Steam, apps, the app) and the LaunchOptions entry, each $null when missing.
# $null when the text is not a Steam user configuration.
function Get-SteamAppConfig([string] $Text, [string] $AppId) {
    $tokens = Get-VdfTokens $Text
    if ($null -eq $tokens) { return $null }
    $entries = Get-VdfEntries $tokens 0 $tokens.Count
    $found = @{ Tokens = $tokens; Steam = $null; Apps = $null; App = $null; Launch = $null }
    foreach ($name in 'UserLocalConfigStore', 'Software', 'Valve', 'Steam') {
        if ($null -eq $entries) { return $null }
        $block = Find-VdfEntry $entries $name -Block
        if ($null -eq $block) { return $null }
        $entries = Get-VdfEntries $tokens ($block.ValueIndex + 1) $block.Close
    }
    if ($null -eq $entries) { return $null }
    $found.Steam = $block
    foreach ($step in 'Apps', 'App') {
        $name = if ($step -eq 'Apps') { 'apps' } else { $AppId }
        $block = Find-VdfEntry $entries $name -Block
        if ($null -eq $block) { return $found }
        $found[$step] = $block
        $entries = Get-VdfEntries $tokens ($block.ValueIndex + 1) $block.Close
        if ($null -eq $entries) { return $null }
    }
    $found.Launch = Find-VdfEntry $entries 'LaunchOptions'
    return $found
}

# The launch options of app $AppId ('' when none are set), or $null for text that is not a Steam user configuration.
function Get-SteamLaunchOptions([string] $Text, [string] $AppId) {
    $found = Get-SteamAppConfig $Text $AppId
    if ($null -eq $found) { return $null }
    if ($null -eq $found.Launch) { return '' }
    return $found.Tokens[$found.Launch.ValueIndex].Value
}

# True when the launch options hold $Option as a word of its own.
function Test-LaunchOption([string] $Options, [string] $Option) {
    return [regex]::IsMatch($Options, '(?<!\S)' + [regex]::Escape($Option) + '(?!\S)')
}

# Adds (or with -Remove takes out) $Option in the launch options of app $AppId and returns the new
# text; everything else stays as it was. The same text when nothing needs to change, $null when the
# text is not a Steam user configuration.
function Edit-SteamLaunchOption([string] $Text, [string] $AppId, [string] $Option, [switch] $Remove) {
    $found = Get-SteamAppConfig $Text $AppId
    if ($null -eq $found) { return $null }
    $tokens = $found.Tokens
    $newline = if ($Text.Contains("`r`n")) { "`r`n" } else { "`n" }
    if ($found.Launch) {
        $token = $tokens[$found.Launch.ValueIndex]
        $current = $token.Value
        $has = Test-LaunchOption $current $Option
        if ($Remove -and -not $has) { return $Text }
        if (-not $Remove -and $has) { return $Text }
        $changed = if ($Remove) {
            ([regex]::Replace($current, '\s*(?<!\S)' + [regex]::Escape($Option) + '(?!\S)', '')).Trim()
        }
        else {
            ($current.TrimEnd() + ' ' + $Option).Trim()
        }
        return $Text.Substring(0, $token.Start) + (ConvertTo-VdfString $changed) + $Text.Substring($token.End)
    }
    if ($Remove) { return $Text }

    # Inserted right after the opening brace of the innermost block there is, indented like Steam does.
    $line = (ConvertTo-VdfString 'LaunchOptions') + "`t`t" + (ConvertTo-VdfString $Option)
    $parent = if ($found.App) { $found.App } elseif ($found.Apps) { $found.Apps } else { $found.Steam }
    $keyStart = $tokens[$parent.KeyIndex].Start
    $lineStart = $Text.LastIndexOf([char] 10, [math]::Max(0, $keyStart - 1)) + 1
    $indent = [regex]::Match($Text.Substring($lineStart, $keyStart - $lineStart), '^[ \t]*').Value + "`t"
    $lines = if ($found.App) { @($line) }
        elseif ($found.Apps) { @((ConvertTo-VdfString $AppId), '{', "`t$line", '}') }
        else { @('"apps"', '{', ("`t" + (ConvertTo-VdfString $AppId)), "`t{", "`t`t$line", "`t}", '}') }
    $insert = ($lines | ForEach-Object { $newline + $indent + $_ }) -join ''
    $at = $tokens[$parent.ValueIndex].End
    return $Text.Substring(0, $at) + $insert + $Text.Substring($at)
}

# The account id (folder name below Steam's userdata) of the user marked MostRecent in loginusers.vdf, or $null.
function Get-RecentSteamAccount([string] $LoginUsersText) {
    $tokens = Get-VdfTokens $LoginUsersText
    if ($null -eq $tokens) { return $null }
    $entries = Get-VdfEntries $tokens 0 $tokens.Count
    if ($null -eq $entries) { return $null }
    $users = Find-VdfEntry $entries 'users' -Block
    if ($null -eq $users) { return $null }
    $list = Get-VdfEntries $tokens ($users.ValueIndex + 1) $users.Close
    if ($null -eq $list) { return $null }
    foreach ($user in $list) {
        if ($user.Close -lt 0) { continue }
        $fields = Get-VdfEntries $tokens ($user.ValueIndex + 1) $user.Close
        $recent = if ($fields) { Find-VdfEntry $fields 'MostRecent' } else { $null }
        $id = [uint64] 0
        if ($recent -and $tokens[$recent.ValueIndex].Value -eq '1' -and
            [uint64]::TryParse($user.Key, [Globalization.NumberStyles]::None, [Globalization.CultureInfo]::InvariantCulture, [ref] $id) -and
            $id -gt $script:SteamIdBase -and $id -lt $script:SteamIdBase + [uint64] 4294967296) {
            return ($id - $script:SteamIdBase).ToString([Globalization.CultureInfo]::InvariantCulture)
        }
    }
    return $null
}

# The installdir of an appmanifest_<id>.acf, or $null when missing or not a plain folder name.
function Get-ManifestInstallDir([string] $AcfText) {
    $match = [regex]::Match($AcfText, '"installdir"\s+"([^"\\/:*?<>|]+)"')
    if (-not $match.Success -or $match.Groups[1].Value -match '^\.+$') { return $null }
    return $match.Groups[1].Value
}

# Points Doorstop at the unstripped libraries; keeps the file's line endings.
function Set-DoorstopOverride([string] $Text) {
    $pattern = '(?m)^(dll_search_path_override[ \t]*=)[^\r\n]*'
    if (-not [regex]::IsMatch($Text, $pattern)) {
        Stop-Installer (L 'doorstop_config.ini enthält keinen Eintrag dll_search_path_override.' 'doorstop_config.ini has no dll_search_path_override entry.')
    }
    return [regex]::Replace($Text, $pattern, '${1} ' + $script:CorlibFolder)
}

function Get-DoorstopOverride([string] $Text) {
    $match = [regex]::Match($Text, '(?m)^dll_search_path_override[ \t]*=[ \t]*([^\r\n]*?)[ \t]*\r?$')
    if ($match.Success) { return $match.Groups[1].Value }
    return $null
}

# Dorfromantik destroys foreign root objects on scene changes; a hidden BepInEx manager survives.
# Changes only what is needed: BepInEx writes mixed line endings, which stay as they are.
function Set-HideManagerGameObject([string] $Text) {
    $value = [regex]::Match($Text, '(?m)^[ \t]*HideManagerGameObject[ \t]*=[ \t]*([^\r\n]*)')
    if ($value.Success) {
        $at = $value.Groups[1].Index
        return $Text.Substring(0, $at) + 'true' + $Text.Substring($at + $value.Groups[1].Length)
    }
    $newline = if ($Text.Contains("`r`n") -or -not $Text.Contains("`n")) { "`r`n" } else { "`n" }
    $section = [regex]::Match($Text, '(?m)^[ \t]*\[Chainloader\][ \t]*(\r?\n|$)')
    if ($section.Success) {
        $end = $section.Index + $section.Length
        $head = $Text.Substring(0, $end)
        if ($section.Groups[1].Length -eq 0) { $head += $newline }
        return $head + $newline + 'HideManagerGameObject = true' + $newline + $Text.Substring($end)
    }
    $body = $Text
    if ($body.Length -gt 0 -and -not $body.EndsWith("`n")) { $body += $newline }
    if ($body.Length -gt 0) { $body += $newline }
    return $body + '[Chainloader]' + $newline + $newline + 'HideManagerGameObject = true' + $newline
}

# Entry names of the BepInEx archive that may be extracted: relative, no "..", inside the known layout.
function Test-SafeArchiveEntry([string] $Name, [string[]] $AllowedTopLevel) {
    $normal = $Name -replace '\\', '/'
    if ($normal -eq '' -or $normal -match '(^/|^[A-Za-z]:|(^|/)\.\.(/|$)|[<>:"|?*])') { return $false }
    return ($AllowedTopLevel -contains $normal.Split('/')[0])
}

# The update the mod asks for: version (SemVer), SHA-256 and a URL of that version's package. Empty string = fine.
function Test-UpdateRequest([string] $Url, [string] $Version, [string] $Sha256) {
    if ($Version -cnotmatch '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(-[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?\z' -or $Version.Length -gt 64) {
        return 'version'
    }
    if ($Sha256 -cnotmatch '^[0-9a-f]{64}\z') { return 'sha256' }
    $package = [regex]::Escape("Dorfgemeinschaft-$Version.zip")
    if ($Url -cnotmatch "^(https://[A-Za-z0-9.-]+(:\d+)?|http://127\.0\.0\.1(:\d+)?)/([A-Za-z0-9._~%-]+/)*$package\z") {
        return 'url'
    }
    return ''
}

# The game folder of the installer copy the mod keeps in BepInEx\plugins\Dorfgemeinschaft\installer, or $null.
function Get-GameFromInstallerCopy([string] $ScriptFolder) {
    $suffix = '\' + $script:InstallerCopyFolder
    $folder = $ScriptFolder.TrimEnd('\')
    if (-not $folder.EndsWith($suffix, [StringComparison]::OrdinalIgnoreCase)) { return $null }
    return $folder.Substring(0, $folder.Length - $suffix.Length)
}

# "5.4.23.6" or "5.4.23.6+commit" -> [version], or $null.
function ConvertTo-Version([string] $Text) {
    if ($Text -match '^\s*(\d+(\.\d+){1,3})') { return [version] $Matches[1] }
    return $null
}

# --- Files -------------------------------------------------------------------------------------

function Get-Sha256([string] $Path) {
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Test-FilesMatch([string] $Directory, $Hashes) {
    foreach ($name in $Hashes.Keys) {
        $path = Join-Path $Directory ($name -replace '/', '\')
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { return $false }
        if ((Get-Sha256 $path) -ne $Hashes[$name]) { return $false }
    }
    return $true
}

function New-WorkDirectory {
    $path = Join-Path $DataDirectory ('work\' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $path -Force | Out-Null
    return $path
}

# Copies every file below $Source to the same relative path below $Destination.
function Copy-Tree([string] $Source, [string] $Destination) {
    $root = (Resolve-Path -LiteralPath $Source).ProviderPath.TrimEnd('\') + '\'
    foreach ($file in Get-ChildItem -LiteralPath $Source -Recurse -File -Force) {
        $target = Join-Path $Destination $file.FullName.Substring($root.Length)
        New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force | Out-Null
        Copy-Item -LiteralPath $file.FullName -Destination $target -Force
    }
}

function Read-Text([string] $Path) { return [System.IO.File]::ReadAllText($Path) }
function Write-Text([string] $Path, [string] $Text) { [System.IO.File]::WriteAllText($Path, $Text, $script:Utf8) }

function Read-InstallRecord([string] $Game) {
    $path = Join-Path $Game 'BepInEx\Dorfgemeinschaft\installer.ini'
    $record = @{}
    if (Test-Path -LiteralPath $path) {
        foreach ($line in [System.IO.File]::ReadAllLines($path)) {
            if ($line -match '^\s*([A-Za-z]+)\s*=\s*(.*?)\s*$') { $record[$Matches[1]] = $Matches[2] }
        }
    }
    return $record
}

function Write-InstallRecord([string] $Game, [string] $Version, [bool] $BepInExByInstaller, [bool] $Shortcuts, [bool] $LaunchOption) {
    $directory = Join-Path $Game 'BepInEx\Dorfgemeinschaft'
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
    $text = "; Written by the Dorfgemeinschaft installer. Used by its updates and its uninstaller.`r`n" +
        "[Installer]`r`nVersion = $Version`r`nBepInExInstalledByInstaller = $($BepInExByInstaller.ToString().ToLowerInvariant())`r`n" +
        "Shortcuts = $($Shortcuts.ToString().ToLowerInvariant())`r`n" +
        "LaunchOption = $($LaunchOption.ToString().ToLowerInvariant())`r`n" +
        "Date = $((Get-Date).ToString('yyyy-MM-dd HH:mm', [Globalization.CultureInfo]::InvariantCulture))`r`n"
    Write-Text (Join-Path $directory 'installer.ini') $text
}

# --- Network -----------------------------------------------------------------------------------

function New-HttpClient {
    Add-Type -AssemblyName System.Net.Http
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    $client = New-Object System.Net.Http.HttpClient
    $client.Timeout = [TimeSpan]::FromHours(2)
    $client.DefaultRequestHeaders.UserAgent.ParseAdd('Dorfgemeinschaft-Installer/1.0')
    return $client
}

# Streams $Url into $Write (scriptblock taking buffer and count; returns $false to stop early).
function Receive-Stream([string] $Url, [scriptblock] $Write, [string] $Activity, [int] $ExpectedMegabytes) {
    $client = New-HttpClient
    try {
        $response = $client.GetAsync($Url, [System.Net.Http.HttpCompletionOption]::ResponseHeadersRead).GetAwaiter().GetResult()
        if (-not $response.IsSuccessStatusCode) {
            Stop-Installer ((L 'Download fehlgeschlagen ({0}): {1}' 'Download failed ({0}): {1}') -f [int] $response.StatusCode, $Url)
        }
        $stream = $response.Content.ReadAsStreamAsync().GetAwaiter().GetResult()
        try {
            $buffer = New-Object byte[] (1MB)
            $total = [long] 0
            $nextReport = [long] 0
            while (($read = $stream.Read($buffer, 0, $buffer.Length)) -gt 0) {
                $total += $read
                if ($total -ge $nextReport) {
                    $megabytes = [math]::Floor($total / 1MB)
                    $percent = [math]::Min(99, [int] (100 * $megabytes / [math]::Max(1, $ExpectedMegabytes)))
                    Show-Progress $Activity ((L '{0} MB von etwa {1} MB' '{0} MB of about {1} MB') -f $megabytes, $ExpectedMegabytes) $percent
                    $nextReport = $total + 8MB
                }
                if (-not (& $Write $buffer $read)) { break }
            }
        }
        finally {
            $stream.Dispose()
            $response.Dispose()
            Show-Progress $Activity '' -1
        }
        return $total
    }
    catch [System.Net.Http.HttpRequestException], [System.IO.IOException], [System.Threading.Tasks.TaskCanceledException] {
        Stop-Installer ((L 'Verbindung zu {0} fehlgeschlagen: {1}' 'Connection to {0} failed: {1}') -f ([uri] $Url).Host, $_.Exception.GetBaseException().Message)
    }
    finally {
        $client.Dispose()
    }
}

function Save-Download([string] $Url, [string] $Path, [string] $Sha256, [int] $ExpectedMegabytes) {
    if ((Test-Path -LiteralPath $Path) -and (Get-Sha256 $Path) -eq $Sha256) { return }
    New-Item -ItemType Directory -Path (Split-Path -Parent $Path) -Force | Out-Null
    $partial = "$Path.part"
    $file = [System.IO.File]::Create($partial)
    try {
        $null = Receive-Stream $Url { param($buffer, $count) $file.Write($buffer, 0, $count); $true } (Split-Path -Leaf $Path) $ExpectedMegabytes
    }
    finally {
        $file.Dispose()
    }
    if ((Get-Sha256 $partial) -ne $Sha256) {
        Remove-Item -LiteralPath $partial -Force
        Stop-Installer ((L 'Prüfsumme von {0} stimmt nicht. Bitte später erneut versuchen.' 'Checksum of {0} does not match. Please try again later.') -f (Split-Path -Leaf $Path))
    }
    Move-Item -LiteralPath $partial -Destination $Path -Force
}

# True once tar has written every library completely (a file still open for writing cannot be read).
function Test-ExtractedComplete([string] $Directory, $Hashes) {
    foreach ($name in $Hashes.Keys) {
        if (-not (Test-Path -LiteralPath (Join-Path $Directory $name) -PathType Leaf)) { return $false }
    }
    try {
        return (Test-FilesMatch $Directory $Hashes)
    }
    catch {
        return $false
    }
}

# Streams Unity's editor archive through Windows' tar.exe, which extracts only the listed files. The
# download stops as soon as all of them are there with the expected checksums (Windows' tar keeps
# reading to the end even with --fast-read), so the rest of the archive is never downloaded.
function Receive-UnityCorlibs([string] $Destination, $Hashes) {
    $tar = Join-Path $env:SystemRoot 'System32\tar.exe'
    if (-not (Test-Path -LiteralPath $tar)) {
        Stop-Installer (L 'tar.exe fehlt (enthalten ab Windows 10 Version 1803). Alternativ -UnityEditorPath angeben.' 'tar.exe is missing (included since Windows 10 version 1803). Alternatively pass -UnityEditorPath.')
    }
    $members = @($Hashes.Keys | ForEach-Object { $script:CorlibArchivePrefix + $_ })
    $start = New-Object System.Diagnostics.ProcessStartInfo $tar
    $start.Arguments = '-x --fast-read -f - -C "' + $Destination + '" ' + ($members -join ' ')
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $process = [System.Diagnostics.Process]::Start($start)
    try {
        $errors = $process.StandardError.ReadToEndAsync()
        $null = $process.StandardOutput.ReadToEndAsync()
        $tarInput = $process.StandardInput.BaseStream
        $extracted = Join-Path $Destination ($script:CorlibArchivePrefix -replace '/', '\')
        $progress = @{ Written = [long] 0; NextCheck = [long] 0 }
        $null = Receive-Stream $script:CorlibArchiveUrl {
            param($buffer, $count)
            if ($process.HasExited) { return $false }
            try { $tarInput.Write($buffer, 0, $count) } catch { return $false }  # tar is done and closed the pipe
            $progress.Written += $count
            if ($progress.Written -lt $progress.NextCheck) { return $true }
            $progress.NextCheck = $progress.Written + 4MB
            return -not (Test-ExtractedComplete $extracted $Hashes)
        } (L 'Kernbibliotheken von Unity laden' 'Downloading core libraries from Unity') $script:CorlibDownloadMegabytes
        try { $tarInput.Close() } catch { Write-Verbose 'tar closed its input first.' }
        if (-not $process.WaitForExit(10000)) { $process.Kill(); $process.WaitForExit() }
        $tarErrors = $errors.GetAwaiter().GetResult().Trim()
    }
    finally {
        $process.Dispose()
    }
    if (-not (Test-FilesMatch $extracted $Hashes)) {
        Stop-Installer ((L 'Die geladenen Unity-Bibliotheken stimmen nicht mit den erwarteten Prüfsummen überein. {0}' 'The downloaded Unity libraries do not match the expected checksums. {0}') -f $tarErrors)
    }
    return $extracted
}

# --- Game discovery ----------------------------------------------------------------------------

function Test-GameFolder([string] $Path) {
    return ($Path -and (Test-Path -LiteralPath (Join-Path $Path $script:GameExe) -PathType Leaf) -and
        (Test-Path -LiteralPath (Join-Path $Path 'UnityPlayer.dll') -PathType Leaf) -and
        (Test-Path -LiteralPath (Join-Path $Path 'Dorfromantik_Data\Managed\Assembly-CSharp.dll') -PathType Leaf))
}

function Get-SteamRoot {
    foreach ($key in 'HKCU:\Software\Valve\Steam', 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam', 'HKLM:\SOFTWARE\Valve\Steam') {
        $values = Get-ItemProperty -Path $key -ErrorAction SilentlyContinue
        if (-not $values) { continue }
        foreach ($name in 'SteamPath', 'InstallPath') {
            $property = $values.PSObject.Properties[$name]
            if ($property -and $property.Value) {
                $path = [System.IO.Path]::GetFullPath(($property.Value -replace '/', '\'))
                if (Test-Path -LiteralPath (Join-Path $path 'steam.exe') -PathType Leaf) { return $path }
            }
        }
    }
    return $null
}

function Find-Game {
    $steam = Get-SteamRoot
    if (-not $steam) { return $null }
    # The library list spells paths as Windows does; the registry has them in lower case.
    $libraries = @()
    $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
    if (Test-Path -LiteralPath $vdf) { $libraries += Get-SteamLibraryPath (Read-Text $vdf) }
    $libraries += $steam
    foreach ($library in $libraries | Select-Object -Unique) {
        $manifest = Join-Path $library "steamapps\appmanifest_$($script:AppId).acf"
        if (-not (Test-Path -LiteralPath $manifest)) { continue }
        $folder = Get-ManifestInstallDir (Read-Text $manifest)
        if (-not $folder) { continue }
        $game = Join-Path $library "steamapps\common\$folder"
        if (Test-GameFolder $game) { return [System.IO.Path]::GetFullPath($game) }
    }
    return $null
}

function Resolve-Game {
    if ($GamePath) {
        $path = [System.IO.Path]::GetFullPath($GamePath)
        if (-not (Test-GameFolder $path)) {
            Stop-Installer ((L 'In "{0}" ist kein Dorfromantik installiert.' 'Dorfromantik is not installed in "{0}".') -f $path)
        }
        return $path
    }
    $found = Find-Game
    if ($found) { return $found }
    if ($Yes) { Stop-Installer (L 'Spiel nicht gefunden. Bitte -GamePath angeben.' 'Game not found. Please pass -GamePath.') }
    Write-Caution (L 'Dorfromantik wurde in keiner Steam-Bibliothek gefunden.' 'Dorfromantik was not found in any Steam library.')
    $typed = (Read-Host ('  ' + (L 'Spielordner (mit Dorfromantik.exe)' 'Game folder (containing Dorfromantik.exe)'))).Trim('" ')
    if ($typed -and (Test-GameFolder $typed)) { return [System.IO.Path]::GetFullPath($typed) }
    Stop-Installer (L 'Spielordner nicht gefunden.' 'Game folder not found.')
}

function Assert-GameClosed {
    if (Get-Process -Name ([System.IO.Path]::GetFileNameWithoutExtension($script:GameExe)) -ErrorAction SilentlyContinue) {
        Stop-Installer (L 'Dorfromantik läuft noch. Bitte das Spiel schließen und den Installer erneut starten.' 'Dorfromantik is still running. Please close the game and start the installer again.')
    }
}

function Assert-UnityVersion([string] $Game) {
    $product = (Get-Item -LiteralPath (Join-Path $Game 'UnityPlayer.dll')).VersionInfo.ProductVersion
    $expected = "$($script:UnityVersion) ($($script:UnityHash))"
    if ($product -ne $expected) {
        Stop-Installer ((L 'Diese Spielversion nutzt Unity {0}, die Mod ist für {1} gebaut. Bitte nach einer neueren Version von Dorfgemeinschaft sehen.' 'This game version uses Unity {0}; the mod is built for {1}. Please look for a newer version of Dorfgemeinschaft.') -f $product, $expected)
    }
}

function Test-WriteAccess([string] $Directory) {
    $probe = Join-Path $Directory ('.dorfgemeinschaft-' + [guid]::NewGuid().ToString('N') + '.tmp')
    try {
        [System.IO.File]::WriteAllBytes($probe, [byte[]] @())
        [System.IO.File]::Delete($probe)
        return $true
    }
    catch [System.UnauthorizedAccessException] {
        return $false
    }
}

function Test-Administrator {
    $principal = New-Object Security.Principal.WindowsPrincipal ([Security.Principal.WindowsIdentity]::GetCurrent())
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

# Runs this script again with administrator rights when the game folder is not writable.
function Invoke-Elevated([string] $Game) {
    $arguments = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"", '-GamePath', "`"$Game`"", '-DataDirectory', "`"$DataDirectory`"", '-PauseAtEnd')
    foreach ($name in 'Uninstall', 'NoShortcuts', 'NoLaunchOption', 'RemoveData', 'Yes', 'Restart', 'Gui') {
        if ((Get-Variable -Name $name -ValueOnly)) { $arguments += "-$name" }
    }
    if ($UnityEditorPath) { $arguments += @('-UnityEditorPath', "`"$UnityEditorPath`"") }
    Write-Caution (L 'Der Spielordner ist schreibgeschützt; Windows fragt gleich nach Administratorrechten.' 'The game folder is write-protected; Windows will ask for administrator rights.')
    try {
        $process = Start-Process -FilePath 'powershell.exe' -ArgumentList $arguments -Verb RunAs -Wait -PassThru
    }
    catch [System.InvalidOperationException] {
        Stop-Installer (L 'Ohne Administratorrechte kann nichts geändert werden.' 'Nothing can be changed without administrator rights.')
    }
    return $process.ExitCode
}

# --- Package -----------------------------------------------------------------------------------

function Get-PackageRoot { return (Split-Path -Parent $PSScriptRoot) }

function Assert-Package([string] $Root) {
    $sums = Join-Path $Root 'SHA256SUMS.txt'
    if (-not (Test-Path -LiteralPath $sums)) {
        Stop-Installer (L 'SHA256SUMS.txt fehlt. Bitte die ZIP-Datei vollständig entpacken.' 'SHA256SUMS.txt is missing. Please extract the whole ZIP file.')
    }
    $hashes = Read-Sha256List ([System.IO.File]::ReadAllLines($sums))
    if (-not (Test-FilesMatch $Root $hashes)) {
        Stop-Installer (L 'Das Paket ist unvollständig oder beschädigt. Bitte neu herunterladen und vollständig entpacken.' 'The package is incomplete or damaged. Please download it again and extract all files.')
    }
}

function Get-PackageVersion([string] $Root) {
    $version = (Get-Item -LiteralPath (Join-Path $Root 'plugin\Dorfgemeinschaft.dll')).VersionInfo.ProductVersion
    return ($version -split '\+')[0]
}

function Get-CorlibHashes([string] $Root) {
    $file = Join-Path $Root "installer\corlibs-$($script:UnityVersion)-win32.sha256"
    return Read-Sha256List ([System.IO.File]::ReadAllLines($file))
}

# --- BepInEx -----------------------------------------------------------------------------------

# 'none', 'ok' (pinned version), 'other:<version>' (another 5.4 release, kept) or 'incompatible:<version>'.
function Get-BepInExState([string] $Game) {
    $core = Join-Path $Game 'BepInEx\core\BepInEx.dll'
    $loader = Join-Path $Game 'winhttp.dll'
    if (-not (Test-Path -LiteralPath $core) -or -not (Test-Path -LiteralPath $loader)) { return 'none' }
    $text = (Get-Item -LiteralPath $core).VersionInfo.FileVersion
    $version = ConvertTo-Version $text
    if ($version -eq [version] $script:BepInExVersion) { return 'ok' }
    if ($version -and $version.Major -eq 5 -and $version.Minor -eq 4) { return "other:$text" }
    return "incompatible:$text"
}

# Extracts an archive entry by entry; every name must pass Test-SafeArchiveEntry for $AllowedTopLevel.
function Expand-ArchiveSafely([string] $Archive, [string] $Stage, [string[]] $AllowedTopLevel, [string] $What) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [System.IO.Compression.ZipFile]::OpenRead($Archive)
    try {
        foreach ($entry in $zip.Entries) {
            if (-not (Test-SafeArchiveEntry $entry.FullName $AllowedTopLevel)) {
                Stop-Installer ((L 'Unerwarteter Eintrag im Archiv {0}: {1}' 'Unexpected entry in the {0} archive: {1}') -f $What, $entry.FullName)
            }
            $target = Join-Path $Stage ($entry.FullName -replace '/', '\')
            if ($entry.FullName.EndsWith('/')) {
                New-Item -ItemType Directory -Path $target -Force | Out-Null
                continue
            }
            New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force | Out-Null
            [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $target, $true)
        }
    }
    finally {
        $zip.Dispose()
    }
}

function Expand-BepInEx([string] $Archive, [string] $Stage) {
    Expand-ArchiveSafely $Archive $Stage (@('BepInEx') + $script:BepInExRootFiles) 'BepInEx'
    foreach ($name in $script:BepInExRootFiles + @('BepInEx\core\BepInEx.Preloader.dll')) {
        if (-not (Test-Path -LiteralPath (Join-Path $Stage $name))) {
            Stop-Installer ((L 'Unerwarteter Aufbau des BepInEx-Archivs: {0} fehlt.' 'Unexpected BepInEx archive layout: {0} is missing.') -f $name)
        }
    }
}

# --- Core libraries ----------------------------------------------------------------------------

function Get-EditorCorlibCandidates {
    $relative = 'Editor\Data\MonoBleedingEdge\lib\mono\unityjit-win32'
    $candidates = @()
    if ($UnityEditorPath) {
        $base = [System.IO.Path]::GetFullPath($UnityEditorPath)
        $candidates += @((Join-Path $base $relative), (Join-Path $base 'Data\MonoBleedingEdge\lib\mono\unityjit-win32'), $base)
    }
    foreach ($programs in @($env:ProgramFiles, ${env:ProgramFiles(x86)}) | Where-Object { $_ }) {
        $candidates += Join-Path $programs "Unity\Hub\Editor\$($script:UnityVersion)\$relative"
        $candidates += Join-Path $programs "Unity $($script:UnityVersion)\$relative"
    }
    return $candidates
}

# Returns a folder holding all 15 verified libraries, downloading them only when no copy exists.
function Get-Corlibs([string] $Game, $Hashes) {
    $installed = Join-Path $Game $script:CorlibFolder
    if (Test-FilesMatch $installed $Hashes) { return @{ Source = $installed; Origin = 'installed' } }

    $cache = Join-Path $DataDirectory "cache\corlibs-$($script:UnityVersion)-win32"
    if (Test-FilesMatch $cache $Hashes) { return @{ Source = $cache; Origin = 'cache' } }

    foreach ($candidate in Get-EditorCorlibCandidates) {
        if ((Test-Path -LiteralPath $candidate) -and (Test-FilesMatch $candidate $Hashes)) { return @{ Source = $candidate; Origin = 'editor' } }
    }
    if ($UnityEditorPath) {
        Stop-Installer ((L 'Im Unity-Ordner "{0}" fehlen die passenden Bibliotheken (Unity {1} nötig).' 'The Unity folder "{0}" lacks the matching libraries (Unity {1} required).') -f $UnityEditorPath, $script:UnityVersion)
    }
    return @{ Source = $null; Origin = 'download'; Cache = $cache }
}

function Save-CorlibsToCache($Corlibs, $Hashes) {
    $work = New-WorkDirectory
    try {
        $extracted = Receive-UnityCorlibs $work $Hashes
        New-Item -ItemType Directory -Path $Corlibs.Cache -Force | Out-Null
        foreach ($name in $Hashes.Keys) {
            Copy-Item -LiteralPath (Join-Path $extracted $name) -Destination (Join-Path $Corlibs.Cache $name) -Force
        }
        if (-not (Test-FilesMatch $Corlibs.Cache $Hashes)) { Stop-Installer (L 'Zwischenspeicher fehlerhaft.' 'Cache is damaged.') }
        $Corlibs.Source = $Corlibs.Cache
    }
    finally {
        Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
    }
}

# --- Shortcuts and saved groups ----------------------------------------------------------------

function Get-ShortcutFolders {
    return @([Environment]::GetFolderPath('Programs'), [Environment]::GetFolderPath('Desktop')) | Where-Object { $_ }
}

function New-MultiplayerShortcut([string] $Path, [string] $SteamExe, [string] $Game) {
    $shell = New-Object -ComObject WScript.Shell
    try {
        $shortcut = $shell.CreateShortcut($Path)
        $shortcut.TargetPath = $SteamExe
        $shortcut.Arguments = $script:ShortcutArguments
        $shortcut.WorkingDirectory = Split-Path -Parent $SteamExe
        $shortcut.IconLocation = (Join-Path $Game $script:GameExe) + ',0'
        $shortcut.Description = L 'Dorfromantik im Mehrspielermodus starten (Dorfgemeinschaft)' 'Start Dorfromantik in multiplayer mode (Dorfgemeinschaft)'
        $shortcut.Save()
    }
    finally {
        [void] [Runtime.InteropServices.Marshal]::ReleaseComObject($shell)
    }
}

function Remove-MultiplayerShortcuts {
    $removed = 0
    foreach ($folder in Get-ShortcutFolders) {
        foreach ($name in $script:ShortcutNames) {
            $path = Join-Path $folder $name
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force; $removed++ }
        }
    }
    return $removed
}

# --- Steam launch option -----------------------------------------------------------------------

# localconfig.vdf of the Steam user who was logged in last (loginusers.vdf, else the running Steam's
# user, else the only user of this computer), or $null.
function Get-SteamUserConfig([string] $Steam) {
    $account = $null
    $login = Join-Path $Steam 'config\loginusers.vdf'
    if (Test-Path -LiteralPath $login -PathType Leaf) { $account = Get-RecentSteamAccount (Read-Text $login) }
    if (-not $account) {
        $active = Get-ItemProperty -Path 'HKCU:\Software\Valve\Steam\ActiveProcess' -ErrorAction SilentlyContinue
        if ($active -and $active.PSObject.Properties['ActiveUser'] -and [uint32] $active.ActiveUser -ne 0) {
            $account = ([uint32] $active.ActiveUser).ToString([Globalization.CultureInfo]::InvariantCulture)
        }
    }
    if (-not $account) {
        $users = @(Get-ChildItem -LiteralPath (Join-Path $Steam 'userdata') -Directory -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -match '^[1-9]\d*$' })
        if ($users.Count -eq 1) { $account = $users[0].Name }
    }
    if (-not $account) { return $null }
    $path = Join-Path $Steam "userdata\$account\config\localconfig.vdf"
    if (Test-Path -LiteralPath $path -PathType Leaf) { return $path }
    return $null
}

# True / false whether the game's launch options in Steam hold -dorf-multiplayer; $null when unknown.
function Test-SteamLaunchOptionSet([string] $Steam) {
    if (-not $Steam) { return $null }
    $config = Get-SteamUserConfig $Steam
    if (-not $config) { return $null }
    $options = Get-SteamLaunchOptions (Read-Text $config) $script:AppId
    if ($null -eq $options) { return $null }
    return (Test-LaunchOption $options $script:LaunchOption)
}

function Test-SteamRunning { return [bool] (Get-Process -Name 'steam' -ErrorAction SilentlyContinue) }

# Asks Steam to close (it saves its settings while doing so) and waits for it.
# Steam must never run with administrator rights (every game it starts would have them too). An
# elevated installer leaves a closed Steam to Explorer, which runs as the signed-in user; that start
# takes no arguments, so a URL can say what to do. A running Steam only receives the command.
function Start-SteamAsUser([string] $Steam, [string] $Arguments, [string] $Url) {
    if ((Test-Administrator) -and -not (Test-SteamRunning)) {
        $target = if ($Url) { $Url } else { "`"$(Join-Path $Steam 'steam.exe')`"" }
        Start-Process -FilePath (Join-Path $env:WINDIR 'explorer.exe') -ArgumentList $target
        return
    }
    Start-Process -FilePath (Join-Path $Steam 'steam.exe') -ArgumentList $Arguments -WorkingDirectory $Steam
}

function Stop-Steam([string] $Steam) {
    Start-Process -FilePath (Join-Path $Steam 'steam.exe') -ArgumentList '-shutdown' -WorkingDirectory $Steam
    for ($i = 0; $i -lt 90; $i++) {
        Start-Sleep -Seconds 1
        if (-not (Test-SteamRunning)) {
            Start-Sleep -Seconds 1
            return $true
        }
    }
    return $false
}

# Adds -dorf-multiplayer to the game's launch options in Steam (or with -Remove takes it out). Steam
# keeps its settings in memory and writes them when it closes, so a running Steam is closed first
# (only with -MayCloseSteam) and started again afterwards. Only that one value changes; the file is
# copied to localconfig.vdf.dorfgemeinschaft-backup before. Returns 'changed', 'unchanged',
# 'steam-running', 'steam-busy', 'no-config' or 'unknown-format'.
function Update-SteamLaunchOption([string] $Steam, [switch] $Remove, [switch] $MayCloseSteam) {
    $config = Get-SteamUserConfig $Steam
    if (-not $config) { return 'no-config' }
    $text = Read-Text $config
    $changed = Edit-SteamLaunchOption $text $script:AppId $script:LaunchOption -Remove:$Remove
    if ($null -eq $changed) { return 'unknown-format' }
    if ($changed -ceq $text) { return 'unchanged' }
    $wasRunning = Test-SteamRunning
    if ($wasRunning) {
        if (-not $MayCloseSteam) { return 'steam-running' }
        Write-Note (L 'Steam wird dafür kurz beendet …' 'Closing Steam for a moment …')
        if (-not (Stop-Steam $Steam)) { return 'steam-busy' }
        # Steam has just written the file once more.
        $text = Read-Text $config
        $changed = Edit-SteamLaunchOption $text $script:AppId $script:LaunchOption -Remove:$Remove
        if ($null -eq $changed) { return 'unknown-format' }
    }
    if ($changed -cne $text) {
        Copy-Item -LiteralPath $config -Destination "$config.dorfgemeinschaft-backup" -Force
        $temporary = "$config.dorfgemeinschaft-new"
        Write-Text $temporary $changed
        Move-Item -LiteralPath $temporary -Destination $config -Force
    }
    if ($wasRunning) {
        Write-Note (L 'Steam wird wieder gestartet.' 'Starting Steam again.')
        Start-SteamAsUser $Steam '-silent'
    }
    return 'changed'
}

function Get-SavedGroupsFolder { return (Join-Path $DataDirectory 'saved-groups') }

function Restore-SavedGroups([string] $Game) {
    $saved = Get-SavedGroupsFolder
    $files = @(Get-ChildItem -LiteralPath $saved -Filter '*.dgroup' -File -ErrorAction SilentlyContinue)
    if ($files.Count -eq 0) { return 0 }
    $groups = Join-Path $Game 'BepInEx\Dorfgemeinschaft\groups'
    if (@(Get-ChildItem -LiteralPath $groups -Filter '*.dgroup' -File -ErrorAction SilentlyContinue).Count -gt 0) { return 0 }
    New-Item -ItemType Directory -Path $groups -Force | Out-Null
    foreach ($file in $files) { Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $groups $file.Name) -Force }
    Remove-Item -LiteralPath $saved -Recurse -Force
    return $files.Count
}

function Save-Groups([string] $Game) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $Game 'BepInEx\Dorfgemeinschaft\groups') -Filter '*.dgroup' -File -ErrorAction SilentlyContinue)
    if ($files.Count -eq 0) { return 0 }
    $saved = Get-SavedGroupsFolder
    New-Item -ItemType Directory -Path $saved -Force | Out-Null
    foreach ($file in $files) { Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $saved $file.Name) -Force }
    return $files.Count
}

# --- Install -----------------------------------------------------------------------------------

function Install-Mod([string] $Game) {
    $root = Get-PackageRoot
    $version = Get-PackageVersion $root
    $hashes = Get-CorlibHashes $root
    $bepInEx = Get-BepInExState $Game
    if ($bepInEx -like 'incompatible:*') {
        Stop-Installer ((L 'Im Spiel ist BepInEx {0} installiert; Dorfgemeinschaft braucht BepInEx 5.4. Bitte zuerst entfernen.' 'BepInEx {0} is installed in the game; Dorfgemeinschaft needs BepInEx 5.4. Please remove it first.') -f $bepInEx.Substring(13))
    }
    $corlibs = Get-Corlibs $Game $hashes
    $record = Read-InstallRecord $Game
    $bepInExByInstaller = ($bepInEx -eq 'none') -or ($record['BepInExInstalledByInstaller'] -eq 'true')
    $steam = Get-SteamRoot
    $launchSet = if ($NoLaunchOption) { $null } else { Test-SteamLaunchOptionSet $steam }

    # The window shows this before it starts (Get-InstallSummary); the console asks here.
    if ($null -eq $script:UiQueue) {
        Write-Step ((L 'Dorfgemeinschaft {0} wird installiert in:' 'Installing Dorfgemeinschaft {0} into:') -f $version)
        Write-Note $Game
        Write-Blank
        if ($bepInEx -eq 'none') {
            Write-Note ((L '- BepInEx {0} (Mod-Lader) von GitHub laden und einrichten' '- download and set up BepInEx {0} (mod loader) from GitHub') -f $script:BepInExVersion)
        }
        elseif ($bepInEx -like 'other:*') {
            Write-Note ((L '- vorhandenes BepInEx {0} weiter nutzen' '- keep the installed BepInEx {0}') -f $bepInEx.Substring(6))
        }
        if ($corlibs.Origin -eq 'download') {
            Write-Note ((L '- ungekürzte .NET-Bibliotheken einmalig direkt von Unity laden (etwa {0} MB, je nach Leitung wenige Minuten).' '- download the unstripped .NET libraries once, directly from Unity (about {0} MB, a few minutes on most connections).') -f $script:CorlibDownloadMegabytes)
            Write-Note (L '  Das Spiel liefert sie gekürzt aus, BepInEx braucht sie vollständig; weitergeben dürfen wir sie nicht.' '  The game ships them stripped, BepInEx needs them complete; we are not allowed to redistribute them.')
        }
        Write-Note (L '- die Mod installieren' '- install the mod')
        if (-not $NoShortcuts -and $steam) {
            Write-Note (L '- Verknüpfung "Dorfromantik - Mehrspieler" im Startmenü und auf dem Desktop anlegen' '- create a "Dorfromantik - Multiplayer" shortcut in the Start menu and on the desktop')
        }
        if ($launchSet -eq $false) {
            Write-Note (L '- in Steam die Startoption -dorf-multiplayer setzen, damit das Spiel auch aus der Bibliothek im Mehrspielermodus startet' '- add the launch option -dorf-multiplayer in Steam, so the game starts in multiplayer mode from the library too')
            if (-not $Restart -and (Test-SteamRunning)) { Write-Note (L '  (Steam wird dafür kurz beendet und wieder gestartet)' '  (Steam is closed for a moment and started again)') }
        }
        Write-Blank
        if (-not (Confirm-Step (L 'Fortfahren?' 'Continue?'))) { return 2 }
    }

    $work = New-WorkDirectory
    try {
        $stage = Join-Path $work 'stage'
        New-Item -ItemType Directory -Path $stage -Force | Out-Null

        if ($bepInEx -eq 'none') {
            Write-Step (L 'BepInEx laden' 'Downloading BepInEx')
            $archive = Join-Path $DataDirectory "cache\BepInEx_win_x64_$($script:BepInExVersion).zip"
            Save-Download $script:BepInExUrl $archive $script:BepInExSha256 1
            Expand-BepInEx $archive $stage
            $doorstop = Join-Path $stage 'doorstop_config.ini'
            Write-Text $doorstop (Set-DoorstopOverride (Read-Text $doorstop))
            Write-Done (L 'Heruntergeladen und geprüft.' 'Downloaded and verified.')
        }

        Write-Step (L 'Kernbibliotheken bereitstellen' 'Providing core libraries')
        if ($corlibs.Origin -eq 'download') {
            Save-CorlibsToCache $corlibs $hashes
            Write-Done (L 'Von Unity geladen und geprüft.' 'Downloaded from Unity and verified.')
        }
        elseif ($corlibs.Origin -eq 'installed') {
            Write-Done (L 'Bereits vorhanden und geprüft.' 'Already in place and verified.')
        }
        else {
            Write-Done ((L 'Aus {0} übernommen und geprüft.' 'Taken from {0} and verified.') -f $corlibs.Source)
        }
        if ($corlibs.Origin -ne 'installed') {
            $stagedCorlibs = Join-Path $stage $script:CorlibFolder
            New-Item -ItemType Directory -Path $stagedCorlibs -Force | Out-Null
            foreach ($name in $hashes.Keys) { Copy-Item -LiteralPath (Join-Path $corlibs.Source $name) -Destination $stagedCorlibs -Force }
            if (-not (Test-FilesMatch $stagedCorlibs $hashes)) { Stop-Installer (L 'Kernbibliotheken fehlerhaft.' 'Core libraries are damaged.') }
        }

        # Everything is verified; now the game folder changes. Loader files go last, so an
        # interrupted installation leaves a game that still starts without mods.
        Write-Step (L 'Dateien kopieren' 'Copying files')
        $pluginTarget = Join-Path $Game 'BepInEx\plugins\Dorfgemeinschaft'
        if (Test-Path -LiteralPath $pluginTarget) { Remove-Item -LiteralPath $pluginTarget -Recurse -Force }
        if ($corlibs.Origin -ne 'installed') {
            $oldCorlibs = Join-Path $Game $script:CorlibFolder
            if (Test-Path -LiteralPath $oldCorlibs) { Remove-Item -LiteralPath $oldCorlibs -Recurse -Force }
        }
        if (Test-Path -LiteralPath (Join-Path $stage 'BepInEx')) {
            Copy-Tree (Join-Path $stage 'BepInEx') (Join-Path $Game 'BepInEx')
        }
        Copy-Tree (Join-Path $root 'plugin') $pluginTarget
        # A copy of this installer and its pins, for the mod's updates (see -UpdateUrl).
        Copy-Tree (Join-Path $root 'installer') (Join-Path $Game $script:InstallerCopyFolder)
        Get-ChildItem -LiteralPath $pluginTarget -File -Recurse | Unblock-File

        $config = Join-Path $Game 'BepInEx\config\BepInEx.cfg'
        New-Item -ItemType Directory -Path (Split-Path -Parent $config) -Force | Out-Null
        $configText = if (Test-Path -LiteralPath $config) { Read-Text $config } else { '' }
        Write-Text $config (Set-HideManagerGameObject $configText)

        if ($bepInEx -eq 'none') {
            foreach ($name in $script:BepInExRootFiles) {
                Copy-Item -LiteralPath (Join-Path $stage $name) -Destination (Join-Path $Game $name) -Force
            }
        }
        else {
            $doorstop = Join-Path $Game 'doorstop_config.ini'
            $doorstopText = Read-Text $doorstop
            $override = Get-DoorstopOverride $doorstopText
            if ($override -ne $script:CorlibFolder) {
                if ($override) { Write-Caution ((L 'dll_search_path_override war "{0}" und wird umgestellt.' 'dll_search_path_override was "{0}" and is changed.') -f $override) }
                Write-Text $doorstop (Set-DoorstopOverride $doorstopText)
            }
        }
        Write-InstallRecord $Game $version $bepInExByInstaller ((-not $NoShortcuts) -and [bool] $steam) ($record['LaunchOption'] -eq 'true')
        Write-Done (L 'Fertig.' 'Done.')
    }
    finally {
        Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
    }

    $restored = Restore-SavedGroups $Game
    if ($restored -gt 0) {
        Write-Done ((L '{0} gespeicherte Gruppe(n) wiederhergestellt.' '{0} saved group(s) restored.') -f $restored)
    }

    $shortcut = $null
    if (-not $NoShortcuts -and $steam) {
        $null = Remove-MultiplayerShortcuts
        $name = $script:ShortcutNames[$(if ($script:German) { 0 } else { 1 })]
        foreach ($folder in Get-ShortcutFolders) {
            New-MultiplayerShortcut (Join-Path $folder $name) (Join-Path $steam 'steam.exe') $Game
        }
        $shortcut = [System.IO.Path]::GetFileNameWithoutExtension($name)
    }

    $launchOption = $false
    if ($null -ne $launchSet) {
        Write-Step (L 'Startoption in Steam' 'Launch option in Steam')
        # An update starts the game again through Steam right after; Steam stays as it is then.
        $result = Update-SteamLaunchOption $steam -MayCloseSteam:(-not $Restart)
        $launchOption = ($result -eq 'changed' -or $result -eq 'unchanged')
        switch ($result) {
            'changed' { Write-Done (L 'Gesetzt: Dorfromantik startet jetzt auch aus Steam im Mehrspielermodus.' 'Set: Dorfromantik now starts in multiplayer mode from Steam too.') }
            'unchanged' { Write-Done (L 'War schon gesetzt.' 'Was already set.') }
            'steam-running' { Write-Caution (L 'Nicht gesetzt, Steam läuft. Beim nächsten Installieren oder von Hand: Eigenschaften > Startoptionen: -dorf-multiplayer' 'Not set, Steam is running. Next installation, or by hand: Properties > Launch options: -dorf-multiplayer') }
            'steam-busy' { Write-Caution (L 'Nicht gesetzt, Steam hat sich nicht beenden lassen. Von Hand: Eigenschaften > Startoptionen: -dorf-multiplayer' 'Not set, Steam did not close. By hand: Properties > Launch options: -dorf-multiplayer') }
            default { Write-Caution (L 'Nicht gesetzt (Steam-Einstellungen nicht gefunden). Von Hand: Eigenschaften > Startoptionen: -dorf-multiplayer' 'Not set (Steam settings not found). By hand: Properties > Launch options: -dorf-multiplayer') }
        }
        if ($launchOption) { Write-InstallRecord $Game $version $bepInExByInstaller ((-not $NoShortcuts) -and [bool] $steam) $true }
    }

    Write-Blank
    Write-Done (L 'Dorfgemeinschaft ist installiert.' 'Dorfgemeinschaft is installed.')
    if ($launchOption) {
        Write-Note (L 'Zum Mitspielen: Dorfromantik starten, im Hauptmenü rechts auf "Mehrspieler" und Freunde einladen.' 'To play: start Dorfromantik, choose "Multiplayer" at the right edge of the main menu and invite friends.')
    }
    elseif ($shortcut) {
        Write-Note ((L 'Zum Mitspielen: "{0}" starten, im Hauptmenü rechts auf "Mehrspieler" und Freunde einladen.' 'To play: start "{0}", choose "Multiplayer" at the right edge of the main menu and invite friends.') -f $shortcut)
    }
    else {
        Write-Note (L 'Zum Mitspielen: in Steam die Startoption -dorf-multiplayer setzen oder in BepInEx\config\dorfgemeinschaft.cfg Enabled = true.' 'To play: add the Steam launch option -dorf-multiplayer or set Enabled = true in BepInEx\config\dorfgemeinschaft.cfg.')
    }
    Write-Note (L 'Wer eingeladen wird, nimmt die Einladung einfach in Steam an.' 'Invited friends simply accept the invitation in Steam.')
    if (-not $launchOption) { Write-Note (L 'Normal gestartet bleibt das Spiel wie gewohnt.' 'Started normally, the game stays as it was.') }
    if ($Restart) { Start-MultiplayerGame $steam }
    return 0
}

function Start-MultiplayerGame([string] $Steam) {
    if (-not $Steam) {
        Write-Caution (L 'Steam nicht gefunden; bitte das Spiel selbst starten.' 'Steam not found; please start the game yourself.')
        return
    }
    # Steam notices a few seconds after the game's process has ended that it is closed; a start before
    # that fails with "game is already running".
    if (-not (Wait-SteamGameClosed 60)) {
        Write-Caution (L 'Steam meldet das Spiel noch als laufend. Meldet Steam "Spiel läuft bereits", einfach "Dorfromantik - Mehrspieler" erneut starten.' 'Steam still reports the game as running. If Steam says "game is already running", just start "Dorfromantik - Multiplayer" again.')
    }
    Write-Note (L 'Das Spiel startet im Mehrspielermodus.' 'The game starts in multiplayer mode.')
    Start-SteamAsUser $Steam $script:ShortcutArguments "steam://rungameid/$($script:AppId)"
}

# True once neither a game process runs nor Steam counts the game as running (HKCU\...\Apps\<id>, Running).
function Wait-SteamGameClosed([int] $Seconds) {
    $key = "HKCU:\Software\Valve\Steam\Apps\$($script:AppId)"
    $name = [System.IO.Path]::GetFileNameWithoutExtension($script:GameExe)
    for ($i = 0; $i -lt $Seconds; $i++) {
        $values = Get-ItemProperty -Path $key -ErrorAction SilentlyContinue
        $running = $values -and $values.PSObject.Properties['Running'] -and $values.Running -ne 0
        if (-not $running -and -not (Get-Process -Name $name -ErrorAction SilentlyContinue)) {
            # Steam writes the flag before it has finished with the session.
            if ($i -gt 0) { Start-Sleep -Seconds 2 }
            return $true
        }
        Start-Sleep -Seconds 1
    }
    return $false
}

# --- Update ------------------------------------------------------------------------------------

# Steam counts every process the game has started as part of the game: as long as the installer the
# mod started runs, Steam refuses to start the game again ("game is already running"). So the update
# goes on in a copy started by Windows' management service (WMI), outside the game's process tree,
# and the process the game started ends at once. Returns the exit code, or $null to go on here.
function Start-DetachedUpdate {
    $problem = Test-UpdateRequest $UpdateUrl $UpdateVersion $UpdateSha256
    if ($problem) { return $null }
    $arguments = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"", '-UpdateUrl', "`"$UpdateUrl`"",
        '-UpdateVersion', $UpdateVersion, '-UpdateSha256', $UpdateSha256, '-WaitForProcessId', $WaitForProcessId,
        '-DataDirectory', "`"$($DataDirectory.TrimEnd('\'))`"", '-Detached')
    if ($GamePath) { $arguments += @('-GamePath', "`"$($GamePath.TrimEnd('\'))`"") }
    $commandLine = "`"$(Join-Path $PSHOME 'powershell.exe')`" " + ($arguments -join ' ')
    try {
        $startup = New-CimInstance -ClassName Win32_ProcessStartup -ClientOnly -Property @{ ShowWindow = [uint16] 1 }
        $result = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{
            CommandLine = $commandLine; CurrentDirectory = $DataDirectory; ProcessStartupInformation = $startup }
    }
    catch {
        return $null
    }
    if ($result.ReturnValue -ne 0) { return $null }
    return 0
}

# Runs from the copy in the game's plugin folder, started by the mod. The new package brings its
# own installer, which does the actual installation; this one only fetches and checks it.
function Update-Mod {
    $problem = Test-UpdateRequest $UpdateUrl $UpdateVersion $UpdateSha256
    if ($problem) { Stop-Installer ((L 'Ungültige Update-Anfrage ({0}).' 'Invalid update request ({0}).') -f $problem) }
    $game = if ($GamePath) { [System.IO.Path]::GetFullPath($GamePath) } else { Get-GameFromInstallerCopy $PSScriptRoot }
    if (-not (Test-GameFolder $game)) {
        Stop-Installer (L 'Spielordner nicht gefunden. Bitte das neue Paket von der Release-Seite laden und Install.cmd starten.' 'Game folder not found. Please download the new package from the release page and run Install.cmd.')
    }

    Write-Step ((L 'Update auf Dorfgemeinschaft {0}' 'Updating to Dorfgemeinschaft {0}') -f $UpdateVersion)
    $name = "Dorfgemeinschaft-$UpdateVersion"
    $updates = Join-Path $DataDirectory 'updates'
    $archive = Join-Path $updates "$name.zip"
    $folder = Join-Path $updates $name
    Save-Download $UpdateUrl $archive $UpdateSha256 1
    Write-Done (L 'Heruntergeladen und geprüft.' 'Downloaded and verified.')

    if (Test-Path -LiteralPath $folder) { Remove-Item -LiteralPath $folder -Recurse -Force }
    Expand-ArchiveSafely $archive $updates @($name) $name
    $installer = Join-Path $folder 'installer\Dorfgemeinschaft.Installer.ps1'
    if (-not (Test-Path -LiteralPath $installer -PathType Leaf)) {
        Stop-Installer ((L 'Im Paket {0} fehlt der Installer.' 'The package {0} has no installer.') -f $name)
    }

    if ($WaitForProcessId -gt 0) {
        $process = Get-Process -Id $WaitForProcessId -ErrorAction SilentlyContinue
        if ($process -and $process.ProcessName -eq [System.IO.Path]::GetFileNameWithoutExtension($script:GameExe)) {
            Write-Note (L 'Warte, bis das Spiel geschlossen ist …' 'Waiting for the game to close …')
            if (-not $process.WaitForExit(120000)) {
                Stop-Installer (L 'Das Spiel läuft noch. Bitte schließen und das Update im Mehrspieler-Menü erneut starten.' 'The game is still running. Please close it and start the update again from the multiplayer menu.')
            }
        }
    }

    $record = Read-InstallRecord $game
    $arguments = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$installer`"", '-GamePath', "`"$game`"",
        '-DataDirectory', "`"$DataDirectory`"", '-Yes', '-Restart')
    if ($record['Shortcuts'] -eq 'false') { $arguments += '-NoShortcuts' }
    if ($record['LaunchOption'] -eq 'false') { $arguments += '-NoLaunchOption' }
    $powershell = Join-Path $PSHOME 'powershell.exe'
    $child = Start-Process -FilePath $powershell -ArgumentList $arguments -NoNewWindow -Wait -PassThru
    Remove-Item -LiteralPath $folder -Recurse -Force -ErrorAction SilentlyContinue
    if ($child.ExitCode -eq 0) { Remove-Item -LiteralPath $archive -Force -ErrorAction SilentlyContinue }
    return $child.ExitCode
}

# --- Uninstall ---------------------------------------------------------------------------------

function Uninstall-Mod([string] $Game) {
    $record = Read-InstallRecord $Game
    $plugins = Join-Path $Game 'BepInEx\plugins'
    $otherPlugins = @(Get-ChildItem -LiteralPath $plugins -Force -ErrorAction SilentlyContinue | Where-Object { $_.Name -ne 'Dorfgemeinschaft' })
    $patchers = @(Get-ChildItem -LiteralPath (Join-Path $Game 'BepInEx\patchers') -Recurse -File -Force -ErrorAction SilentlyContinue)
    $removeBepInEx = ($record['BepInExInstalledByInstaller'] -eq 'true') -and $otherPlugins.Count -eq 0 -and $patchers.Count -eq 0

    $steam = Get-SteamRoot
    $launchSet = if ($NoLaunchOption) { $null } else { Test-SteamLaunchOptionSet $steam }

    if ($null -eq $script:UiQueue) {
        Write-Step ((L 'Dorfgemeinschaft wird entfernt aus:' 'Removing Dorfgemeinschaft from:'))
        Write-Note $Game
        if ($launchSet) {
            Write-Note (L '- die Startoption -dorf-multiplayer in Steam wird entfernt' '- the launch option -dorf-multiplayer is removed from Steam')
            if (Test-SteamRunning) { Write-Note (L '  (Steam wird dafür kurz beendet und wieder gestartet)' '  (Steam is closed for a moment and started again)') }
        }
        if ($removeBepInEx) { Write-Note (L '- BepInEx wird ebenfalls entfernt (keine anderen Mods).' '- BepInEx is removed as well (no other mods).') }
        elseif (Test-Path -LiteralPath (Join-Path $Game 'winhttp.dll')) { Write-Note (L '- BepInEx bleibt (andere Mods oder vorher schon installiert).' '- BepInEx stays (other mods, or installed before).') }
        if (-not (Confirm-Step (L 'Fortfahren?' 'Continue?'))) { return 2 }
    }
    else {
        Write-Step (L 'Dateien entfernen' 'Removing files')
    }

    $saved = 0
    if (-not $RemoveData) { $saved = Save-Groups $Game }
    elseif (Test-Path -LiteralPath (Get-SavedGroupsFolder)) { Remove-Item -LiteralPath (Get-SavedGroupsFolder) -Recurse -Force }

    foreach ($path in @('BepInEx\plugins\Dorfgemeinschaft', 'BepInEx\Dorfgemeinschaft', 'BepInEx\config\dorfgemeinschaft.cfg')) {
        $full = Join-Path $Game $path
        if (Test-Path -LiteralPath $full) { Remove-Item -LiteralPath $full -Recurse -Force }
    }
    if ($removeBepInEx) {
        foreach ($name in $script:BepInExRootFiles) {
            $full = Join-Path $Game $name
            if (Test-Path -LiteralPath $full) { Remove-Item -LiteralPath $full -Force }
        }
        Remove-Item -LiteralPath (Join-Path $Game 'BepInEx') -Recurse -Force -ErrorAction SilentlyContinue
    }
    $shortcuts = if ($NoShortcuts) { 0 } else { Remove-MultiplayerShortcuts }
    if ($launchSet) {
        $result = Update-SteamLaunchOption $steam -Remove -MayCloseSteam
        if ($result -eq 'changed') { Write-Done (L 'Startoption in Steam entfernt.' 'Launch option removed from Steam.') }
        elseif ($result -ne 'unchanged') { Write-Caution (L 'Die Startoption in Steam bitte von Hand entfernen (Eigenschaften > Startoptionen).' 'Please remove the launch option in Steam by hand (Properties > Launch options).') }
    }

    Write-Blank
    Write-Done (L 'Dorfgemeinschaft ist entfernt.' 'Dorfgemeinschaft has been removed.')
    if ($shortcuts -gt 0) { Write-Note (L 'Verknüpfungen entfernt.' 'Shortcuts removed.') }
    if ($saved -gt 0) {
        Write-Note ((L '{0} Gruppe(n) gesichert in {1}; eine neue Installation stellt sie wieder her.' '{0} group(s) saved in {1}; a new installation restores them.') -f $saved, (Get-SavedGroupsFolder))
    }
    return 0
}

# --- Window ------------------------------------------------------------------------------------

# What the window shows before an installation; the console prints the same while it asks.
function Get-InstallSummary([string] $Game) {
    $root = Get-PackageRoot
    $steam = Get-SteamRoot
    $record = Read-InstallRecord $Game
    return [pscustomobject]@{
        Version = Get-PackageVersion $root
        Installed = $record['Version']
        Plugin = Test-Path -LiteralPath (Join-Path $Game 'BepInEx\plugins\Dorfgemeinschaft\Dorfgemeinschaft.dll')
        BepInEx = Get-BepInExState $Game
        Corlibs = (Get-Corlibs $Game (Get-CorlibHashes $root)).Origin
        Steam = $steam
        # -NoLaunchOption: Steam's settings stay out of it, also when uninstalling.
        LaunchSet = if ($NoLaunchOption) { $null } else { Test-SteamLaunchOptionSet $steam }
        BepInExStays = -not (($record['BepInExInstalledByInstaller'] -eq 'true') -and
            @(Get-ChildItem -LiteralPath (Join-Path $Game 'BepInEx\plugins') -Force -ErrorAction SilentlyContinue | Where-Object { $_.Name -ne 'Dorfgemeinschaft' }).Count -eq 0 -and
            @(Get-ChildItem -LiteralPath (Join-Path $Game 'BepInEx\patchers') -Recurse -File -Force -ErrorAction SilentlyContinue).Count -eq 0)
    }
}

# The window's work, in its second runspace: the same steps as the console, the lines go to the
# window. Ends with a 'finished' line carrying the exit code.
function Invoke-WindowTask([string] $Action) {
    $code = 1
    try {
        $game = Resolve-Game
        Assert-GameClosed
        if ($Action -eq 'uninstall') {
            $code = Uninstall-Mod $game
        }
        else {
            Assert-Package (Get-PackageRoot)
            Assert-UnityVersion $game
            $code = Install-Mod $game
        }
    }
    catch {
        $exception = $_.Exception
        $text = if ($exception.Data.Contains('DorfgemeinschaftMessage')) { $exception.Message }
            else { ((L 'Unerwarteter Fehler: {0}' 'Unexpected error: {0}') -f $exception.Message) }
        if (-not $exception.Data.Contains('DorfgemeinschaftMessage') -and $script:UiLog) {
            try { [System.IO.File]::AppendAllText($script:UiLog, $_.ScriptStackTrace + "`r`n", $script:Utf8) } catch { Write-Verbose 'No log.' }
        }
        $null = Send-Ui 'error' $text
        $code = 1
    }
    finally {
        Remove-Item -LiteralPath (Join-Path $DataDirectory 'work') -Recurse -Force -ErrorAction SilentlyContinue
    }
    $null = Send-Ui 'finished' ([string] $code)
}

# --- Main --------------------------------------------------------------------------------------

function Invoke-Main {
    New-Item -ItemType Directory -Path $DataDirectory -Force | Out-Null
    # The mod starts updates from inside the plugin folder, which the installation replaces.
    [Environment]::CurrentDirectory = $DataDirectory
    Set-Location -LiteralPath $DataDirectory
    $updating = [bool] $UpdateUrl
    if ($updating -and -not $Detached) {
        $handedOver = Start-DetachedUpdate
        if ($null -ne $handedOver) { return $handedOver }
        # Without WMI the update runs here; the game may then have to be started by hand.
    }
    # An update runs the new installer, which keeps installer.log; this part logs on its own.
    $log = Join-Path $DataDirectory $(if ($updating) { 'update.log' } else { 'installer.log' })
    $transcript = $false
    try {
        Start-Transcript -Path $log -Append | Out-Null
        $transcript = $true
    }
    catch {
        Write-Verbose 'No transcript.'
    }
    $code = 1
    if (($Gui -or $UiPreview) -and -not $updating) {
        if ($transcript) { Stop-Transcript | Out-Null }
        $window = Join-Path $PSScriptRoot 'Dorfgemeinschaft.InstallerWindow.ps1'
        try {
            . $window
            return (Show-InstallerWindow)
        }
        catch {
            Write-Warning $_.Exception.Message
            if ($UiPreview) { return 1 }
            # Without a window (no WPF): the console, visible again.
            $arguments = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"", '-PauseAtEnd', '-DataDirectory', "`"$DataDirectory`"")
            if ($Uninstall) { $arguments += '-Uninstall' }
            if ($GamePath) { $arguments += @('-GamePath', "`"$GamePath`"") }
            Start-Process -FilePath (Join-Path $PSHOME 'powershell.exe') -ArgumentList $arguments
            return 0
        }
    }
    try {
        Write-Host ''
        Write-Host (L 'Dorfgemeinschaft - Koop-Mehrspieler für Dorfromantik (inoffiziell)' 'Dorfgemeinschaft - co-op multiplayer for Dorfromantik (unofficial)') -ForegroundColor White
        if ($updating) {
            $code = Update-Mod
            return $code
        }
        if (-not $Uninstall) { Assert-Package (Get-PackageRoot) }
        $game = Resolve-Game
        Assert-GameClosed
        if (-not (Test-WriteAccess $game)) {
            if (Test-Administrator) { Stop-Installer ((L 'Keine Schreibrechte in "{0}".' 'No write access to "{0}".') -f $game) }
            $code = Invoke-Elevated $game
            return $code
        }
        if ($Uninstall) {
            $code = Uninstall-Mod $game
        }
        else {
            Assert-UnityVersion $game
            $code = Install-Mod $game
        }
        if ($code -eq 2) { Write-Note (L 'Abgebrochen, nichts geändert.' 'Cancelled, nothing changed.') }
    }
    catch {
        $exception = $_.Exception
        Write-Host ''
        if ($exception.Data.Contains('DorfgemeinschaftMessage')) {
            Write-Host $exception.Message -ForegroundColor Red
        }
        else {
            Write-Host ((L 'Unerwarteter Fehler: {0}' 'Unexpected error: {0}') -f $exception.Message) -ForegroundColor Red
            Write-Host $_.ScriptStackTrace
        }
        Write-Note ((L 'Protokoll: {0}' 'Log: {0}') -f $log)
        if ($updating) {
            Write-Note ((L 'Neue Version von Hand: {0}' 'New version by hand: {0}') -f 'https://github.com/NilsMorczinietz/dorfgemeinschaft/releases')
        }
        $code = 1
    }
    finally {
        if ($transcript) { Stop-Transcript | Out-Null }
        Remove-Item -LiteralPath (Join-Path $DataDirectory 'work') -Recurse -Force -ErrorAction SilentlyContinue
        # Started by the game, the window closes by itself on success and waits after an error.
        if ($updating -and $code -eq 0) { Start-Sleep -Seconds 3 }
        if ($PauseAtEnd -or ($updating -and $code -ne 0)) {
            Write-Host ''
            Read-Host (L 'Zum Schließen Enter drücken' 'Press Enter to close') | Out-Null
        }
    }
    return $code
}

# Dot-sourcing (tests) only defines the functions.
if ($MyInvocation.InvocationName -ne '.') {
    exit (Invoke-Main)
}
