using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ChromaGLS.Updates
{
    internal sealed class UpdateBannerHoverTrigger : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private Action<bool>? _onHoverChanged;

        internal void Initialize(Action<bool> onHoverChanged)
        {
            _onHoverChanged = onHoverChanged;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _onHoverChanged?.Invoke(true);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _onHoverChanged?.Invoke(false);
        }

        private void OnDisable()
        {
            _onHoverChanged?.Invoke(false);
        }
    }
}
