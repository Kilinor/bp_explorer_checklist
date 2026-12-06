using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace BPChecklist
{
    // Toggle only answers the left button; this adds a right-click action beside it.
    public class RightClick : MonoBehaviour, IPointerClickHandler
    {
        public Action clicked;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Right && clicked != null) clicked();
        }
    }
}
