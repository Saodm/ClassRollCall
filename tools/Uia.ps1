# 通过 UI Automation 操作应用窗口里的控件（不依赖前台焦点，适合自动化验证）。
# 用法:
#   powershell -File tools\Uia.ps1 list  <windowTitleRegex>
#   powershell -File tools\Uia.ps1 invoke <windowTitleRegex> <controlName> [controlType]
#   powershell -File tools\Uia.ps1 setvalue <windowTitleRegex> <controlName> <value>
#   powershell -File tools\Uia.ps1 focus <windowTitleRegex>
param(
    [string]$Action,
    [string]$TitleRegex,
    [string]$Name = "",
    [string]$Value = ""
)

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes

function Get-AppWindow([string]$regex) {
    $root = [System.Windows.Automation.AutomationElement]::RootElement
    $all = $root.FindAll([System.Windows.Automation.TreeScope]::Children,
        [System.Windows.Automation.Condition]::TrueCondition)
    foreach ($w in $all) {
        if ($w.Current.Name -match $regex) { return $w }
    }

    return $null
}

$win = Get-AppWindow $TitleRegex
if ($win -eq $null) {
    Write-Host "WINDOW-NOT-FOUND: $TitleRegex"
    exit 1
}

switch ($Action) {
    'focus' {
        $win.SetFocus()
        try { [void]$win.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).SetWindowVisualState('Normal') } catch {}
        Write-Host "FOCUSED: $($win.Current.Name)"
    }
    'list' {
        $all = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants,
            [System.Windows.Automation.Condition]::TrueCondition)
        foreach ($e in $all) {
            $c = $e.Current
            if ([string]::IsNullOrWhiteSpace($c.Name)) { continue }
            Write-Host ("{0} | {1} | {2}" -f $c.ControlType.ProgrammaticName, $c.AutomationId, $c.Name)
        }
    }
    'invoke' {
        $cond = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::NameProperty, $Name)
        $target = $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
        if ($target -eq $null) { Write-Host "CONTROL-NOT-FOUND: $Name"; exit 1 }
        $target.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        Write-Host "INVOKED: $Name"
    }
    'setvalue' {
        $cond = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::NameProperty, $Name)
        $target = $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
        if ($target -eq $null) { Write-Host "CONTROL-NOT-FOUND: $Name"; exit 1 }
        $target.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($Value)
        Write-Host "SETVALUE: $Name = $Value"
    }
    default { Write-Host "unknown action" }
}
