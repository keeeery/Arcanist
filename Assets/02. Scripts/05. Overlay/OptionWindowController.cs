using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Arcanist
{
    public class OptionWindowController : MonoBehaviour
    {
        [Header("Panels")]
        [SerializeField] private GameObject screenPanel;
        [SerializeField] private GameObject soundPanel;
        [SerializeField] private GameObject controlPanel;

        [Header("Header Texts")]
        [SerializeField] private TMP_Text screenHeaderText;
        [SerializeField] private TMP_Text soundHeaderText;
        [SerializeField] private TMP_Text controlHeaderText;

        [Header("Screen")]
        [SerializeField] private TMP_Text fullscreenStateText;
        [SerializeField] private TMP_Text resolutionStateText;
        [SerializeField] private Vector2Int[] resolutions =
        {
            new Vector2Int(1280, 720),
            new Vector2Int(1600, 900),
            new Vector2Int(1920, 1080)
        };

        [Header("Sound")]
        [SerializeField] private Slider masterVolumeSlider;

        private int resolutionIndex;
        private bool isFullscreen;

        private void OnEnable()
        {
            SyncWithCurrentScreen();
            ShowScreenPanel();
            RefreshUI();
        }

        public void ShowScreenPanel()
        {
            ShowPanel(screenPanel);
            SetHeaderUnderline(screenHeaderText);
        }

        public void ShowSoundPanel()
        {
            ShowPanel(soundPanel);
            SetHeaderUnderline(soundHeaderText);
        }

        public void ShowControlPanel()
        {
            ShowPanel(controlPanel);
            SetHeaderUnderline(controlHeaderText);
        }

        private void ShowPanel(GameObject targetPanel)
        {
            screenPanel?.SetActive(screenPanel == targetPanel);
            soundPanel?.SetActive(soundPanel == targetPanel);
            controlPanel?.SetActive(controlPanel == targetPanel);
        }

        private void SetHeaderUnderline(TMP_Text selectedHeader)
        {
            SetUnderline(screenHeaderText, screenHeaderText == selectedHeader);
            SetUnderline(soundHeaderText, soundHeaderText == selectedHeader);
            SetUnderline(controlHeaderText, controlHeaderText == selectedHeader);
        }

        private void SetUnderline(TMP_Text headerText, bool isSelected)
        {
            if (headerText == null)
                return;

            if (isSelected)
                headerText.fontStyle |= FontStyles.Underline;
            else
                headerText.fontStyle &= ~FontStyles.Underline;
        }

        public void ToggleFullscreen()
        {
            isFullscreen = !isFullscreen;
            ApplyResolution();

            UpdateFullscreenText();
            UpdateResolutionText();
        }

        public void SelectNextResolution()
        {
            if (resolutions == null || resolutions.Length == 0)
                return;

            resolutionIndex = (resolutionIndex + 1) % resolutions.Length;
            ApplyResolution();
            UpdateResolutionText();
        }

        public void SelectPreviousResolution()
        {
            if (resolutions == null || resolutions.Length == 0)
                return;

            resolutionIndex--;

            if (resolutionIndex < 0)
                resolutionIndex = resolutions.Length - 1;

            ApplyResolution();
            UpdateResolutionText();
        }

        public void SetMasterVolume(float value)
        {
            AudioManager.Instance.SetMasterVolume(value);
        }

        /// <summary>
        /// 저장값 대신 현재 실제 화면 상태를 읽습니다.
        /// Alt+Enter·창 크기 조절처럼 옵션 창 밖에서 바뀐 상태도 반영하기 위해서이며,
        /// 화면 모드와 해상도는 Unity가 다음 실행 때까지 자체적으로 저장합니다.
        /// </summary>
        private void SyncWithCurrentScreen()
        {
            isFullscreen = Screen.fullScreenMode != FullScreenMode.Windowed;
            resolutionIndex = GetClosestResolutionIndex(Screen.width, Screen.height);
        }


        private void ApplyResolution()
        {
            if (isFullscreen)
            {
                Resolution currentResolution = Screen.currentResolution;
                Screen.SetResolution(
                    currentResolution.width,
                    currentResolution.height,
                    FullScreenMode.FullScreenWindow
                );
                return;
            }

            if (resolutions == null || resolutions.Length == 0)
                return;

            Vector2Int resolution = resolutions[resolutionIndex];
            Screen.SetResolution(
                resolution.x,
                resolution.y,
                FullScreenMode.Windowed
            );
        }

        private void RefreshUI()
        {
            UpdateFullscreenText();
            UpdateCurrentScreenResolutionText();

            if (masterVolumeSlider != null)
                masterVolumeSlider.SetValueWithoutNotify(AudioManager.Instance.MasterVolume);
        }

        private void UpdateFullscreenText()
        {
            if (fullscreenStateText == null)
                return;

            fullscreenStateText.text = isFullscreen ? "켜짐" : "꺼짐";
        }

        private void UpdateResolutionText()
        {
            if (resolutionStateText == null)
                return;

            if (isFullscreen)
            {
                Resolution currentResolution = Screen.currentResolution;
                resolutionStateText.text = $"{currentResolution.width} x {currentResolution.height}";
                return;
            }

            if (resolutions == null || resolutions.Length == 0)
            {
                resolutionStateText.text = "없음";
                return;
            }

            Vector2Int resolution = resolutions[resolutionIndex];
            resolutionStateText.text = $"{resolution.x} x {resolution.y}";
        }

        // 창을 열 때는 목록에 없는 크기(창을 직접 늘린 경우 등)도 있는 그대로 보여줍니다.
        // 해상도를 바꾼 직후에는 Screen.width가 다음 프레임에 갱신되므로 이 함수 대신 UpdateResolutionText를 씁니다.
        private void UpdateCurrentScreenResolutionText()
        {
            if (resolutionStateText == null)
                return;

            if (isFullscreen)
            {
                UpdateResolutionText();
                return;
            }

            resolutionStateText.text = $"{Screen.width} x {Screen.height}";
        }

        private int GetClosestResolutionIndex(int width, int height)
        {
            if (resolutions == null || resolutions.Length == 0)
                return 0;

            int closestIndex = 0;
            int closestGap = int.MaxValue;

            for (int i = 0; i < resolutions.Length; i++)
            {
                int gap = Mathf.Abs(resolutions[i].x - width) + Mathf.Abs(resolutions[i].y - height);

                if (gap < closestGap)
                {
                    closestGap = gap;
                    closestIndex = i;
                }
            }

            return closestIndex;
        }
    }
}
