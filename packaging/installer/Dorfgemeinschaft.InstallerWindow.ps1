#Requires -Version 5.1
# The installer's window: the same steps as the console (Dorfgemeinschaft.Installer.ps1), in the
# look of Dorfromantik's menus - the green of its meadows, white heavy letters, beveled panels and
# buttons with pointed ends. Drawn entirely here (no pictures, no fonts of the game). Dot-sourced by
# the installer for -Gui and -UiPreview; the work runs in a second runspace so the window stays
# responsive, its lines arrive through Send-Ui.
Set-StrictMode -Version 3.0

$script:WindowXaml = @'
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Width="1040" Height="740" WindowStyle="None" AllowsTransparency="True" Background="Transparent"
        ResizeMode="NoResize" WindowStartupLocation="CenterScreen" UseLayoutRounding="True"
        FontFamily="Segoe UI" Foreground="White" TextOptions.TextFormattingMode="Ideal">
  <Window.Resources>
    <SolidColorBrush x:Key="Meadow" Color="#7A9442"/>
    <SolidColorBrush x:Key="Shade" Color="#6B8439"/>
    <SolidColorBrush x:Key="Strip" Color="#97B062"/>
    <SolidColorBrush x:Key="Soft" Color="#E4EBD2"/>
    <SolidColorBrush x:Key="Pale" Color="#E8EED6"/>
    <SolidColorBrush x:Key="Ink" Color="#26301A"/>
    <SolidColorBrush x:Key="Brick" Color="#B65A3F"/>

    <Style x:Key="Title" TargetType="TextBlock">
      <Setter Property="FontWeight" Value="Black"/>
      <Setter Property="FontSize" Value="40"/>
      <Setter Property="TextWrapping" Value="NoWrap"/>
      <Setter Property="TextTrimming" Value="CharacterEllipsis"/>
    </Style>
    <Style x:Key="Lead" TargetType="TextBlock">
      <Setter Property="FontWeight" Value="Bold"/>
      <Setter Property="FontSize" Value="18"/>
      <Setter Property="LineHeight" Value="26"/>
      <Setter Property="TextWrapping" Value="Wrap"/>
      <Setter Property="Margin" Value="0,10,0,0"/>
    </Style>
    <Style x:Key="Line" TargetType="TextBlock">
      <Setter Property="FontWeight" Value="SemiBold"/>
      <Setter Property="FontSize" Value="16"/>
      <Setter Property="LineHeight" Value="22"/>
      <Setter Property="TextWrapping" Value="Wrap"/>
      <Setter Property="Foreground" Value="{StaticResource Soft}"/>
    </Style>

    <ControlTemplate x:Key="StripTemplate" TargetType="ContentControl">
      <Grid Height="44">
        <Path Stretch="Fill" Fill="{StaticResource Strip}" Data="M 10,0 L 590,0 L 600,22 L 590,44 L 10,44 L 0,22 Z"/>
        <ContentPresenter VerticalAlignment="Center" Margin="22,0,22,2" TextElement.FontWeight="Bold" TextElement.FontSize="21"/>
      </Grid>
    </ControlTemplate>

    <Style x:Key="GameButton" TargetType="Button">
      <Setter Property="Foreground" Value="White"/>
      <Setter Property="FontWeight" Value="Bold"/>
      <Setter Property="FontSize" Value="19"/>
      <Setter Property="Height" Value="56"/>
      <Setter Property="MinWidth" Value="190"/>
      <Setter Property="Padding" Value="30,0,30,2"/>
      <Setter Property="Margin" Value="18,0,0,0"/>
      <Setter Property="Cursor" Value="Hand"/>
      <Setter Property="Focusable" Value="True"/>
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="Button">
            <Grid Background="Transparent">
              <Path x:Name="Shape" Stretch="Fill" Fill="#8AA352" Data="M 14,0 L 186,0 L 200,28 L 186,56 L 14,56 L 0,28 Z"/>
              <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" Margin="{TemplateBinding Padding}"/>
            </Grid>
            <ControlTemplate.Triggers>
              <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Shape" Property="Fill" Value="#9DB867"/></Trigger>
              <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="Shape" Property="Fill" Value="#9DB867"/></Trigger>
              <Trigger Property="IsPressed" Value="True"><Setter TargetName="Shape" Property="Fill" Value="#7F984A"/></Trigger>
              <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value="0.45"/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
    <Style x:Key="PrimaryButton" TargetType="Button" BasedOn="{StaticResource GameButton}">
      <Setter Property="Foreground" Value="{StaticResource Ink}"/>
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="Button">
            <Grid Background="Transparent">
              <Path x:Name="Shape" Stretch="Fill" Fill="#E8EED6" Data="M 14,0 L 186,0 L 200,28 L 186,56 L 14,56 L 0,28 Z"/>
              <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" Margin="{TemplateBinding Padding}"/>
            </Grid>
            <ControlTemplate.Triggers>
              <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Shape" Property="Fill" Value="#FAFCF3"/></Trigger>
              <Trigger Property="IsPressed" Value="True"><Setter TargetName="Shape" Property="Fill" Value="#D5DFBC"/></Trigger>
              <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value="0.45"/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
    <Style x:Key="SmallButton" TargetType="Button" BasedOn="{StaticResource GameButton}">
      <Setter Property="Height" Value="40"/>
      <Setter Property="MinWidth" Value="130"/>
      <Setter Property="FontSize" Value="16"/>
      <Setter Property="Padding" Value="22,0,22,2"/>
    </Style>
    <Style x:Key="CloseButton" TargetType="Button">
      <Setter Property="Cursor" Value="Hand"/>
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="Button">
            <Grid Width="40" Height="40" Background="Transparent">
              <Path x:Name="Shape" Stretch="Fill" Margin="2,4" Stroke="White" StrokeThickness="2.5" Data="M 10,0 L 30,0 L 40,17 L 30,34 L 10,34 L 0,17 Z"/>
              <Path Data="M 0,0 L 10,10 M 10,0 L 0,10" Stroke="White" StrokeThickness="2.5" StrokeStartLineCap="Round" StrokeEndLineCap="Round"
                    HorizontalAlignment="Center" VerticalAlignment="Center"/>
            </Grid>
            <ControlTemplate.Triggers>
              <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Shape" Property="Fill" Value="#33FFFFFF"/></Trigger>
              <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value="0.35"/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
    <Style x:Key="GameCheck" TargetType="CheckBox">
      <Setter Property="Foreground" Value="White"/>
      <Setter Property="Cursor" Value="Hand"/>
      <Setter Property="Margin" Value="0,10,0,0"/>
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="CheckBox">
            <Grid Background="Transparent">
              <Grid.ColumnDefinitions><ColumnDefinition Width="Auto"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions>
              <Grid Width="30" Height="26" VerticalAlignment="Top" Margin="0,1,14,0">
                <Path x:Name="Box" Stretch="Fill" Stroke="White" StrokeThickness="2.5" Fill="Transparent" Data="M 7.5,0 L 22.5,0 L 30,13 L 22.5,26 L 7.5,26 L 0,13 Z"/>
                <Path x:Name="Mark" Data="M 0,6 L 5,11 L 14,1" Stroke="#4F6528" StrokeThickness="3.2" StrokeStartLineCap="Round" StrokeEndLineCap="Round"
                      StrokeLineJoin="Round" HorizontalAlignment="Center" VerticalAlignment="Center" Visibility="Collapsed"/>
              </Grid>
              <ContentPresenter Grid.Column="1" VerticalAlignment="Top"/>
            </Grid>
            <ControlTemplate.Triggers>
              <Trigger Property="IsChecked" Value="True">
                <Setter TargetName="Box" Property="Fill" Value="White"/>
                <Setter TargetName="Mark" Property="Visibility" Value="Visible"/>
              </Trigger>
              <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Box" Property="Stroke" Value="#F4F8EA"/></Trigger>
              <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value="0.55"/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
  </Window.Resources>

  <Grid x:Name="Root" Margin="20">
    <Path Fill="{StaticResource Meadow}" Data="M 34,0 L 966,0 L 1000,34 L 1000,666 L 966,700 L 34,700 L 0,666 L 0,34 Z">
      <Path.Effect><DropShadowEffect BlurRadius="22" ShadowDepth="3" Opacity="0.4"/></Path.Effect>
    </Path>
    <Path Fill="{StaticResource Shade}" Data="M 34,0 L 330,0 L 330,700 L 34,700 L 0,666 L 0,34 Z"/>
    <Rectangle Width="22" HorizontalAlignment="Left" Margin="330,0,0,0">
      <Rectangle.Fill>
        <LinearGradientBrush StartPoint="0,0" EndPoint="1,0">
          <GradientStop Color="#38000000" Offset="0"/>
          <GradientStop Color="#00000000" Offset="1"/>
        </LinearGradientBrush>
      </Rectangle.Fill>
    </Rectangle>

    <Grid>
      <Grid.ColumnDefinitions><ColumnDefinition Width="330"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions>

      <Grid x:Name="Brand" Margin="44,52,24,34">
        <Grid.RowDefinitions><RowDefinition Height="Auto"/><RowDefinition Height="Auto"/><RowDefinition Height="Auto"/><RowDefinition Height="*"/><RowDefinition Height="Auto"/></Grid.RowDefinitions>
        <Viewbox Width="132" Height="132" HorizontalAlignment="Left">
          <Canvas Width="120" Height="120">
            <Path Fill="White" Data="M 30,4 L 90,4 L 120,56 L 90,108 L 30,108 L 0,56 Z" Canvas.Top="6"/>
            <Ellipse Fill="#6B8439" Width="22" Height="22" Canvas.Left="36" Canvas.Top="30"/>
            <Path Fill="#6B8439" Data="M 25,92 C 25,70 33,58 47,58 C 61,58 69,70 69,92 Z"/>
            <Ellipse Fill="#9DB867" Width="18" Height="18" Canvas.Left="66" Canvas.Top="38"/>
            <Path Fill="#9DB867" Data="M 59,92 C 59,75 65,64 75,64 C 86,64 95,75 95,92 Z"/>
          </Canvas>
        </Viewbox>
        <TextBlock Grid.Row="1" Margin="0,26,0,0" FontWeight="Black" FontSize="30" LineHeight="35" LineStackingStrategy="BlockLineHeight">DORF<LineBreak/>GEMEINSCHAFT</TextBlock>
        <TextBlock Grid.Row="2" x:Name="Tagline" Margin="0,12,0,0" Style="{StaticResource Line}" FontSize="17"/>
        <TextBlock Grid.Row="4" x:Name="Footer" Style="{StaticResource Line}" FontSize="14" LineHeight="20" Opacity="0.85"/>
      </Grid>

      <Grid Grid.Column="1" Margin="52,42,46,34">
        <Button x:Name="CloseButton" Style="{StaticResource CloseButton}" HorizontalAlignment="Right" VerticalAlignment="Top" Margin="0,-14,-22,0" Panel.ZIndex="2"/>

        <Grid x:Name="SetupPage">
          <Grid.RowDefinitions><RowDefinition Height="Auto"/><RowDefinition Height="Auto"/><RowDefinition Height="*"/><RowDefinition Height="Auto"/><RowDefinition Height="Auto"/></Grid.RowDefinitions>
          <TextBlock x:Name="SetupTitle" Style="{StaticResource Title}" Margin="0,0,40,0"/>
          <TextBlock Grid.Row="1" x:Name="SetupLead" Style="{StaticResource Lead}"/>
          <StackPanel Grid.Row="2" Margin="0,20,0,0">
            <ContentControl x:Name="FolderHeading" Template="{StaticResource StripTemplate}"/>
            <Grid Margin="22,10,0,0">
              <Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
              <TextBlock x:Name="FolderText" Style="{StaticResource Line}" TextWrapping="NoWrap" TextTrimming="CharacterEllipsis" VerticalAlignment="Center"/>
              <Button Grid.Column="1" x:Name="FolderButton" Style="{StaticResource SmallButton}"/>
            </Grid>
            <ContentControl x:Name="PlanHeading" Template="{StaticResource StripTemplate}" Margin="0,18,0,0"/>
            <StackPanel x:Name="PlanList" Margin="22,4,0,0"/>
          </StackPanel>
          <Border Grid.Row="3" x:Name="NoticeBox" Background="#33000000" CornerRadius="3" Padding="16,9" Margin="0,8,0,0" Visibility="Collapsed">
            <TextBlock x:Name="NoticeText" Style="{StaticResource Line}" Foreground="White"/>
          </Border>
          <StackPanel Grid.Row="4" Orientation="Horizontal" HorizontalAlignment="Right" Margin="0,18,0,0">
            <Button x:Name="CancelButton" Style="{StaticResource GameButton}" IsCancel="True"/>
            <Button x:Name="StartButton" Style="{StaticResource PrimaryButton}" IsDefault="True"/>
          </StackPanel>
        </Grid>

        <Grid x:Name="WorkPage" Visibility="Collapsed">
          <Grid.RowDefinitions><RowDefinition Height="Auto"/><RowDefinition Height="Auto"/><RowDefinition Height="*"/><RowDefinition Height="Auto"/></Grid.RowDefinitions>
          <TextBlock x:Name="WorkTitle" Style="{StaticResource Title}" Margin="0,0,40,0"/>
          <TextBlock Grid.Row="1" x:Name="WorkLead" Style="{StaticResource Lead}"/>
          <ScrollViewer Grid.Row="2" x:Name="StepScroll" Margin="0,22,0,0" VerticalScrollBarVisibility="Hidden">
            <StackPanel x:Name="StepList"/>
          </ScrollViewer>
          <StackPanel Grid.Row="3" x:Name="ProgressArea" Margin="0,14,0,4" Visibility="Hidden">
            <TextBlock x:Name="ProgressText" Style="{StaticResource Line}" Margin="0,0,0,8"/>
            <Grid Height="20">
              <Border Background="#5C7431" CornerRadius="10"/>
              <Border x:Name="ProgressFill" Background="{StaticResource Pale}" CornerRadius="10" HorizontalAlignment="Left" Width="0"/>
            </Grid>
          </StackPanel>
        </Grid>

        <Grid x:Name="EndPage" Visibility="Collapsed">
          <Grid.RowDefinitions><RowDefinition Height="Auto"/><RowDefinition Height="Auto"/><RowDefinition Height="*"/><RowDefinition Height="Auto"/></Grid.RowDefinitions>
          <TextBlock x:Name="EndTitle" Style="{StaticResource Title}" Margin="0,0,40,0"/>
          <TextBlock Grid.Row="1" x:Name="EndLead" Style="{StaticResource Lead}"/>
          <StackPanel Grid.Row="2" x:Name="EndList" Margin="0,22,0,0"/>
          <StackPanel Grid.Row="3" Orientation="Horizontal" HorizontalAlignment="Right" Margin="0,18,0,0">
            <Button x:Name="EndSecondButton" Style="{StaticResource GameButton}"/>
            <Button x:Name="EndButton" Style="{StaticResource PrimaryButton}"/>
          </StackPanel>
        </Grid>
      </Grid>
    </Grid>
  </Grid>
</Window>
'@

# Hexagon bullets of the lists: a point (plan), the step at work, done, failed.
function New-HexMark([string] $Kind) {
    $grid = New-Object System.Windows.Controls.Grid
    $grid.Width = 22
    $grid.Height = 19
    $grid.VerticalAlignment = 'Top'
    $grid.Margin = '0,3,14,0'
    $shape = New-Object System.Windows.Shapes.Path
    $shape.Data = [System.Windows.Media.Geometry]::Parse('M 5.5,0 L 16.5,0 L 22,9.5 L 16.5,19 L 5.5,19 L 0,9.5 Z')
    $shape.Stretch = 'Fill'
    $converter = New-Object System.Windows.Media.BrushConverter
    switch ($Kind) {
        'point' { $shape.Fill = $converter.ConvertFrom('#C9D8A4'); $grid.Width = 14; $grid.Height = 12; $grid.Margin = '4,6,18,0' }
        'active' { $shape.Fill = $converter.ConvertFrom('#E8EED6') }
        'done' { $shape.Fill = [System.Windows.Media.Brushes]::White }
        'failed' { $shape.Fill = $converter.ConvertFrom('#B65A3F') }
        'notice' { $shape.Fill = $converter.ConvertFrom('#E9C46A'); $grid.Width = 14; $grid.Height = 12; $grid.Margin = '4,6,18,0' }
    }
    [void] $grid.Children.Add($shape)
    if ($Kind -eq 'done' -or $Kind -eq 'failed') {
        $mark = New-Object System.Windows.Shapes.Path
        $mark.Data = [System.Windows.Media.Geometry]::Parse($(if ($Kind -eq 'done') { 'M 0,4.5 L 3.6,8 L 10,1' } else { 'M 0,0 L 8,8 M 8,0 L 0,8' }))
        $mark.Stroke = if ($Kind -eq 'done') { $converter.ConvertFrom('#4F6528') } else { [System.Windows.Media.Brushes]::White }
        $mark.StrokeThickness = 2.4
        $mark.StrokeStartLineCap = 'Round'
        $mark.StrokeEndLineCap = 'Round'
        $mark.HorizontalAlignment = 'Center'
        $mark.VerticalAlignment = 'Center'
        [void] $grid.Children.Add($mark)
    }
    return $grid
}

# One line of a list: its bullet, the text, a smaller line under it.
function New-ListRow([string] $Kind, [string] $Text, [string] $Detail = '') {
    $row = New-Object System.Windows.Controls.DockPanel
    $row.Margin = '0,8,0,0'
    $mark = New-HexMark $Kind
    [System.Windows.Controls.DockPanel]::SetDock($mark, 'Left')
    [void] $row.Children.Add($mark)
    $texts = New-Object System.Windows.Controls.StackPanel
    $main = New-Object System.Windows.Controls.TextBlock
    $main.Text = $Text
    $main.TextWrapping = 'Wrap'
    $main.FontSize = if ($Kind -eq 'point' -or $Kind -eq 'notice') { 16 } else { 18 }
    $main.FontWeight = if ($Kind -eq 'point' -or $Kind -eq 'notice') { [System.Windows.FontWeights]::SemiBold } else { [System.Windows.FontWeights]::Bold }
    [void] $texts.Children.Add($main)
    $sub = New-Object System.Windows.Controls.TextBlock
    $sub.Text = $Detail
    $sub.TextWrapping = 'Wrap'
    $sub.FontSize = 15
    $sub.FontWeight = [System.Windows.FontWeights]::SemiBold
    $sub.Opacity = 0.82
    $sub.Margin = '0,2,0,0'
    $sub.Visibility = if ($Detail) { 'Visible' } else { 'Collapsed' }
    [void] $texts.Children.Add($sub)
    [void] $row.Children.Add($texts)
    return [pscustomobject]@{ Row = $row; Mark = $mark; Text = $main; Detail = $sub }
}

function Set-RowState($Item, [string] $Kind) {
    $index = $Item.Row.Children.IndexOf($Item.Mark)
    $Item.Row.Children.RemoveAt($index)
    $mark = New-HexMark $Kind
    [System.Windows.Controls.DockPanel]::SetDock($mark, 'Left')
    $Item.Row.Children.Insert($index, $mark)
    $Item.Mark = $mark
}

function New-Check([string] $Text, [string] $Hint, [bool] $Checked) {
    $check = New-Object System.Windows.Controls.CheckBox
    $check.Style = $script:Ui.Window.FindResource('GameCheck')
    $check.IsChecked = $Checked
    $content = New-Object System.Windows.Controls.StackPanel
    $main = New-Object System.Windows.Controls.TextBlock
    $main.Text = $Text
    $main.FontSize = 17
    $main.FontWeight = [System.Windows.FontWeights]::Bold
    $main.TextWrapping = 'Wrap'
    [void] $content.Children.Add($main)
    $hintBlock = New-Object System.Windows.Controls.TextBlock
    $hintBlock.Text = $Hint
    $hintBlock.FontSize = 15
    $hintBlock.FontWeight = [System.Windows.FontWeights]::SemiBold
    $hintBlock.Opacity = 0.82
    $hintBlock.TextWrapping = 'Wrap'
    $hintBlock.Margin = '0,1,0,0'
    $hintBlock.Visibility = if ($Hint) { 'Visible' } else { 'Collapsed' }
    [void] $content.Children.Add($hintBlock)
    $check.Content = $content
    return $check
}

function Show-Page([string] $Name) {
    foreach ($page in 'SetupPage', 'WorkPage', 'EndPage') {
        $script:Ui[$page].Visibility = if ($page -eq $Name) { 'Visible' } else { 'Collapsed' }
    }
}

# Reads what is there (game, mod, BepInEx, Steam) and fills the first page with it.
function Update-SetupPage {
    $ui = $script:Ui
    $ui.PlanList.Children.Clear()
    $ui.Checks = @{}
    $ui.FolderText.Text = if ($ui.Game) { $ui.Game } else { L 'Dorfromantik wurde nicht gefunden.' 'Dorfromantik was not found.' }
    $ui.FolderButton.Content = if ($ui.Game) { L 'Ändern' 'Change' } else { L 'Ordner wählen' 'Choose folder' }
    $summary = $null
    if ($ui.Game) {
        try { $summary = if ($ui.Summary) { $ui.Summary } else { Get-InstallSummary $ui.Game } }
        catch { $summary = $null; $ui.Problem = $_.Exception.Message }
    }
    $ui.Summary = $summary
    $steamRunning = if ($ui.Preview) { [bool] $ui.PreviewSteamRunning } else { Test-SteamRunning }

    if ($Uninstall) {
        $ui.SetupTitle.Text = (L 'Entfernen' 'Uninstall').ToUpperInvariant()
        $ui.SetupLead.Text = L 'Dorfgemeinschaft kommt wieder aus dem Spiel. Dorfromantik ist danach wie vorher; deine Spielstände bleiben unberührt.' 'Dorfgemeinschaft is taken out of the game again. Dorfromantik is as before; your saves stay untouched.'
        $ui.PlanHeading.Content = L 'Dabei' 'What happens'
        $ui.StartButton.Content = L 'Entfernen' 'Uninstall'
        if ($summary -and $summary.Plugin) {
            $lines = @(L 'Die Mod und ihre Verknüpfungen werden entfernt.' 'The mod and its shortcuts are removed.')
            $lines += if ($summary.BepInExStays) { L 'BepInEx bleibt (andere Mods oder schon vorher da).' 'BepInEx stays (other mods, or there before).' }
                else { L 'BepInEx wird ebenfalls entfernt, es nutzt sonst keine Mod.' 'BepInEx is removed as well, no other mod uses it.' }
            if ($summary.LaunchSet) {
                $lines += if ($steamRunning) { L 'Die Startoption -dorf-multiplayer kommt aus Steam (Steam wird dafür kurz beendet).' 'The launch option -dorf-multiplayer is taken out of Steam (Steam closes for a moment).' }
                    else { L 'Die Startoption -dorf-multiplayer kommt aus Steam.' 'The launch option -dorf-multiplayer is taken out of Steam.' }
            }
            foreach ($line in $lines) { [void] $ui.PlanList.Children.Add((New-ListRow 'point' $line).Row) }
            $keep = New-Check (L 'Fortschritt der Gruppen aufheben' 'Keep the groups'' progress') (L 'Eine spätere Installation bringt ihn zurück.' 'A later installation brings it back.') (-not $RemoveData)
            [void] $ui.PlanList.Children.Add($keep)
            $ui.Checks.Keep = $keep
        }
        elseif ($ui.Game) {
            [void] $ui.PlanList.Children.Add((New-ListRow 'point' (L 'Dorfgemeinschaft ist hier nicht installiert.' 'Dorfgemeinschaft is not installed here.')).Row)
        }
    }
    else {
        $version = if ($summary) { $summary.Version } else { '' }
        $same = $summary -and $summary.Plugin -and $summary.Installed -eq $summary.Version
        $ui.SetupTitle.Text = $(if ($same) { L 'Schon installiert' 'Already installed' }
            elseif ($summary -and $summary.Plugin) { L 'Aktualisieren' 'Update' }
            else { L 'Installieren' 'Install' }).ToUpperInvariant()
        $ui.SetupLead.Text = if ($same) { (L 'Dorfgemeinschaft {0} ist in diesem Spiel schon eingerichtet. Erneut installieren setzt die Dateien der Mod wieder auf; Gruppen und Spielstände bleiben.' 'Dorfgemeinschaft {0} is already set up in this game. Installing again puts the mod''s files back; groups and saves stay.') -f $summary.Version }
            else { L 'Bis zu vier an einer Landschaft, reihum. Spielstände und Erfolge des normalen Spiels bleiben unberührt.' 'Up to four on one landscape, taking turns. Saves and achievements of the normal game stay untouched.' }
        $ui.PlanHeading.Content = L 'Einrichtung' 'Setup'
        $ui.StartButton.Content = if ($summary -and $summary.Plugin) { L 'Aktualisieren' 'Update' } else { L 'Installieren' 'Install' }
        if ($same) { $ui.StartButton.Content = L 'Erneut installieren' 'Install again' }
        if ($summary) {
            $lines = @()
            if ($summary.BepInEx -eq 'none') { $lines += (L 'Mod-Lader BepInEx {0} von GitHub' 'Mod loader BepInEx {0} from GitHub') -f $script:BepInExVersion }
            if ($summary.Corlibs -eq 'download') { $lines += (L 'Vollständige .NET-Bibliotheken von Unity, einmalig (etwa {0} MB)' 'Complete .NET libraries from Unity, once (about {0} MB)') -f $script:CorlibDownloadMegabytes }
            $lines += if ($summary.Plugin -and $summary.Installed -and $summary.Installed -ne $version) { 'Dorfgemeinschaft {0} → {1}' -f $summary.Installed, $version }
                else { 'Dorfgemeinschaft {0}' -f $version }
            foreach ($line in $lines) { [void] $ui.PlanList.Children.Add((New-ListRow 'point' $line).Row) }

            $shortcutName = [System.IO.Path]::GetFileNameWithoutExtension($script:ShortcutNames[$(if ($script:German) { 0 } else { 1 })])
            $shortcut = New-Check ((L 'Verknüpfung „{0}“' 'Shortcut "{0}"') -f $shortcutName) (L 'Auf dem Desktop und im Startmenü.' 'On the desktop and in the Start menu.') (-not $NoShortcuts)
            $shortcut.IsEnabled = [bool] $summary.Steam
            [void] $ui.PlanList.Children.Add($shortcut)
            $ui.Checks.Shortcut = $shortcut

            if (-not $NoLaunchOption) {
                $hint = if ($summary.LaunchSet -eq $true) { L 'Ist in Steam schon gesetzt.' 'Already set in Steam.' }
                    elseif ($null -eq $summary.LaunchSet) { L 'Steam-Einstellungen nicht gefunden; von Hand: Eigenschaften › Startoptionen.' 'Steam settings not found; by hand: Properties › Launch options.' }
                    elseif ($steamRunning) { L 'Startoption -dorf-multiplayer; Steam startet dafür kurz neu.' 'Launch option -dorf-multiplayer; Steam restarts for a moment.' }
                    else { L 'Startoption -dorf-multiplayer in den Steam-Eigenschaften.' 'Launch option -dorf-multiplayer in the Steam properties.' }
                $launch = New-Check (L 'Aus Steam immer im Mehrspielermodus starten' 'Always start in multiplayer mode from Steam') $hint ($null -ne $summary.LaunchSet)
                $launch.IsEnabled = $summary.LaunchSet -eq $false
                [void] $ui.PlanList.Children.Add($launch)
                $ui.Checks.Launch = $launch
            }
        }
    }
    $ui.Tagline.Text = L 'Koop-Mehrspieler für Dorfromantik' 'Co-op multiplayer for Dorfromantik'
    $ui.Footer.Text = $(if ($ui.PackageVersion) { (L 'Version {0} · inoffiziell' 'Version {0} · unofficial') -f $ui.PackageVersion } else { L 'Inoffiziell' 'Unofficial' }) +
        "`n" + (L 'Kein Produkt von Toukana Interactive' 'Not a product of Toukana Interactive')
    Update-Readiness
}

# Whether the button may start: a game folder, nothing in the way, the game closed.
function Update-Readiness {
    $ui = $script:Ui
    $notice = $null
    $gameRunning = if ($ui.Preview) { [bool] $ui.PreviewGameRunning } else { [bool] (Get-Process -Name ([System.IO.Path]::GetFileNameWithoutExtension($script:GameExe)) -ErrorAction SilentlyContinue) }
    if ($ui.Problem) { $notice = $ui.Problem }
    elseif (-not $ui.Game) { $notice = L 'Bitte den Ordner wählen, in dem Dorfromantik.exe liegt.' 'Please choose the folder that holds Dorfromantik.exe.' }
    elseif ($gameRunning) { $notice = L 'Dorfromantik läuft noch. Bitte das Spiel schließen, dann geht es weiter.' 'Dorfromantik is still running. Please close the game to go on.' }
    elseif ($Uninstall -and -not ($ui.Summary -and $ui.Summary.Plugin)) { $notice = '' }
    $ui.StartButton.IsEnabled = ($null -eq $notice)
    $ui.NoticeText.Text = if ($notice) { $notice } else { '' }
    $ui.NoticeBox.Visibility = if ($notice) { 'Visible' } else { 'Collapsed' }
}

function Select-GameFolder {
    Add-Type -AssemblyName System.Windows.Forms
    $dialog = New-Object System.Windows.Forms.FolderBrowserDialog
    $dialog.Description = L 'Ordner von Dorfromantik (mit Dorfromantik.exe)' 'Dorfromantik''s folder (containing Dorfromantik.exe)'
    $dialog.ShowNewFolderButton = $false
    if ($script:Ui.Game) { $dialog.SelectedPath = $script:Ui.Game }
    if ($dialog.ShowDialog() -ne [System.Windows.Forms.DialogResult]::OK) { return }
    $path = $dialog.SelectedPath
    $script:Ui.Problem = $null
    if (Test-GameFolder $path) {
        $script:Ui.Game = [System.IO.Path]::GetFullPath($path)
        $script:Ui.Summary = $null
    }
    else {
        $script:Ui.Problem = (L 'In „{0}“ liegt kein Dorfromantik.' 'There is no Dorfromantik in "{0}".') -f $path
    }
    Update-SetupPage
}

# The button was pressed: the work starts in its own runspace, the window follows its lines.
function Start-WindowTask {
    $ui = $script:Ui
    if (-not (Test-WriteAccess $ui.Game)) {
        if (Test-Administrator) {
            $ui.Problem = (L 'Keine Schreibrechte in „{0}“.' 'No write access to "{0}".') -f $ui.Game
            Update-Readiness
            return
        }
        # Windows asks for administrator rights; the window opens again with them, with the same
        # choices, and goes straight to work (-Yes).
        $arguments = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-WindowStyle', 'Hidden', '-File', "`"$(Join-Path $PSScriptRoot 'Dorfgemeinschaft.Installer.ps1')`"",
            '-Gui', '-Yes', '-GamePath', "`"$($ui.Game)`"", '-DataDirectory', "`"$($DataDirectory.TrimEnd('\'))`"")
        if ($Uninstall) {
            $arguments += '-Uninstall'
            if ($ui.Checks.ContainsKey('Keep') -and -not $ui.Checks.Keep.IsChecked) { $arguments += '-RemoveData' }
            if ($NoLaunchOption) { $arguments += '-NoLaunchOption' }
        }
        else {
            if ($ui.Checks.ContainsKey('Shortcut') -and -not $ui.Checks.Shortcut.IsChecked) { $arguments += '-NoShortcuts' }
            if (-not ($ui.Checks.ContainsKey('Launch') -and $ui.Checks.Launch.IsChecked)) { $arguments += '-NoLaunchOption' }
        }
        if ($UnityEditorPath) { $arguments += @('-UnityEditorPath', "`"$UnityEditorPath`"") }
        try { Start-Process -FilePath (Join-Path $PSHOME 'powershell.exe') -ArgumentList $arguments -Verb RunAs | Out-Null }
        catch {
            $ui.Problem = L 'Ohne Administratorrechte lässt sich der Spielordner nicht ändern.' 'Without administrator rights the game folder cannot be changed.'
            Update-Readiness
            return
        }
        $ui.Closing = $true
        $ui.Window.Close()
        return
    }

    $arguments = @{ DataDirectory = $DataDirectory; GamePath = $ui.Game; Yes = $true }
    if ($UnityEditorPath) { $arguments.UnityEditorPath = $UnityEditorPath }
    if ($Uninstall) {
        $arguments.Uninstall = $true
        if ($ui.Checks.ContainsKey('Keep') -and -not $ui.Checks.Keep.IsChecked) { $arguments.RemoveData = $true }
        if ($NoLaunchOption) { $arguments.NoLaunchOption = $true }
    }
    else {
        if (-not ($ui.Checks.ContainsKey('Shortcut') -and $ui.Checks.Shortcut.IsChecked -and $ui.Checks.Shortcut.IsEnabled)) { $arguments.NoShortcuts = $true }
        if (-not ($ui.Checks.ContainsKey('Launch') -and $ui.Checks.Launch.IsChecked)) { $arguments.NoLaunchOption = $true }
    }
    $ui.Options = $arguments

    $ui.WorkTitle.Text = $(if ($Uninstall) { L 'Wird entfernt' 'Uninstalling' } else { L 'Wird installiert' 'Installing' }).ToUpperInvariant()
    $ui.WorkLead.Text = L 'Das dauert einen Moment. Bitte das Fenster offen lassen.' 'This takes a moment. Please keep the window open.'
    $ui.StepList.Children.Clear()
    $ui.Current = $null
    $ui.Cautions = New-Object System.Collections.Generic.List[string]
    $ui.Notes = New-Object System.Collections.Generic.List[string]
    $ui.Failure = $null
    $ui.Working = $true
    $ui.CloseButton.IsEnabled = $false
    Show-Page 'WorkPage'

    $log = Join-Path $DataDirectory 'installer.log'
    try { [System.IO.File]::AppendAllText($log, "`r`n=== $((Get-Date).ToString('yyyy-MM-dd HH:mm:ss', [Globalization.CultureInfo]::InvariantCulture)) window, $(if ($Uninstall) { 'uninstall' } else { 'install' }), $($ui.Game)`r`n", $script:Utf8) } catch { Write-Verbose 'No log.' }
    $ui.Log = $log
    $ui.Queue = New-Object 'System.Collections.Concurrent.ConcurrentQueue[object]'
    $runspace = [runspacefactory]::CreateRunspace()
    $runspace.Open()
    $shell = [powershell]::Create()
    $shell.Runspace = $runspace
    $null = $shell.AddScript({
            param($Installer, $Arguments, $Queue, $Log, $Action)
            . $Installer @Arguments
            $script:UiQueue = $Queue
            $script:UiLog = $Log
            Invoke-WindowTask $Action
        }.ToString())
    $null = $shell.AddArgument((Join-Path $PSScriptRoot 'Dorfgemeinschaft.Installer.ps1')).AddArgument($arguments).AddArgument($ui.Queue).AddArgument($log)
    $null = $shell.AddArgument($(if ($Uninstall) { 'uninstall' } else { 'install' }))
    $ui.Shell = $shell
    $ui.Handle = $shell.BeginInvoke()
}

# Takes the lines of the work as they come.
function Receive-WindowLines {
    $ui = $script:Ui
    $item = $null
    while ($ui.Queue.TryDequeue([ref] $item)) {
        switch ($item.Kind) {
            'step' {
                if ($ui.Current) { Set-RowState $ui.Current 'done' }
                $ui.Current = New-ListRow 'active' $item.Text
                [void] $ui.StepList.Children.Add($ui.Current.Row)
                $ui.StepScroll.ScrollToEnd()
                $ui.ProgressArea.Visibility = 'Hidden'
            }
            { $_ -eq 'done' -or $_ -eq 'note' -or $_ -eq 'caution' } {
                if ($item.Kind -eq 'caution') { $ui.Cautions.Add($item.Text) }
                if ($item.Kind -eq 'note') { $ui.Notes.Add($item.Text) }
                if ($ui.Current) {
                    $ui.Current.Detail.Text = $item.Text
                    $ui.Current.Detail.Visibility = 'Visible'
                }
            }
            'progress' {
                if ($item.Percent -lt 0) { $ui.ProgressArea.Visibility = 'Hidden' }
                else {
                    $ui.ProgressArea.Visibility = 'Visible'
                    $ui.ProgressText.Text = $item.Text
                    $ui.ProgressFill.Width = [math]::Max(20, $ui.ProgressArea.ActualWidth * $item.Percent / 100)
                }
            }
            'error' { $ui.Failure = $item.Text }
            'finished' { Complete-WindowTask ([int] $item.Text) }
        }
    }
}

function Complete-WindowTask([int] $Code) {
    $ui = $script:Ui
    $ui.Working = $false
    $ui.CloseButton.IsEnabled = $true
    if ($ui.Shell) {
        try {
            $ui.Shell.EndInvoke($ui.Handle)
            foreach ($problem in $ui.Shell.Streams.Error) { [System.IO.File]::AppendAllText($ui.Log, "[stream] $problem`r`n", $script:Utf8) }
        }
        catch { Write-Verbose 'Work ended with an error.' }
        $ui.Shell.Runspace.Dispose()
        $ui.Shell.Dispose()
        $ui.Shell = $null
    }
    if ($ui.Current) { Set-RowState $ui.Current $(if ($Code -eq 0) { 'done' } else { 'failed' }) }
    Show-EndPage $Code
}

function Show-EndPage([int] $Code) {
    $ui = $script:Ui
    $ui.EndList.Children.Clear()
    $ui.EndSecondButton.Visibility = 'Visible'
    if ($Code -ne 0) {
        $ui.EndTitle.Text = (L 'Hat nicht geklappt' 'That did not work').ToUpperInvariant()
        $ui.EndLead.Text = if ($ui.Failure) { $ui.Failure } else { L 'Die Installation wurde abgebrochen.' 'The installation was stopped.' }
        [void] $ui.EndList.Children.Add((New-ListRow 'point' (L 'Am Spiel wurde nur geändert, was vollständig geprüft war; es startet weiter wie vorher.' 'Only what was fully checked has been changed; the game starts as before.')).Row)
        [void] $ui.EndList.Children.Add((New-ListRow 'point' ((L 'Einzelheiten stehen im Protokoll: {0}' 'Details are in the log: {0}') -f $ui.Log)).Row)
        $ui.EndSecondButton.Content = L 'Protokoll öffnen' 'Open log'
        $ui.EndButton.Content = L 'Schließen' 'Close'
        $ui.EndAction = 'close'
        $ui.EndSecondAction = 'log'
    }
    elseif ($Uninstall) {
        $ui.EndTitle.Text = (L 'Entfernt' 'Uninstalled').ToUpperInvariant()
        $ui.EndLead.Text = L 'Dorfgemeinschaft ist entfernt. Dorfromantik startet wieder wie gewohnt.' 'Dorfgemeinschaft has been removed. Dorfromantik starts as it used to.'
        foreach ($note in $ui.Notes) { [void] $ui.EndList.Children.Add((New-ListRow 'point' $note).Row) }
        $ui.EndSecondButton.Visibility = 'Collapsed'
        $ui.EndButton.Content = L 'Schließen' 'Close'
        $ui.EndAction = 'close'
    }
    else {
        $launch = ($ui.Options -and -not $ui.Options.ContainsKey('NoLaunchOption')) -and -not ($ui.Cautions | Where-Object { $_ -like '*-dorf-multiplayer*' })
        $ui.EndTitle.Text = (L 'Fertig' 'Done').ToUpperInvariant()
        $ui.EndLead.Text = L 'Dorfgemeinschaft ist installiert. Viel Spaß beim gemeinsamen Bauen!' 'Dorfgemeinschaft is installed. Have fun building together!'
        $lines = @()
        $shortcut = $ui.Options -and -not $ui.Options.ContainsKey('NoShortcuts')
        $lines += if ($launch) { L 'Dorfromantik wie immer in Steam starten.' 'Start Dorfromantik in Steam as always.' }
            elseif ($shortcut) { L 'Dorfromantik über die Verknüpfung „Dorfromantik – Mehrspieler“ starten.' 'Start Dorfromantik with the "Dorfromantik - Multiplayer" shortcut.' }
            else { L 'In Steam die Startoption -dorf-multiplayer setzen (Eigenschaften › Startoptionen) und Dorfromantik starten.' 'Set the launch option -dorf-multiplayer in Steam (Properties › Launch options) and start Dorfromantik.' }
        $lines += L 'Im Hauptmenü am rechten Rand „Mehrspieler“ wählen, eine Gruppe anklicken und Freunde einladen.' 'In the main menu choose "Multiplayer" at the right edge, click a group and invite friends.'
        $lines += L 'Wer eingeladen wird, nimmt die Einladung einfach in Steam an.' 'Invited friends simply accept the invitation in Steam.'
        foreach ($line in $lines) { [void] $ui.EndList.Children.Add((New-ListRow 'point' $line).Row) }
        foreach ($caution in $ui.Cautions) { [void] $ui.EndList.Children.Add((New-ListRow 'notice' $caution).Row) }
        $ui.EndSecondButton.Content = L 'Schließen' 'Close'
        $ui.EndButton.Content = L 'Jetzt spielen' 'Play now'
        $ui.EndAction = 'play'
        $ui.EndSecondAction = 'close'
        $ui.EndButton.IsEnabled = [bool] ($ui.Summary -and $ui.Summary.Steam)
    }
    Show-Page 'EndPage'
}

function Invoke-EndAction([string] $Action) {
    $ui = $script:Ui
    switch ($Action) {
        'log' { if (Test-Path -LiteralPath $ui.Log) { Start-Process -FilePath 'notepad.exe' -ArgumentList "`"$($ui.Log)`"" } }
        'play' {
            Start-SteamAsUser $ui.Summary.Steam $script:ShortcutArguments "steam://rungameid/$($script:AppId)"
            $ui.Window.Close()
        }
        default { $ui.Window.Close() }
    }
}

# Sharp text on screens with scaling: Windows PowerShell does not say it can draw at any DPI.
function Enable-DpiAwareness {
    try {
        Add-Type -Namespace Dorfgemeinschaft -Name Dpi -MemberDefinition '[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool SetProcessDPIAware();' -ErrorAction Stop
        [void] [Dorfgemeinschaft.Dpi]::SetProcessDPIAware()
    }
    catch { Write-Verbose 'DPI awareness not set.' }
}

function New-InstallerWindow {
    Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase
    $window = [Windows.Markup.XamlReader]::Parse($script:WindowXaml)
    $ui = @{ Window = $window; Checks = @{}; Problem = $null; Summary = $null; Working = $false; Closing = $false; Preview = $false; Shell = $null
        Handle = $null; Queue = $null; Current = $null; Game = $null; Options = $null; Cautions = $null; Notes = $null; Failure = $null; Log = $null
        EndAction = 'close'; EndSecondAction = 'close'; Code = 2; Ticks = 0; PreviewGameRunning = $false; PreviewSteamRunning = $false; PackageVersion = '' }
    foreach ($name in 'Root', 'Tagline', 'Footer', 'CloseButton', 'SetupPage', 'SetupTitle', 'SetupLead', 'FolderHeading', 'FolderText', 'FolderButton',
        'PlanHeading', 'PlanList', 'NoticeBox', 'NoticeText', 'CancelButton', 'StartButton', 'WorkPage', 'WorkTitle', 'WorkLead', 'StepScroll',
        'StepList', 'ProgressArea', 'ProgressText', 'ProgressFill', 'EndPage', 'EndTitle', 'EndLead', 'EndList', 'EndSecondButton', 'EndButton') {
        $ui[$name] = $window.FindName($name)
    }
    $script:Ui = $ui
    $window.Title = L 'Dorfgemeinschaft – Installation' 'Dorfgemeinschaft - Setup'
    $ui.FolderHeading.Content = L 'Spielordner' 'Game folder'
    $ui.CancelButton.Content = L 'Abbrechen' 'Cancel'
    return $ui
}

# The window for -Gui; returns the exit code (0 installed or removed, 1 failed, 2 closed before).
function Show-InstallerWindow {
    Enable-DpiAwareness
    $ui = New-InstallerWindow
    if ($UiPreview) { return (Save-WindowPreview $UiPreview) }

    $ui.Game = if ($GamePath -and (Test-GameFolder $GamePath)) { [System.IO.Path]::GetFullPath($GamePath) } else { Find-Game }
    $ui.Code = 2
    try {
        if (-not $Uninstall) { Assert-Package (Get-PackageRoot) }
    }
    catch { $ui.Problem = $_.Exception.Message }
    try { $ui.PackageVersion = Get-PackageVersion (Get-PackageRoot) } catch { Write-Verbose 'No package version.' }
    $game = Join-Path ([string] $ui.Game) $script:GameExe
    if ($ui.Game -and (Test-Path -LiteralPath $game)) {
        try {
            Add-Type -AssemblyName System.Drawing
            $icon = [System.Drawing.Icon]::ExtractAssociatedIcon($game)
            $ui.Window.Icon = [System.Windows.Interop.Imaging]::CreateBitmapSourceFromHIcon($icon.Handle, [System.Windows.Int32Rect]::Empty,
                [System.Windows.Media.Imaging.BitmapSizeOptions]::FromEmptyOptions())
        }
        catch { Write-Verbose 'No icon.' }
    }
    Update-SetupPage

    $ui.Root.Add_MouseLeftButtonDown({ try { $script:Ui.Window.DragMove() } catch { Write-Verbose 'No drag.' } })
    $ui.CloseButton.Add_Click({ $script:Ui.Window.Close() })
    $ui.CancelButton.Add_Click({ $script:Ui.Window.Close() })
    $ui.FolderButton.Add_Click({ Select-GameFolder })
    $ui.StartButton.Add_Click({ Start-WindowTask })
    $ui.EndButton.Add_Click({ Invoke-EndAction $script:Ui.EndAction })
    $ui.EndSecondButton.Add_Click({ Invoke-EndAction $script:Ui.EndSecondAction })
    $ui.Window.Add_Closing({
            param($sender, $eventArgs)
            # Halfway through, the folder would be left half done: the window waits for the work.
            if ($script:Ui.Working) { $eventArgs.Cancel = $true }
        })

    $timer = New-Object System.Windows.Threading.DispatcherTimer
    $timer.Interval = [TimeSpan]::FromMilliseconds(80)
    $ui.Ticks = 0
    $timer.Add_Tick({
            $ui = $script:Ui
            $ui.Ticks++
            if ($ui.Queue) { Receive-WindowLines }
            if ($ui.Working -and $ui.Handle -and $ui.Handle.IsCompleted -and $ui.Queue.IsEmpty) {
                # The work ended without its last line (it could not even start): its errors are the failure.
                $ui.Failure = (@($ui.Shell.Streams.Error) | Select-Object -First 1 | ForEach-Object { $_.ToString() })
                if (-not $ui.Failure) { $ui.Failure = L 'Die Installation wurde unerwartet beendet.' 'The installation ended unexpectedly.' }
                Complete-WindowTask 1
            }
            if ($ui.Working -and $ui.Current) {
                # The step at work breathes, like the game's hints.
                $ui.Current.Mark.Opacity = 0.55 + 0.45 * [math]::Abs([math]::Sin($ui.Ticks / 6.0))
            }
            if (-not $ui.Working -and $ui.SetupPage.Visibility -eq 'Visible' -and $ui.Ticks % 20 -eq 0) { Update-Readiness }
        })
    $timer.Start()
    if ($Yes) {
        # Opened again with administrator rights (or asked to): straight to work, if nothing is in the way.
        $ui.Window.Add_ContentRendered({ if ($script:Ui.StartButton.IsEnabled -and -not $script:Ui.Working) { Start-WindowTask } })
    }
    [void] $ui.Window.ShowDialog()
    $timer.Stop()
    if ($ui.EndPage.Visibility -eq 'Visible') { $ui.Code = if ($ui.Failure) { 1 } else { 0 } }
    return $ui.Code
}

# Development: every page with made-up content, saved as pictures (-UiPreview <folder>).
function Save-WindowPreview([string] $Folder) {
    $ui = $script:Ui
    New-Item -ItemType Directory -Path $Folder -Force | Out-Null
    $ui.Preview = $true
    $ui.PackageVersion = '0.1.0'
    $ui.Game = 'C:\Program Files (x86)\Steam\steamapps\common\Dorfromantik'
    $summary = [pscustomobject]@{ Version = '0.1.0'; Installed = $null; Plugin = $false; BepInEx = 'none'; Corlibs = 'download'; Steam = 'C:\Program Files (x86)\Steam'
        LaunchSet = $false; BepInExStays = $false }
    $shots = New-Object System.Collections.Generic.List[string]
    $save = {
        param([string] $Name)
        $ui.Root.Measure((New-Object System.Windows.Size 1040, 740))
        $ui.Root.Arrange((New-Object System.Windows.Rect 0, 0, 1040, 740))
        $ui.Root.UpdateLayout()
        $bitmap = New-Object System.Windows.Media.Imaging.RenderTargetBitmap 1560, 1110, 144, 144, ([System.Windows.Media.PixelFormats]::Pbgra32)
        $bitmap.Render($ui.Root)
        $encoder = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
        $encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
        $path = Join-Path $Folder "$Name.png"
        $stream = [System.IO.File]::Create($path)
        try { $encoder.Save($stream) } finally { $stream.Dispose() }
        $shots.Add($path)
    }

    $ui.Summary = $summary; $ui.PreviewSteamRunning = $true; Update-SetupPage; & $save '01-installieren'
    $ui.PreviewGameRunning = $true; Update-Readiness; & $save '02-spiel-laeuft'
    $ui.PreviewGameRunning = $false
    $ui.Summary = [pscustomobject]@{ Version = '0.1.1'; Installed = '0.1.0'; Plugin = $true; BepInEx = 'ok'; Corlibs = 'installed'; Steam = 'C:\Program Files (x86)\Steam'
        LaunchSet = $true; BepInExStays = $false }
    Update-SetupPage; & $save '03-aktualisieren'
    $ui.Summary = [pscustomobject]@{ Version = '0.1.0'; Installed = '0.1.0'; Plugin = $true; BepInEx = 'ok'; Corlibs = 'installed'; Steam = 'C:\Program Files (x86)\Steam'
        LaunchSet = $true; BepInExStays = $false }
    Update-SetupPage; & $save '03b-schon-installiert'
    $ui.Summary = $null; $ui.Game = $null; Update-SetupPage; & $save '04-spiel-nicht-gefunden'

    $ui.Game = 'C:\Program Files (x86)\Steam\steamapps\common\Dorfromantik'
    $ui.WorkTitle.Text = (L 'Wird installiert' 'Installing').ToUpperInvariant()
    $ui.WorkLead.Text = L 'Das dauert einen Moment. Bitte das Fenster offen lassen.' 'This takes a moment. Please keep the window open.'
    $first = New-ListRow 'done' (L 'BepInEx laden' 'Downloading BepInEx') (L 'Heruntergeladen und geprüft.' 'Downloaded and verified.')
    $second = New-ListRow 'active' (L 'Kernbibliotheken bereitstellen' 'Providing core libraries')
    [void] $ui.StepList.Children.Add($first.Row); [void] $ui.StepList.Children.Add($second.Row)
    $ui.ProgressArea.Visibility = 'Visible'
    $ui.ProgressText.Text = (L '{0} MB von etwa {1} MB' '{0} MB of about {1} MB') -f 296, 690
    Show-Page 'WorkPage'
    $ui.Root.Measure((New-Object System.Windows.Size 1040, 740)); $ui.Root.Arrange((New-Object System.Windows.Rect 0, 0, 1040, 740)); $ui.Root.UpdateLayout()
    $ui.ProgressFill.Width = $ui.ProgressArea.ActualWidth * 0.43
    & $save '05-arbeitet'

    $ui.Summary = $summary
    $ui.Options = @{ GamePath = $ui.Game }
    $ui.Cautions = New-Object System.Collections.Generic.List[string]
    $ui.Notes = New-Object System.Collections.Generic.List[string]
    $ui.Failure = $null
    $ui.Log = Join-Path $DataDirectory 'installer.log'
    Show-EndPage 0; & $save '06-fertig'
    $ui.Failure = L 'Verbindung zu download.unity3d.com fehlgeschlagen: Der Remotename konnte nicht aufgelöst werden.' 'Connection to download.unity3d.com failed: The remote name could not be resolved.'
    Show-EndPage 1; & $save '07-fehler'

    Set-Variable -Name Uninstall -Value ([switch] $true) -Scope Script
    $ui.Summary = [pscustomobject]@{ Version = '0.1.0'; Installed = '0.1.0'; Plugin = $true; BepInEx = 'ok'; Corlibs = 'installed'; Steam = 'C:\Program Files (x86)\Steam'
        LaunchSet = $true; BepInExStays = $false }
    Show-Page 'SetupPage'; Update-SetupPage; & $save '08-entfernen'
    $ui.Notes.Add((L '2 Gruppe(n) gesichert in {0}; eine neue Installation stellt sie wieder her.' '2 group(s) saved in {0}; a new installation restores them.') -f 'C:\Users\…\AppData\Local\Dorfgemeinschaft\saved-groups')
    Show-EndPage 0; & $save '09-entfernt'
    Write-Host "Window preview: $($shots.Count) pictures in $Folder"
    return 0
}
