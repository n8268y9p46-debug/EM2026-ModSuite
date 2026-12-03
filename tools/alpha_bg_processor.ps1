<#
.SYNOPSIS
  EM2026 离线图片批处理工具：自动将纯白/纯黑/纯色背景替换为透明空通道（边界洪泛算法，不误伤图标内部白/黑色），
  自动裁切多余透明边，并等比居中输出为 512x512 透明底 PNG。
#>
param(
    [Parameter(Mandatory = $true)][string]$InputDir,
    [Parameter(Mandatory = $true)][string]$OutputDir,
    [int]$Size = 512,
    [int]$Tolerance = 28,
    [int]$Feather = 18,
    [double]$PaddingRatio = 0.08
)

Add-Type -AssemblyName System.Drawing

$csharpCode = @"
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class AlphaBgProcessor
{
    private static int Dist(byte b0, byte g0, byte r0, byte b1, byte g1, byte r1)
    {
        int db = Math.Abs(b0 - b1);
        int dg = Math.Abs(g0 - g1);
        int dr = Math.Abs(r0 - r1);
        return Math.Max(db, Math.Max(dg, dr));
    }

    public static string ProcessFile(string srcPath, string dstPath, int outSize, int tol, int feather, double padRatio)
    {
        using (Bitmap raw = new Bitmap(srcPath))
        using (Bitmap bmp = new Bitmap(raw.Width, raw.Height, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(bmp)) { g.DrawImage(raw, 0, 0, raw.Width, raw.Height); }

            int w = bmp.Width, h = bmp.Height;
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            byte[] buf = new byte[Math.Abs(data.Stride) * h];
            Marshal.Copy(data.Scan0, buf, 0, buf.Length);
            int stride = data.Stride;

            int[] cx = new int[] { 0, w - 1, 0, w - 1 };
            int[] cy = new int[] { 0, 0, h - 1, h - 1 };
            int minA = 255;
            for (int i = 0; i < 4; i++)
            {
                int o = cy[i] * stride + cx[i] * 4;
                if (buf[o + 3] < minA) minA = buf[o + 3];
            }

            bool keyed = false;
            if (minA >= 245)
            {
                int o0 = cy[0] * stride + cx[0] * 4;
                byte bgB = buf[o0], bgG = buf[o0 + 1], bgR = buf[o0 + 2];
                int match = 0;
                for (int i = 0; i < 4; i++)
                {
                    int o = cy[i] * stride + cx[i] * 4;
                    if (Dist(buf[o], buf[o + 1], buf[o + 2], bgB, bgG, bgR) <= tol) match++;
                }

                if (match >= 3)
                {
                    bool[] vis = new bool[w * h];
                    Queue<int> q = new Queue<int>(w * 2 + h * 2);
                    Action<int, int> enq = delegate(int x, int y)
                    {
                        int idx = y * w + x;
                        if (vis[idx]) return;
                        int o = y * stride + x * 4;
                        if (Dist(buf[o], buf[o + 1], buf[o + 2], bgB, bgG, bgR) <= tol)
                        {
                            vis[idx] = true;
                            q.Enqueue(idx);
                        }
                    };
                    for (int x = 0; x < w; x++) { enq(x, 0); enq(x, h - 1); }
                    for (int y = 0; y < h; y++) { enq(0, y); enq(w - 1, y); }

                    while (q.Count > 0)
                    {
                        int idx = q.Dequeue();
                        int x = idx % w, y = idx / w;
                        buf[y * stride + x * 4 + 3] = 0;
                        if (x > 0) enq(x - 1, y);
                        if (x + 1 < w) enq(x + 1, y);
                        if (y > 0) enq(x, y - 1);
                        if (y + 1 < h) enq(x, y + 1);
                    }
                    if (feather > 0)
                    {
                        for (int y = 1; y < h - 1; y++)
                        for (int x = 1; x < w - 1; x++)
                        {
                            int idx = y * w + x;
                            if (vis[idx]) continue;
                            if (vis[idx - 1] || vis[idx + 1] || vis[idx - w] || vis[idx + w])
                            {
                                int o = y * stride + x * 4;
                                int d = Dist(buf[o], buf[o + 1], buf[o + 2], bgB, bgG, bgR);
                                if (d < tol + feather)
                                {
                                    double ratio = Math.Max(0.0, Math.Min(1.0, (d - tol) / (double)feather));
                                    buf[o + 3] = (byte)(buf[o + 3] * ratio);
                                }
                            }
                        }
                    }
                    keyed = true;
                }
            }

            int minX = w, minY = h, maxX = -1, maxY = -1;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (buf[y * stride + x * 4 + 3] > 10)
                {
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }

            Marshal.Copy(buf, 0, data.Scan0, buf.Length);
            bmp.UnlockBits(data);

            if (maxX < minX || maxY < minY) { minX = 0; minY = 0; maxX = w - 1; maxY = h - 1; }
            int cw = maxX - minX + 1, ch = maxY - minY + 1;
            int inner = (int)Math.Round(outSize * (1.0 - padRatio * 2.0));
            double scale = Math.Min((double)inner / cw, (double)inner / ch);
            int dw = Math.Max(1, (int)Math.Round(cw * scale));
            int dh = Math.Max(1, (int)Math.Round(ch * scale));
            int ox = (outSize - dw) / 2, oy = (outSize - dh) / 2;

            using (Bitmap canvas = new Bitmap(outSize, outSize, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(bmp, new Rectangle(ox, oy, dw, dh), new Rectangle(minX, minY, cw, ch), GraphicsUnit.Pixel);
                canvas.Save(dstPath, ImageFormat.Png);
            }
            return keyed ? "KEYED+SQUARED" : "ALPHA+SQUARED";
        }
    }
}
"@

if (-not ("AlphaBgProcessor" -as [type])) {
    Add-Type -TypeDefinition $csharpCode -ReferencedAssemblies @("System.Drawing")
}
New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null

$files = Get-ChildItem -LiteralPath $InputDir -File | Where-Object { $_.Extension -match '^\.(png|jpg|jpeg|bmp)$' }
$ok = 0; $keyed = 0
foreach ($f in $files) {
    $outName = [System.IO.Path]::GetFileNameWithoutExtension($f.Name) + ".png"
    $dst = Join-Path $OutputDir $outName
    try {
        $status = [AlphaBgProcessor]::ProcessFile($f.FullName, $dst, $Size, $Tolerance, $Feather, $PaddingRatio)
        $ok++
        if ($status -like "KEYED*") { $keyed++ }
    } catch {
        Write-Warning "Failed $($f.Name): $($_.Exception.Message)"
    }
}
Write-Output "Processed $ok / $($files.Count) images -> $OutputDir (background keyed: $keyed, size: ${Size}x${Size} transparent PNG)"
