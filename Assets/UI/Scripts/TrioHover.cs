using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace CardGame.UI
{
    /// <summary>Runs an action when the pointer enters; on touch screens the tap itself does the same.</summary>
    public sealed class TrioHover : MonoBehaviour,IPointerEnterHandler
    {
        private Action entered;
        public static void Bind(GameObject target,Action action){target.AddComponent<TrioHover>().entered=action;}
        public void OnPointerEnter(PointerEventData data){entered?.Invoke();}
    }
}
