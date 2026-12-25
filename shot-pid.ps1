# 按 pid 截取 EdgePeek 面板区域: .\shot-pid.ps1 -Pid <pid> -Out <png>
param(
  [Parameter(Mandatory=$true)][int]$TargetPid,
  [Parameter(Mandatory=$true)][string]$Out
)
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition 'using System;using System.Runtime.InteropServices;public class DPI2{[DllImport("user32.dll")]public static extern bool SetProcessDPIAware();}'
[void][DPI2]::SetProcessDPIAware()
Add-Type -TypeDefinition 'using System;using System.Text;using System.Runtime.InteropServices;public class W5{
 public delegate bool CB(IntPtr h,IntPtr l);
 [DllImport("user32.dll")]public static extern bool EnumWindows(CB c,IntPtr l);
 [DllImport("user32.dll")]public static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll")]public static extern int GetWindowText(IntPtr h,StringBuilder s,int n);
 [DllImport("user32.dll")]public static extern uint GetWindowThreadProcessId(IntPtr h,out uint p);
 [DllImport("user32.dll")]public static extern bool GetWindowRect(IntPtr h,out RECT r);
 public struct RECT{public int L,T,R,B;}
 public static IntPtr found; public static RECT rc; public static uint target;
 public static bool Walk(IntPtr h,IntPtr l){
   uint p; GetWindowThreadProcessId(h,out p);
   if(p==target && IsWindowVisible(h)){
     StringBuilder sb=new StringBuilder(64); GetWindowText(h,sb,64);
     if(sb.ToString()=="EdgePeek"){ found=h; RECT r; GetWindowRect(h,out r); rc=r; }
   }
   return true; }}'
[W5]::target = [uint32]$TargetPid
$cb = [W5+CB]{ param($h,$l) [void][W5]::Walk($h,$l); return $true }
[void][W5]::EnumWindows($cb, [IntPtr]::Zero)
$rect = [W5]::rc
$margin = 20
$x = [Math]::Max(0, $rect.L - $margin); $y = [Math]::Max(0, $rect.T - $margin)
$w = ($rect.R - $rect.L) + $margin * 2; $h = ($rect.B - $rect.T) + $margin * 2
$bmp = New-Object System.Drawing.Bitmap($w, $h)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($x, $y, 0, 0, (New-Object System.Drawing.Size($w, $h)))
$g.Dispose()
$bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
Write-Output "panel=($($rect.L),$($rect.T))-($($rect.R),$($rect.B)) out=$Out"
