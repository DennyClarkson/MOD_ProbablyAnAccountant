using System;

namespace ProbablyAccountant
{
    // Same cut-off and comparison range in the reader and in a fresh export.
    // At most two sealed reports, never a working balance. Closing objects are
    // rebuilt by RestoreIndex, including on a rollback to a different branch
    // with the same day number, count, and cash. A null close is not a key.
    internal readonly struct ReportWindow
    {
        readonly Book.Closing last;
        internal readonly Report Current,Prior;
        internal readonly int Shift;
        internal static int ComparisonShift(int from,int cutoff,int span)=>
            Math.Max(span,Math.Max(1,cutoff-from+1));
        internal ReportWindow(Book book,int from,int cutoff,int span,bool full,bool compare=true,ReportWindow reuse=default)
        {
            last=book.LastClose(book.Day-1);
            bool same=last!=null && ReferenceEquals(last,reuse.last);
            Report Read(int a,int b)
            {
                if(same)
                {
                    if(reuse.Current?.From==a && reuse.Current.To==b) return reuse.Current;
                    if(reuse.Prior?.From==a && reuse.Prior.To==b) return reuse.Prior;
                }
                return new Report(book,a,b);
            }
            Current=Read(from,cutoff);
            Shift=ComparisonShift(from,cutoff,span);
            int start=from-Shift,end=full?from-1:cutoff-Shift;
            Prior=null;
            if(compare && Current.Days>0 && start>=1 && end>=book.First && start<=end)
            {
                var earlier=Read(start,end);
                if(earlier.Days>0) Prior=earlier;
            }
        }
    }
}
