using UnityEngine;

namespace ChromaGLS.Updates
{
    internal sealed class UpdateBannerLifecycle : MonoBehaviour
    {
        private UpdateBannerPresenter _presenter = null!;
        private HMUI.HoverHintController _hintController = null!;

        internal void Initialize(UpdateBannerPresenter presenter, HMUI.HoverHintController hintController)
        {
            _presenter = presenter;
            _hintController = hintController;
        }

        private void OnEnable()
        {
            _presenter.SetMainMenuActive(true);
        }

        private void OnDisable()
        {
            _presenter.SetMainMenuActive(false);
            if (_hintController == null)
                return;

            // The native tooltip panel is shared with other mods and may still be parented to this screen after hiding.
            HMUI.HoverHintPanel? hintPanel = GetComponentInChildren<HMUI.HoverHintPanel>(true);
            if (hintPanel != null)
            {
                hintPanel.Hide();
                hintPanel.transform.SetParent(_hintController.transform, false);
            }
        }
    }
}
