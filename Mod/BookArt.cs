using UnityEngine;

namespace ProbablyAccountant
{
    // Small symbols cut from the same palette as the desk books. Each is
    // drawn once in whole pixels and lives as long as the two covers.
    internal static partial class Paper
    {
        static readonly Sprite[] Symbols=new Sprite[4];
        static Sprite leafTab,leafLine;

        internal static Sprite CashSymbol(int id)
        {
            if(Symbols[id]) return Symbols[id];
            const int w=18,h=16;
            var pixels=new Color32[w*h];
            void Bar(int x,int y,int a,int b,Color32 color)
            {
                for(int j=y;j<y+b;j++) for(int i=x;i<x+a;i++) pixels[(h-1-j)*w+i]=color;
            }
            var shadow=Rgb(0x522f30);
            var gold=Rgb(0xedb656);
            var light=Rgb(0xffe899);
            if(id<2)
            {
                // In and out are distinguished by direction as well as ink.
                for(int stack=0;stack<3;stack++)
                {
                    int y=11-3*stack;
                    Bar(1,y,10,5,shadow); Bar(0,y+1,12,3,shadow);
                    Bar(1,y+1,10,2,gold); Bar(2,y+3,8,1,Bronze);
                    Bar(2,y+1,6,1,light); Bar(3,y+2,2,2,Cream);
                }
                int Arrow(int y)=>id==0?y:10-y;
                for(int i=0;i<5;i++) Bar(13,Arrow(i),3,1,id==0?Sea:Rust);
                for(int i=0;i<4;i++) Bar(11+i,Arrow(5+i),7-2*i,1,id==0?Sea:Rust);
            }
            else if(id==2)
            {
                // A brass-clasp purse.
                Bar(2,2,12,12,shadow); Bar(1,3,15,10,shadow);
                Bar(2,3,11,2,Bronze); Bar(3,3,9,1,light);
                Bar(2,5,13,7,Rust); Bar(3,5,11,1,Mark);
                Bar(3,11,11,1,shadow); Bar(10,6,7,5,shadow);
                Bar(11,7,5,3,gold); Bar(12,8,2,1,shadow);
            }
            else
            {
                // The little ruled cash book has a dark outline on both
                // green and rust backgrounds.
                Bar(2,0,13,15,Ink); Bar(1,1,15,13,Ink);
                Bar(2,1,13,12,Cream); Bar(3,12,11,2,gold);
                Bar(4,1,1,12,Bronze); Bar(6,3,7,1,Sea);
                Bar(6,6,3,1,Rust); Bar(11,6,2,1,Rust);
                Bar(6,9,7,1,Sea); Bar(11,11,2,5,Rust);
            }
            return Symbols[id]=Make(pixels,w,h);
        }

        static Sprite LeafButton(bool selected)
        {
            if(selected && leafTab) return leafTab;
            if(!selected && leafLine) return leafLine;
            const int w=18;
            var pixels=new Color32[w*w];
            for(int y=0;y<w;y++) for(int x=0;x<w;x++)
            {
                if(selected)
                {
                    // Double notch on the free edge and a sewn spine.
                    if(x>=w-3 && Mathf.Abs(2*y-w+1)<(x-w+4)*2) continue;
                    byte level=(byte)(x==2 || y==0 || x==w-1?195:255);
                    pixels[y*w+x]=new Color32(level,level,level,255);
                }
                else
                {
                    if(y==0 && x>1 && x<w-2) pixels[x]=new Color32(122,85,44,122);
                    else pixels[y*w+x]=new Color32(255,255,255,40);
                }
            }
            if(selected) return leafTab=Make(pixels,w,w,8);
            return leafLine=Make(pixels,w,w,8);
        }
    }
}
