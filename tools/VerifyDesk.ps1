# Run the actual pixel and collider code without starting the game or Unity.
# The preview is a swatch of the two fixtures only. No game assets are loaded.
[CmdletBinding()]
param([switch]$Preview)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$src=Get-Content (Join-Path $root 'Mod/Entrances.cs') -Raw
$start=$src.IndexOf('private readonly struct DeskProjection')
$end=$src.IndexOf('var tex = new Texture2D(', $start)
if($start -lt 0 -or $end -le $start){throw 'Could not find desk rasterizer'}
$body=$src.Substring($start,$end-$start).Replace('Sprite DeskCover','Color32[] DeskCover').Replace('Mathf.RoundToInt(', '(int)Math.Round(')
$coords=[regex]::Matches($src, 'AddFixture\(root.transform, (false|true), (-?[0-9.]+)f\)')
if($coords.Count -ne 2 -or $coords[0].Groups[1].Value -ne 'false' -or $coords[1].Groups[1].Value -ne 'true'){throw 'Expected daily and reports fixtures'}
$left=[float]$coords[0].Groups[2].Value
$right=[float]$coords[1].Groups[2].Value
Add-Type -TypeDefinition @"
using System;
using System.Numerics;
public static class DeskCheck {
    readonly struct Color32 {
        public readonly byte R,G,B,A;
        public Color32(byte r,byte g,byte b,byte a){ R=r; G=g; B=b; A=a; }
        public int Pixel() => A<<24 | R<<16 | G<<8 | B;
    }
    $body
        return pixels;
    }
    public static int[] Check(float left, float right) {
        const int w=DeskProjection.Width,h=DeskProjection.Height;
        const int canvasWidth=114,canvasHeight=42;
        var canvas=new int[canvasWidth*canvasHeight];
        int previousRight=int.MinValue;
        for(int i=0;i<2;i++){
            float pos=i==0?left:right;
            int dx=(canvasWidth-w)/2+(int)Math.Round((pos-(left+right)/2)*100);
            var s=new DeskProjection(pos);
            var hull=s.Outline();
            if(hull.Length!=6) throw new Exception("Unexpected collider");
            int back=s.X(30,0)-s.X(0,0),front=s.X(30,17)-s.X(0,17);
            if(front!=30 || back>=front || back<front-3) throw new Exception("Foreshortening");
            for(int u=0;u<=30;u+=30){
                // Both edges of each cover converge on the same point. Allow
                // for rounding each endpoint to the source pixel grid.
                float run=s.X(u,0)-s.X(u,17);
                float expected=(w/2-s.X(u,17)-100*pos)*17/264;
                if(run<=0 || Math.Abs(run-expected)>1) throw new Exception("Perspective mismatch");
            }
            for(int v=0;v<=17;v++)
                if(s.X(0,v)<1 || s.X(30,v)>=w) throw new Exception("Clipped edge");
            for(int k=0;k<6;k++){
                var a=hull[(k+1)%6]-hull[k];
                var b=hull[(k+2)%6]-hull[(k+1)%6];
                if(a.X*b.Y>=a.Y*b.X) throw new Exception("Invalid polygon");
            }
            int near=dx+s.X(0,17),far=dx+s.X(30,0);
            if(near<=previousRight) throw new Exception("Colliders intersect");
            previousRight=far;
            var data=DeskCover(i==1,s);
            for(int y=0;y<h;y++) for(int x=0;x<w;x++){
                var c=data[(h-1-y)*w+x];
                if(c.A==0) continue;
                if(dx+x<0 || dx+x>=canvasWidth) throw new Exception("Outside preview");
                int index=(y+8)*canvasWidth+dx+x;
                if(canvas[index]!=0) throw new Exception("Overlapping artwork");
                canvas[index]=c.Pixel();
            }
            Console.WriteLine("Desk {0}: front {1}, back {2}, centre shift {3}, 6-point convex collider",i+1,front,back,s.X(15,0)-s.X(15,17));
        }
        return canvas;
    }
}
"@
$pixels=[DeskCheck]::Check($left,$right)
if($Preview){
    Add-Type -AssemblyName System.Drawing
    $dir=New-Item -ItemType Directory -Force -Path (Join-Path $root 'dist')
    $file=Join-Path $dir 'DeskBooks.png'
    $image=[System.Drawing.Bitmap]::new(912,336)
    $graphics=[System.Drawing.Graphics]::FromImage($image)
    try {
        $graphics.Clear([System.Drawing.Color]::FromArgb(128,140,131))
        for($i=0;$i -lt $pixels.Count;$i++){
            if($pixels[$i] -eq 0){continue}
            $brush=[System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb($pixels[$i]))
            try {$graphics.FillRectangle($brush,($i%114)*8,[Math]::Floor($i/114)*8,8,8)}
            finally {$brush.Dispose()}
        }
        $image.Save($file,[System.Drawing.Imaging.ImageFormat]::Png)
        Write-Output $file
    } finally {$graphics.Dispose(); $image.Dispose()}
}
