<#
.SYNOPSIS
  Generates & normalizes 512x512 transparent-channel PNG logos for all tournaments in tournaments_pool.json.
  1. Reuses & squares existing logos from Workshop 3787082475 (with Border-BFS Alpha Keying + 512x512 square centering).
  2. Generates crisp transparent-background 512x512 esports shield emblems for all remaining tournaments.
#>
param(
    [string]$PoolJson = ".\config\tournaments_pool.json",
    [string]$T1PoolJson = ".\config\t1_pool.json",
    [string]$WorkshopIconsDir = "D:\SteamLibrary\steamapps\workshop\content\2749950\3787082475",
    [string]$OutputDir = ".\assets\tournaments_png"
)

Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null

$helperCs = @"
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

public static class LogoStudioV2
{
    private static int Dist(byte b0, byte g0, byte r0, byte b1, byte g1, byte r1)
    {
        int db = Math.Abs(b0 - b1);
        int dg = Math.Abs(g0 - g1);
        int dr = Math.Abs(r0 - r1);
        return Math.Max(db, Math.Max(dg, dr));
    }

    public static bool ProcessImageToTransparentSquare(string srcPath, string dstPath, int size, int tol, int feather)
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

            if (minA >= 245)
            {
                int o0 = cy[0] * stride + cx[0] * 4;
                byte bgB = buf[o0], bgG = buf[o0 + 1], bgR = buf[o0 + 2];
                int m = 0;
                for (int i = 0; i < 4; i++)
                {
                    int o = cy[i] * stride + cx[i] * 4;
                    if (Dist(buf[o], buf[o + 1], buf[o + 2], bgB, bgG, bgR) <= tol) m++;
                }
                if (m >= 3)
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
                                    double r = Math.Max(0.0, Math.Min(1.0, (d - tol) / (double)feather));
                                    buf[o + 3] = (byte)(buf[o + 3] * r);
                                }
                            }
                        }
                    }
                }
            }

            int minX = w, minY = h, maxX = -1, maxY = -1;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (buf[y * stride + x * 4 + 3] > 10)
                {
                    if (x < minX) minX = x; if (x > maxX) maxX = x;
                    if (y < minY) minY = y; if (y > maxY) maxY = y;
                }
            }
            Marshal.Copy(buf, 0, data.Scan0, buf.Length);
            bmp.UnlockBits(data);
            if (maxX < minX || maxY < minY) { minX = 0; minY = 0; maxX = w - 1; maxY = h - 1; }
            int cw = maxX - minX + 1, ch = maxY - minY + 1;
            int inner = (int)(size * 0.84);
            double sc = Math.Min((double)inner / cw, (double)inner / ch);
            int dw = Math.Max(1, (int)Math.Round(cw * sc)), dh = Math.Max(1, (int)Math.Round(ch * sc));
            int ox = (size - dw) / 2, oy = (size - dh) / 2;

            using (Bitmap outBmp = new Bitmap(size, size, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(outBmp))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.DrawImage(bmp, new Rectangle(ox, oy, dw, dh), new Rectangle(minX, minY, cw, ch), GraphicsUnit.Pixel);
                outBmp.Save(dstPath, ImageFormat.Png);
            }
            return true;
        }
    }

    public static void GenerateTransparentBadge(string dstPath, string title, string tier, string category, int size)
    {
        int hash = 17;
        for (int i = 0; i < title.Length; i++) hash = hash * 31 + title[i];
        hash = Math.Abs(hash);

        Color primary, accent, border;
        if (tier == "T1")
        {
            int idx = hash % 3;
            if (idx == 0) { primary = Color.FromArgb(248, 36, 28, 18); accent = Color.FromArgb(255, 250, 200, 70); border = Color.FromArgb(255, 255, 224, 120); }
            else if (idx == 1) { primary = Color.FromArgb(248, 18, 30, 58); accent = Color.FromArgb(255, 240, 185, 55); border = Color.FromArgb(255, 250, 215, 110); }
            else { primary = Color.FromArgb(248, 52, 16, 26); accent = Color.FromArgb(255, 245, 100, 95); border = Color.FromArgb(255, 255, 175, 115); }
        }
        else if (tier == "T2")
        {
            int idx = hash % 3;
            if (idx == 0) { primary = Color.FromArgb(245, 24, 38, 66); accent = Color.FromArgb(255, 240, 185, 55); border = Color.FromArgb(255, 250, 205, 85); }
            else if (idx == 1) { primary = Color.FromArgb(245, 20, 48, 72); accent = Color.FromArgb(255, 45, 205, 235); border = Color.FromArgb(255, 95, 225, 250); }
            else { primary = Color.FromArgb(245, 58, 22, 34); accent = Color.FromArgb(255, 235, 85, 95); border = Color.FromArgb(255, 250, 130, 130); }
        }
        else if (tier == "T3")
        {
            int idx = hash % 2;
            if (idx == 0) { primary = Color.FromArgb(245, 22, 46, 44); accent = Color.FromArgb(255, 65, 210, 150); border = Color.FromArgb(255, 110, 235, 180); }
            else { primary = Color.FromArgb(245, 28, 34, 62); accent = Color.FromArgb(255, 110, 155, 255); border = Color.FromArgb(255, 150, 185, 255); }
        }
        else
        {
            int idx = hash % 2;
            if (idx == 0) { primary = Color.FromArgb(245, 46, 26, 56); accent = Color.FromArgb(255, 215, 120, 255); border = Color.FromArgb(255, 235, 165, 255); }
            else { primary = Color.FromArgb(245, 54, 34, 22); accent = Color.FromArgb(255, 255, 150, 55); border = Color.FromArgb(255, 255, 185, 105); }
        }

        string[] parts = title.Split(new char[] { ' ', ':', '-', '/' }, StringSplitOptions.RemoveEmptyEntries);
        string mono = "";
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length > 0 && char.IsLetterOrDigit(parts[i][0])) mono += char.ToUpperInvariant(parts[i][0]);
            if (mono.Length >= 3) break;
        }
        if (mono.Length < 2 && title.Length >= 2) mono = title.Substring(0, Math.Min(3, title.Length)).ToUpperInvariant();

        using (Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb))
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            float s = size;
            PointF[] shield = new PointF[] {
                new PointF(s * 0.50f, s * 0.06f),
                new PointF(s * 0.88f, s * 0.18f),
                new PointF(s * 0.84f, s * 0.64f),
                new PointF(s * 0.50f, s * 0.94f),
                new PointF(s * 0.16f, s * 0.64f),
                new PointF(s * 0.12f, s * 0.18f)
            };

            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddPolygon(shield);
                using (LinearGradientBrush brush = new LinearGradientBrush(new PointF(0, s * 0.06f), new PointF(0, s * 0.94f), primary, Color.FromArgb(250, 12, 16, 26)))
                    g.FillPath(brush, gp);

                g.SetClip(gp);
                using (SolidBrush accBrush = new SolidBrush(accent))
                    g.FillRectangle(accBrush, s * 0.10f, s * 0.06f, s * 0.80f, s * 0.14f);
                g.ResetClip();

                using (Pen pen = new Pen(border, s * 0.028f))
                {
                    pen.LineJoin = LineJoin.Round;
                    g.DrawPath(pen, gp);
                }
            }

            StringFormat sf = new StringFormat();
            sf.Alignment = StringAlignment.Center;
            sf.LineAlignment = StringAlignment.Center;

            using (Font fTier = new Font("Segoe UI", s * 0.065f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush bDark = new SolidBrush(Color.FromArgb(255, 16, 20, 28)))
                g.DrawString(tier, fTier, bDark, new RectangleF(s * 0.20f, s * 0.08f, s * 0.60f, s * 0.11f), sf);

            using (Font fMono = new Font("Segoe UI", s * 0.23f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush bWhite = new SolidBrush(Color.White))
                g.DrawString(mono, fMono, bWhite, new RectangleF(s * 0.14f, s * 0.27f, s * 0.72f, s * 0.30f), sf);

            string shortLabel = title.Length > 24 ? title.Substring(0, 22) + "..." : title;
            using (Font fName = new Font("Segoe UI", s * 0.056f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush bAcc = new SolidBrush(border))
                g.DrawString(shortLabel.ToUpperInvariant(), fName, bAcc, new RectangleF(s * 0.18f, s * 0.58f, s * 0.64f, s * 0.22f), sf);

            bmp.Save(dstPath, ImageFormat.Png);
        }
    }
}
"@

if (-not ("LogoStudioV2" -as [type])) {
    Add-Type -TypeDefinition $helperCs -ReferencedAssemblies @("System.Drawing")
}

$wsMap = @{}
if (Test-Path $WorkshopIconsDir) {
    Get-ChildItem $WorkshopIconsDir -Recurse -Filter "*.png" | ForEach-Object { $wsMap[$_.BaseName] = $_.FullName }
}

$pool = New-Object System.Collections.ArrayList
if (Test-Path $PoolJson) {
    $pItems = Get-Content $PoolJson -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach ($x in $pItems) { [void]$pool.Add($x) }
}
if (Test-Path $T1PoolJson) {
    $t1s = Get-Content $T1PoolJson -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach ($x in $t1s) {
        [void]$pool.Add([PSCustomObject]@{ Name = [string]$x.Name; Tier = "T1"; PoolCategory = [string]$x.SubTier; LogoKey = [string]$x.LogoKey })
    }
}
$reused = 0; $badged = 0; $seenKeys = @{}

foreach ($item in $pool) {
    $key = [string]$item.LogoKey
    if ([string]::IsNullOrWhiteSpace($key) -or $seenKeys.ContainsKey($key)) { continue }
    $seenKeys[$key] = $true
    $dst = Join-Path $OutputDir "$key.png"

    if ($wsMap.ContainsKey($key)) {
        [void][LogoStudioV2]::ProcessImageToTransparentSquare($wsMap[$key], $dst, 512, 28, 18)
        $reused++
    } else {
        [LogoStudioV2]::GenerateTransparentBadge($dst, [string]$item.Name, [string]$item.Tier, [string]$item.PoolCategory, 512)
        $badged++
    }
}

Write-Output "Logos ready in $OutputDir : Reused+Squared=$reused | TransparentBadges=$badged | Total=$($reused + $badged)"
