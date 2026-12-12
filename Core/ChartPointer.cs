using System;

namespace ProbablyAccountant
{
    // Chart-local coordinates. The body follows the nearest plotted point.
    // The printed dates below it can span several points on a dense page.
    internal sealed class ChartPointer
    {
        internal const int Left=118,Right=842;
        readonly int count;
        readonly (int Index,float Start,float End)[] dates;
        int labels;
        internal ChartPointer(int count)
        {
            if(count<2 || count>ChartPage.Capacity) throw new ArgumentOutOfRangeException(nameof(count));
            this.count=count;
            dates=new (int,float,float)[Math.Min(count,8)];
        }
        internal float X(int index)=>Left+(float)(Right-Left)*index/(count-1);
        internal void Label(int index,float left,float width)=>dates[labels++]=(index,left,left+width);
        internal int Pick(float x,bool date)
        {
            if(!date)
            {
                if(x<Left-14 || x>Right+14) return -1;
                return Math.Max(0,Math.Min(count-1,(int)Math.Floor((x-Left)*(count-1)/(Right-Left)+.5)));
            }
            for(int i=0;i<labels;i++)
                if(x>=dates[i].Start && x<=dates[i].End) return dates[i].Index;
            return -1;
        }

        // A line segment is shared only when BOTH endpoints agree exactly.
        // A missing reading can never share an observed point, even a zero.
        // The first member paints the entire group, the others return 0.
        internal static int Group(decimal?[][] series,int metric,int index,bool segment)
        {
            var values=series[metric];
            if(!values[index].HasValue || segment && (index==0 || !values[index-1].HasValue)) return 0;
            int result=1<<metric;
            for(int s=0;s<series.Length;s++)
            {
                if(s==metric || values[index]!=series[s][index] ||
                   segment && values[index-1]!=series[s][index-1]) continue;
                if(s<metric) return 0;
                result|=1<<s;
            }
            return result;
        }
    }
}
