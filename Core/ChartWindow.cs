using System;

namespace ProbablyAccountant
{
    // Local to a chart page and its metric selector. The current and prior
    // slots cover at most 2 x 28 readings. Never retained on a book.
    internal sealed class ChartWindow
    {
        Book owner;
        Book.Closing last;
        int first,end,count,shift;
        readonly Report[] slots=new Report[2*ChartPage.Capacity];

        internal static int Days(Book book,int from,int to)=>
            to<from?0:book.ClosedThrough(to)-book.ClosedThrough(from-1);

        internal void Prepare(Book book,ChartPage page,int periodShift)
        {
            var close=book.LastClose(book.Day-1);
            if(close==null || !ReferenceEquals(close,last) || !ReferenceEquals(owner,book) ||
                page.First!=first || page.Last!=end || page.Columns.Length!=count || periodShift!=shift)
            {
                Array.Clear(slots,0,slots.Length);
                first=page.First;end=page.Last;count=page.Columns.Length;shift=periodShift;
                owner=book;last=close;
            }
        }

        internal Report Read(ChartPeriod period,int column,bool previous)
        {
            int index=column+(previous?ChartPage.Capacity:0);
            var p=slots[index];
            if(p!=null && p.From==period.From && p.To==period.To) return p;
            return slots[index]=period.Read(owner);
        }
    }
}
