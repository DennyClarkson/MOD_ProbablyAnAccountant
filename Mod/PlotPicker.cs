using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ProbablyAccountant
{
    // A single transparent surface covers the whole plot. No Update,
    // per-date button, tooltip object or polling in the rest of the game.
    internal sealed class PlotPicker : MonoBehaviour,IPointerEnterHandler,IPointerMoveHandler,
        IPointerExitHandler,IPointerClickHandler
    {
        RectTransform area;
        ChartPointer map;
        Action<int> read,save;
        Action[] open;
        int bound;
        internal int Pinned {get; private set;}
        internal int Reading {get; private set;}
        internal void Bind(ChartPointer map,int initial,Action<int> read,Action<int> save,Action[] open)
        {
            area=(RectTransform)transform;
            bound=Time.frameCount;
            this.map=map;
            this.read=read;
            this.save=save;
            this.open=open;
            Pinned=initial;
            Reading=-1;
            Preview(initial);
        }
        internal void Preview(int index)
        {
            if(index<0) index=Pinned;
            if(Reading==index) return;
            Reading=index;
            read(index);
        }
        internal void Pin(int index)
        {
            if(index<0) return;
            Pinned=index;
            Preview(index);
            save?.Invoke(index);
        }
        int Position(PointerEventData e,out bool date)
        {
            date=false;
            if(!RectTransformUtility.ScreenPointToLocalPointInRectangle(area,e.position,e.enterEventCamera,out var point))
                return -1;
            date=point.y-area.rect.yMin<32;
            return map.Pick(point.x-area.rect.xMin,date);
        }
        public void OnPointerEnter(PointerEventData e)
        {
            // Don't move the reading underneath a click from a previous page.
            if(Time.frameCount-bound<=2 && e.delta.sqrMagnitude<1) return;
            Preview(Position(e,out _));
        }
        public void OnPointerMove(PointerEventData e)
        {
            if(e.delta.sqrMagnitude>0) Preview(Position(e,out _));
        }
        public void OnPointerExit(PointerEventData e)=>Preview(Pinned);
        public void OnPointerClick(PointerEventData e)
        {
            if(e.button!=PointerEventData.InputButton.Left || e.dragging) return;
            int index=Position(e,out bool date);
            if(index<0) return;
            if(date && open!=null && open[index]!=null) open[index]();
            else Pin(index);
        }
    }
}
