# Drives and measures Cumba's windows through UI Automation, in the signed-in user's session.
# Run by tools/vm/uia.sh; writes what it finds to C:\cumba\uia.txt.
#   windows                 top-level windows of Cumba
#   dump [window]           every element: type, name, automation id, rectangle (physical pixels)
#   scroll <percent>        scrolls the Settings page
#   invoke <id or name>     presses a button, picks a card or page, flips a toggle (notch:<name> in the notch)
#   (combo boxes: open and pick with a mouse click; a UIA search inside an open combo box
#   keeps WinUI's UI thread busy until the app quits)
#   value <id or name> <text>    types into a text box
#   range <id or name> <number>  moves a slider
#   focus <id or name>      gives an element keyboard focus
#   hwnds                   Cumba's top-level windows: styles, rectangle, place in the z-order
#   hit <x> <y> ...         the top-level window each screen point (physical pixels) hits
#   rclick <x,y>            a right click at a screen point
#   click <x,y>             moves the pointer there like a hand and left-clicks
#   wheel <x,y> <notches>   turns the mouse wheel down there, one notch at a time
#   key <name>              presses a key: escape, enter, down, up
#   cycles <n>              moves the pointer onto the notch and away n times
param([string] $Command = 'windows', [string] $Target = '', [string] $Value = '')
$ErrorActionPreference = 'Stop'
$out = 'C:\cumba\uia.txt'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$AE = [System.Windows.Automation.AutomationElement]
$Scope = [System.Windows.Automation.TreeScope]
$P = [System.Windows.Automation.AutomationElementIdentifiers]
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class Win {
  public delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
  [DllImport("user32.dll")] public static extern IntPtr GetWindowLongPtrW(IntPtr hwnd, int index);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT point);
  [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassNameW(IntPtr hwnd, StringBuilder name, int max);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowTextW(IntPtr hwnd, StringBuilder text, int max);
  [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
  public static void RightClick(int x, int y) {
    SetCursorPos(x, y); System.Threading.Thread.Sleep(80);
    mouse_event(0x0008, 0, 0, 0, UIntPtr.Zero); System.Threading.Thread.Sleep(40); mouse_event(0x0010, 0, 0, 0, UIntPtr.Zero);
  }
  // Wheel notches at a point: negative turns it down (toward the user), as a mouse does.
  public static void Wheel(int x, int y, int notches) {
    Glide(x, y); System.Threading.Thread.Sleep(80);
    for (int i = 0; i < Math.Abs(notches); i++) {
      mouse_event(0x0800, 0, 0, (uint)(Math.Sign(notches) * 120), UIntPtr.Zero); System.Threading.Thread.Sleep(60);
    }
  }
  public static void LeftClick(int x, int y) {
    Glide(x, y); System.Threading.Thread.Sleep(80);
    mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero); System.Threading.Thread.Sleep(40); mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
  }
  [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
  // A real mouse move (SetCursorPos alone doesn't reach WinUI's pointer events).
  public static void Move(int x, int y) {
    int w = GetSystemMetrics(0), h = GetSystemMetrics(1);
    mouse_event(0x0001 | 0x8000, (x * 65535 + w / 2) / (w - 1), (y * 65535 + h / 2) / (h - 1), 0, UIntPtr.Zero);
  }
  [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT point);
  // A hand's move: twelve steps over about 120 ms.
  public static void Glide(int x, int y) {
    POINT from; GetCursorPos(out from);
    for (int i = 1; i <= 12; i++) {
      Move(from.X + (x - from.X) * i / 12, from.Y + (y - from.Y) * i / 12);
      System.Threading.Thread.Sleep(10);
    }
  }
  public static void Key(byte vk) { keybd_event(vk, 0, 0, UIntPtr.Zero); System.Threading.Thread.Sleep(30); keybd_event(vk, 0, 2, UIntPtr.Zero); }
  public static string Name(IntPtr h) {
    var c = new StringBuilder(256); GetClassNameW(h, c, 256);
    var t = new StringBuilder(256); GetWindowTextW(h, t, 256);
    uint pid; GetWindowThreadProcessId(h, out pid);
    return string.Format("0x{0:X} {1} \"{2}\" pid={3}", h.ToInt64(), c, t, pid);
  }
  public static List<string> Windows(uint pid) {
    var lines = new List<string>(); int z = 0;
    EnumWindows((h, l) => {
      z++; uint owner; GetWindowThreadProcessId(h, out owner);
      if (owner != pid) return true;
      long ex = GetWindowLongPtrW(h, -20).ToInt64(); long st = GetWindowLongPtrW(h, -16).ToInt64();
      RECT r; GetWindowRect(h, out r);
      var flags = new List<string>();
      if ((ex & 0x8) != 0) flags.Add("TOPMOST"); if ((ex & 0x80) != 0) flags.Add("TOOLWINDOW");
      if ((ex & 0x8000000) != 0) flags.Add("NOACTIVATE"); if ((ex & 0x80000) != 0) flags.Add("LAYERED");
      if ((ex & 0x20) != 0) flags.Add("TRANSPARENT"); if ((ex & 0x40000) != 0) flags.Add("APPWINDOW");
      if ((st & 0x80000000L) != 0) flags.Add("POPUP"); if ((st & 0xC00000) == 0xC00000) flags.Add("CAPTION");
      lines.Add(string.Format("z={0} {1} visible={2} rect={3},{4},{5},{6} {7}", z, Name(h), IsWindowVisible(h), r.Left, r.Top, r.Right, r.Bottom, string.Join("|", flags)));
      return true; }, IntPtr.Zero);
    lines.Add("foreground " + Name(GetForegroundWindow()));
    return lines;
  }
  public static string Hit(int x, int y) {
    var p = new POINT { X = x, Y = y };
    return string.Format("({0},{1}) -> {2}", x, y, Name(GetAncestor(WindowFromPoint(p), 2)));
  }
}
'@
# Physical pixels everywhere, whatever the scale.
[Win]::SetProcessDpiAwarenessContext([IntPtr]-4) | Out-Null

function Line($element) {
  $c = $element.Current
  $r = $c.BoundingRectangle
  '{0}|{1}|{2}|{3:F1},{4:F1},{5:F1},{6:F1}|{7}' -f $c.ControlType.ProgrammaticName.Replace('ControlType.', ''), $c.Name, $c.AutomationId, $r.X, $r.Y, $r.Width, $r.Height, $c.IsOffscreen
}

function Windows {
  $proc = Get-Process Cumba -ErrorAction SilentlyContinue | Select-Object -First 1
  if (-not $proc) { throw 'Cumba is not running.' }
  $cond = New-Object System.Windows.Automation.PropertyCondition($AE::ProcessIdProperty, $proc.Id)
  $AE::RootElement.FindAll($Scope::Children, $cond)
}

# The Settings window: the notch and its shadow are panes, Settings is a window.
function Settings {
  foreach ($w in Windows) {
    if ($w.Current.ControlType -eq [System.Windows.Automation.ControlType]::Window) { return $w }
  }
  throw 'The Settings window is not open.'
}

# By automation id, else by name; with a pattern, the first match that has it (a card's
# label and its slider share the name).
function Find($root, [string] $key, $pattern = $null) {
  foreach ($property in @($AE::AutomationIdProperty, $AE::NameProperty)) {
    $cond = New-Object System.Windows.Automation.PropertyCondition($property, $key)
    foreach ($found in $root.FindAll($Scope::Descendants, $cond)) {
      if (-not $pattern) { return $found }
      $p = $null
      if ($found.TryGetCurrentPattern($pattern, [ref] $p)) { return $found }
    }
  }
  throw "Not found: $key"
}

function Pattern($element, $pattern) {
  $p = $null
  if ($element.TryGetCurrentPattern($pattern, [ref] $p)) { return $p }
  $null
}

try {
$result = switch ($Command) {
  'windows' { foreach ($w in Windows) { Line $w } }
  'dump' {
    $root = if ($Target) { (Windows)[[int] $Target] } else { Settings }
    foreach ($e in $root.FindAll($Scope::Descendants, [System.Windows.Automation.Condition]::TrueCondition)) { Line $e }
  }
  'scroll' {
    $cond = New-Object System.Windows.Automation.PropertyCondition($AE::IsScrollPatternAvailableProperty, $true)
    $best = $null
    foreach ($e in (Settings).FindAll($Scope::Descendants, $cond)) {
      $s = Pattern $e ([System.Windows.Automation.ScrollPattern]::Pattern)
      if ($s -and $s.Current.VerticallyScrollable -and $e.Current.BoundingRectangle.Width -gt 400) { $best = $s }
    }
    if (-not $best) { throw 'No scrolling page.' }
    $best.SetScrollPercent([System.Windows.Automation.ScrollPattern]::NoScroll, [double] $Target)
    'scrolled {0:F1}% view {1:F1}%' -f $best.Current.VerticalScrollPercent, $best.Current.VerticalViewSize
  }
  'invoke' {
    # "notch:<name>" looks in the notch instead of Settings.
    # The first element with this name or id that can be pressed: a card's text shares its switch's name.
    $root = if ($Target.StartsWith('notch:')) { (Windows)[0] } else { Settings }
    $key = if ($Target.StartsWith('notch:')) { $Target.Substring(6) } else { $Target }
    $e = $null
    foreach ($kind in @([System.Windows.Automation.InvokePattern]::Pattern, [System.Windows.Automation.SelectionItemPattern]::Pattern, [System.Windows.Automation.TogglePattern]::Pattern)) {
      try { $e = Find $root $key $kind; break } catch { }
    }
    if (-not $e) { $e = Find $root $key }
    if ($p = Pattern $e ([System.Windows.Automation.InvokePattern]::Pattern)) { $p.Invoke() }
    elseif ($p = Pattern $e ([System.Windows.Automation.SelectionItemPattern]::Pattern)) { $p.Select() }
    elseif ($p = Pattern $e ([System.Windows.Automation.TogglePattern]::Pattern)) { $p.Toggle() }
    else { throw "Nothing to press on $Target" }
    "pressed $Target"
  }
  'value' {
    $e = Find (Settings) $Target ([System.Windows.Automation.ValuePattern]::Pattern)
    (Pattern $e ([System.Windows.Automation.ValuePattern]::Pattern)).SetValue($Value)
    "typed into $Target"
  }
  'range' {
    $e = Find (Settings) $Target ([System.Windows.Automation.RangeValuePattern]::Pattern)
    (Pattern $e ([System.Windows.Automation.RangeValuePattern]::Pattern)).SetValue([double] $Value)
    "moved $Target to $Value"
  }
  'focus' {
    (Find (Settings) $Target).SetFocus()
    "focused $Target"
  }
  'hwnds' { [Win]::Windows((Get-Process Cumba | Select-Object -First 1).Id) }
  'hit' {
    $points = ("$Target $Value" -split ' ' | Where-Object { $_ })
    foreach ($pair in $points) { $xy = $pair -split ','; [Win]::Hit([int] $xy[0], [int] $xy[1]) }
  }
  'rclick' { $xy = $Target -split ','; [Win]::RightClick([int] $xy[0], [int] $xy[1]); "right click $Target" }
  'click' { $xy = $Target -split ','; [Win]::LeftClick([int] $xy[0], [int] $xy[1]); "click $Target" }
  'wheel' { $xy = $Target -split ','; [Win]::Wheel([int] $xy[0], [int] $xy[1], -[int] $Value); "wheel $Target down $Value" }
  'type' {
    # Typed into whatever window has the keyboard, as a person would.
    Add-Type -AssemblyName System.Windows.Forms
    [System.Windows.Forms.SendKeys]::SendWait($Target)
    "typed $Target"
  }
  'fg' { [Win]::Name([Win]::GetForegroundWindow()) }
  'clip' { Get-Clipboard -Raw }
  'move' { $xy = $Target -split ','; [Win]::Move([int] $xy[0], [int] $xy[1]); "moved to $Target" }
  'drag' {
    # A held left button from Target through Value's "x,y,ms" stops (ms: rest there), let go at the last.
    $xy = $Target -split ','; [Win]::Glide([int] $xy[0], [int] $xy[1]); Start-Sleep -Milliseconds 200
    [Win]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 200
    foreach ($stop in ($Value -split ';')) {
      $p = $stop -split ','; [Win]::Glide([int] $p[0], [int] $p[1]); Start-Sleep -Milliseconds ([int] $p[2])
    }
    [Win]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero); "dragged from $Target through $Value"
  }
  'key' {
    $vk = @{ escape = 0x1B; enter = 0x0D; down = 0x28; up = 0x26; backspace = 0x08 }[$Target]
    [Win]::Key([byte] $vk); "key $Target"
  }
  'media' {
    # A volume key, as an extended key like a keyboard's: volumeup, volumedown or mute.
    $vk = @{ volumeup = 0xAF; volumedown = 0xAE; mute = 0xAD }[$Target]
    [Win]::keybd_event([byte] $vk, 0, 1, [UIntPtr]::Zero); Start-Sleep -Milliseconds 30
    [Win]::keybd_event([byte] $vk, 0, 3, [UIntPtr]::Zero); "media $Target"
  }
  'jumps' {
    # The pointer lands on the closed notch in one move and leaves in one move.
    for ($i = 0; $i -lt [int] $Target; $i++) {
      [Win]::Move(800, 900); Start-Sleep -Milliseconds 700
      [Win]::Move(800, 8); Start-Sleep -Milliseconds 1000
    }
    [Win]::Move(800, 900)
    "jumps $Target"
  }
  'warps' {
    # Like jumps, but the cursor is placed (SetCursorPos), as remote and accessibility tools do.
    for ($i = 0; $i -lt [int] $Target; $i++) {
      [void][Win]::SetCursorPos(800, 900); Start-Sleep -Milliseconds 700
      [void][Win]::SetCursorPos(800, 8); Start-Sleep -Milliseconds 1000
    }
    [void][Win]::SetCursorPos(800, 900)
    "warps $Target"
  }
  'cycles' {
    for ($i = 0; $i -lt [int] $Target; $i++) {
      [Win]::Glide(800, 6); Start-Sleep -Milliseconds 900
      [Win]::Glide(800, 900); Start-Sleep -Milliseconds 1100
    }
    "cycles $Target"
  }
  default { throw "Unknown command $Command" }
}
$result | Set-Content -Encoding UTF8 $out
} catch {
  "error: $($_.Exception.Message) at line $($_.InvocationInfo.ScriptLineNumber)" | Set-Content -Encoding UTF8 $out
}
