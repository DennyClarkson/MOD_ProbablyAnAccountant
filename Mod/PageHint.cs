using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ProbablyAccountant
{
    // Native hints belong to their trigger. Delay the request, not the
    // game's own overlay, so another mod's hint can never be dismissed.
    // No Update callback on rows that are idle or parked between pages.
    internal sealed class PageHint : CustomUITooltipTrigger, IPointerEnterHandler, IPointerExitHandler
    {
        Coroutine pending;
        bool visible;
        int bound;

        void OnEnable()=>bound=Time.frameCount;

        void IPointerEnterHandler.OnPointerEnter(PointerEventData data)
        {
            // Rebinding a row beneath a resting pointer is not a hover.
            if(Time.frameCount-bound<=2 && data!=null && data.delta.sqrMagnitude<1) return;
            if(pending==null && !visible && !string.IsNullOrEmpty(tooltipText))
                pending=StartCoroutine(Reveal());
        }

        IEnumerator Reveal()
        {
            yield return new WaitForSecondsRealtime(.65f);
            pending=null;
            if(!isActiveAndEnabled || string.IsNullOrEmpty(tooltipText)) yield break;
            visible=true;
            base.OnPointerEnter(null);
        }

        void IPointerExitHandler.OnPointerExit(PointerEventData data)=>Dismiss();
        void OnDisable()=>Dismiss();
        internal void Dismiss()
        {
            if(pending!=null) StopCoroutine(pending);
            pending=null;
            if(visible) base.OnPointerExit(null);
            visible=false;
        }
    }

    internal static partial class Reader
    {
        static void Hint(string value)
        {
            var element=ui.Last;
            if(!element.root) return;
            var tip=element.root.GetComponent<PageHint>()??element.root.AddComponent<PageHint>();
            tip.tooltipText=value;
            if(element.image) element.image.raycastTarget=true;
            else if(element.text) element.text.raycastTarget=true;
        }
    }
}
