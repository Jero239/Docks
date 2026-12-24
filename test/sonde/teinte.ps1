param($Liste)
Add-Type -AssemblyName System.Drawing
Add-Type 'using System; using System.Runtime.InteropServices; public static class Di {
[StructLayout(LayoutKind.Sequential)] public struct SZ { public int X, Y; } [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] public interface F { [PreserveSig] int GetImage(SZ s, int f, out IntPtr h); }
[DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string p, IntPtr c, ref Guid g, [MarshalAs(UnmanagedType.Interface)] out F o); [DllImport("gdi32")] public static extern bool DeleteObject(IntPtr h);
public static IntPtr Image(string p, int n, int flags) { var g = typeof(F).GUID; F o; if (SHCreateItemFromParsingName(p, IntPtr.Zero, ref g, out o) != 0) return IntPtr.Zero; IntPtr h; return o.GetImage(new SZ { X = n, Y = n }, flags, out h) == 0 ? h : IntPtr.Zero; } }'
function T($f, $n, $mode) { $h = [Di]::Image($f, $n, $mode); if ($h -eq [IntPtr]::Zero) { return '?' }; $b = [Drawing.Image]::FromHbitmap($h); $c = $b.GetPixel([int]($b.Width / 4), [int]($b.Height * .7)); $b.Dispose(); if ($c.R -eq 0 -and $c.G -eq 80 -and $c.B -eq 255) { 'NOUS' } else { "$($c.R),$($c.G),$($c.B)" } }
foreach ($l in Get-Content $Liste) { $n, $d = $l -split '\|'; "    $n : 32 $(T $d 32 4) ; 96 $(T $d 96 0) ; 256 $(T $d 256 4)" }
