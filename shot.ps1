# EdgePeek 屏幕捕获（DPI-aware）：.\shot.ps1 -Out <png> [-Strip 260]
param(
  [Parameter(Mandatory=$true)][string]$Out,
  [int]$Strip = 260
)
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition 'using System;using System.Runtime.InteropServices;public class DPI{[DllImport("user32.dll")]public static extern bool SetProcessDPIAware();}'
[void][DPI]::SetProcessDPIAware()
Add-Type -TypeDefinition 'using System;using System.Text;using System.Runtime.InteropServices;public class W4{
 public delegate bool CB(IntPtr h,IntPtr l);
 [DllImport("user32.dll")]public static extern bool EnumWindows(CB c,IntPtr l);
 [DllImport("user32.dll")]public static extern uint GetWindowThreadProcessId(IntPtr h,out uint p);
 [DllImport("user32.dll")]public static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll")]public static extern int GetWindowText(IntPtr h,StringBuilder s,int n);
 [DllImport("user32.dll")]public static extern bool GetWindowRect(IntPtr h,out RECT r);
 public struct RECT{public int L,T,R,B;}
 public static IntPtr found; public static RECT rc; public static uint target;
 public static bool Walk(IntPtr h,IntPtr l){
   uint p; GetWindowThreadProcessId(h,out p);
   if(p==target){
     StringBuilder sb=new StringBuilder(64); GetWindowText(h,sb,64);
     if(sb.ToString()=="EdgePeek"){ found=h; RECT r; GetWindowRect(h,out r); rc=r; }
   }
   return true; }}'
$pidTarget = (Get-Process EdgePeek -ErrorAction SilentlyContinue | Select-Object -First 1).Id
$found = [IntPtr]::Zero
$rect = New-Object W4+RECT
if ($pidTarget) {
  [W4]::target = [uint32]$pidTarget
  $cb = [W4+CB]{ param($h,$l) [void][W4]::Walk($h,$l); return $true }
  [void][W4]::EnumWindows($cb, [IntPtr]::Zero)
  $found = [W4]::found
  $rect = [W4]::rc
}
$bounds = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$bmp = New-Object System.Drawing.Bitmap($Strip, $bounds.Height)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($bounds.Right - $Strip, 0, 0, 0, (New-Object System.Drawing.Size($Strip, $bounds.Height)))
$g.Dispose()
$bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
Write-Output "screen=$($bounds.Width)x$($bounds.Height) panelRect=($($rect.L),$($rect.T))-($($rect.R),$($rect.B)) out=$Out"
