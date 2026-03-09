// CharacterBuilderUI.cs
// Dual-mode character builder: Photo Sticker (webcam + BodyPix) or DiceBear pixel art avatar.
// Press 'C' to toggle panel.

using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using BabaRGS.Core.State;
using BabaRGS.UnityView.Data;
using BabaRGS.UnityView.Rendering;

namespace BabaRGS.UnityView.CharacterBuilder
{
    public sealed class CharacterBuilderUI : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private GameBootstrap bootstrap;
        [SerializeField] private CustomCharacterRegistry registry;
        [SerializeField] private GridRenderer gridRenderer;

        [Header("BodyPix Segmentation (Photo mode)")]
        [SerializeField] private BodyPix.ResourceSet bodyPixResources;

        [Header("Photo Sticker Settings")]
        [SerializeField, Range(32, 128)] private int stickerSize = 64;
        [SerializeField] private Color outlineColor = Color.white;
        [SerializeField, Range(1, 4)] private int outlineWidth = 2;

        private enum Mode { Photo, Avatar }
        private Mode _mode = Mode.Avatar;

        // UI elements.
        private Canvas _canvas;
        private GameObject _panel;
        private Button _photoModeBtn, _avatarModeBtn;
        private GameObject _photoGroup, _avatarGroup;
        private RawImage _webcamPreview;
        private RawImage _capturedPreview;
        private InputField _nameInput;
        private Button _captureBtn, _generateBtn, _confirmBtn;
        private Text _statusText;

        // Avatar mode: style cycling.
        private int _styleIndex;
        private Text _styleLabel;

        // BodyPix detector.
        private BodyPix.BodyDetector _detector;

        // State.
        private WebCamTexture _cam;
        private Texture2D _resultTex;
        private Sprite _finalSprite;
        private bool _isOpen;
        private bool _generating;

        private void Start()
        {
            if (bodyPixResources != null)
                _detector = new BodyPix.BodyDetector(bodyPixResources, 512, 384);

            BuildUI();
            _panel.SetActive(false);
        }

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.cKey.wasPressedThisFrame)
            {
                if (_isOpen) Close();
                else Open();
            }
        }

        private void OnDestroy()
        {
            StopWebcam();
            _detector?.Dispose();
        }

        public void SetReferences(GameBootstrap boot, CustomCharacterRegistry reg, GridRenderer grid)
        {
            bootstrap = boot;
            registry = reg;
            gridRenderer = grid;
        }

        // ---- Open / Close ----

        private void Open()
        {
            _isOpen = true;
            _panel.SetActive(true);
            ClearPreview();
            _nameInput.text = "";
            _confirmBtn.interactable = false;
            _statusText.text = "";
            SetMode(_mode);
        }

        private void Close()
        {
            _isOpen = false;
            _panel.SetActive(false);
            StopWebcam();
        }

        // ---- Mode switching ----

        private void SetMode(Mode mode)
        {
            _mode = mode;
            ClearPreview();
            _confirmBtn.interactable = false;

            bool isPhoto = mode == Mode.Photo;
            _photoGroup.SetActive(isPhoto);
            _avatarGroup.SetActive(!isPhoto);

            // Highlight active tab.
            _photoModeBtn.GetComponent<Image>().color = isPhoto
                ? new Color(0.3f, 0.5f, 0.8f, 1f)
                : new Color(0.2f, 0.2f, 0.22f, 1f);
            _avatarModeBtn.GetComponent<Image>().color = !isPhoto
                ? new Color(0.3f, 0.5f, 0.8f, 1f)
                : new Color(0.2f, 0.2f, 0.22f, 1f);

            if (isPhoto)
            {
                StartWebcam();
                _statusText.text = "Position yourself, then Capture.";
            }
            else
            {
                StopWebcam();
                UpdateStyleLabel();
                _statusText.text = "Enter a name and click Generate.";
            }
        }

        // ---- Webcam ----

        private void StartWebcam()
        {
            if (_cam != null && _cam.isPlaying) return;

            var devices = WebCamTexture.devices;
            if (devices.Length == 0)
            {
                _statusText.text = "No webcam found.";
                return;
            }

            _cam = new WebCamTexture(devices[0].name, 640, 480, 30);
            _cam.Play();
            _webcamPreview.texture = _cam;
            _webcamPreview.color = Color.white;
        }

        private void StopWebcam()
        {
            if (_cam != null)
            {
                _cam.Stop();
                _cam = null;
            }
        }

        // ---- Photo capture ----

        private void OnCapture()
        {
            if (_cam == null || !_cam.isPlaying)
            {
                _statusText.text = "Webcam not active.";
                return;
            }

            _statusText.text = "Processing...";

            Texture2D masked;
            if (_detector != null)
            {
                masked = WebcamPixelator.RemoveBackground(_cam, _detector);
            }
            else
            {
                int srcSize = Mathf.Min(_cam.width, _cam.height);
                int srcX = (_cam.width - srcSize) / 2;
                int srcY = (_cam.height - srcSize) / 2;
                masked = new Texture2D(srcSize, srcSize, TextureFormat.RGBA32, false);
                masked.SetPixels(_cam.GetPixels(srcX, srcY, srcSize, srcSize));
                masked.Apply();
            }

            _resultTex = WebcamPixelator.MakeSticker(masked, stickerSize, outlineColor, outlineWidth);
            Object.Destroy(masked);

            _finalSprite = WebcamPixelator.ToSprite(_resultTex);
            ShowPreview(_resultTex);
            _statusText.text = "Enter a name and Confirm, or recapture.";
        }

        // ---- DiceBear avatar ----

        private async void OnGenerate()
        {
            string seed = _nameInput.text.Trim();
            if (string.IsNullOrEmpty(seed))
            {
                _statusText.text = "Enter a name first.";
                return;
            }
            if (_generating) return;
            _generating = true;
            _generateBtn.interactable = false;
            _statusText.text = "Generating...";

            string style = DiceBearClient.Styles[_styleIndex];
            var tex = await DiceBearClient.FetchAvatar(seed, style, 128);

            _generating = false;
            _generateBtn.interactable = true;

            if (tex == null)
            {
                _statusText.text = "Failed to generate avatar. Check internet.";
                return;
            }

            _resultTex = tex;
            _finalSprite = WebcamPixelator.ToSprite(_resultTex);
            ShowPreview(_resultTex);
            _statusText.text = "Click Confirm to add to board.";
        }

        private void CycleStyle(int dir)
        {
            _styleIndex = (_styleIndex + dir + DiceBearClient.Styles.Length) % DiceBearClient.Styles.Length;
            UpdateStyleLabel();
        }

        private void UpdateStyleLabel()
        {
            _styleLabel.text = DiceBearClient.Styles[_styleIndex];
        }

        // ---- Confirm ----

        private void OnConfirm()
        {
            if (_finalSprite == null) return;
            if (bootstrap == null || bootstrap.Rgs == null) return;

            var charName = string.IsNullOrWhiteSpace(_nameInput.text)
                ? $"Custom_{registry.Count}"
                : _nameInput.text.Trim();

            var state = bootstrap.Rgs.State;
            int cx = state.Grid.Width / 2;
            int cy = state.Grid.Height / 2;

            var id = state.AllocateId();
            var entity = Entity.MakeObject(id, ObjectType.Custom, new CellCoord(cx, cy));

            registry.Register(id, charName, _finalSprite);
            state.AddEntity(entity);

            _statusText.text = $"'{charName}' added to the board!";
            _finalSprite = null;
            _resultTex = null;
            ClearPreview();
            _nameInput.text = "";
            _confirmBtn.interactable = false;
        }

        // ---- Preview helpers ----

        private void ShowPreview(Texture2D tex)
        {
            _capturedPreview.texture = tex;
            _capturedPreview.color = Color.white;
            _confirmBtn.interactable = true;
        }

        private void ClearPreview()
        {
            _capturedPreview.texture = null;
            _capturedPreview.color = new Color(0.15f, 0.15f, 0.15f, 1f);
        }

        // ---- UI Construction ----

        private void BuildUI()
        {
            var canvasGo = new GameObject("CharacterBuilderCanvas");
            canvasGo.transform.SetParent(transform, false);
            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 200;
            canvasGo.AddComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            canvasGo.GetComponent<CanvasScaler>().referenceResolution = new Vector2(1920, 1080);
            canvasGo.AddComponent<GraphicRaycaster>();

            _panel = MkPanel(canvasGo.transform, "BuilderPanel",
                new Vector2(520, 520), new Color(0.1f, 0.1f, 0.12f, 0.95f));
            var pr = _panel.GetComponent<RectTransform>();
            pr.anchorMin = pr.anchorMax = new Vector2(0.5f, 0.5f);
            pr.anchoredPosition = Vector2.zero;

            // Title.
            MkText(_panel.transform, "Title", "CHARACTER BUILDER",
                new Vector2(0, 225), new Vector2(480, 36), 22, TextAnchor.MiddleCenter, Color.white);

            // Mode tabs.
            _photoModeBtn = MkButton(_panel.transform, "PhotoTab", "Photo",
                new Vector2(-80, 190), new Vector2(140, 32), new Color(0.2f, 0.2f, 0.22f, 1f));
            _photoModeBtn.onClick.AddListener(() => SetMode(Mode.Photo));

            _avatarModeBtn = MkButton(_panel.transform, "AvatarTab", "Avatar",
                new Vector2(80, 190), new Vector2(140, 32), new Color(0.3f, 0.5f, 0.8f, 1f));
            _avatarModeBtn.onClick.AddListener(() => SetMode(Mode.Avatar));

            // ---- Photo group ----
            _photoGroup = new GameObject("PhotoGroup");
            _photoGroup.transform.SetParent(_panel.transform, false);
            _photoGroup.AddComponent<RectTransform>();

            var webcamBg = MkPanel(_photoGroup.transform, "WebcamBg",
                new Vector2(300, 220), new Color(0.15f, 0.15f, 0.15f, 1f));
            webcamBg.GetComponent<RectTransform>().anchoredPosition = new Vector2(-80, 50);

            var wGo = new GameObject("WebcamPreview");
            wGo.transform.SetParent(webcamBg.transform, false);
            _webcamPreview = wGo.AddComponent<RawImage>();
            _webcamPreview.color = new Color(0.15f, 0.15f, 0.15f, 1f);
            wGo.GetComponent<RectTransform>().sizeDelta = new Vector2(290, 210);

            _captureBtn = MkButton(_photoGroup.transform, "CaptureBtn", "Capture",
                new Vector2(-80, -80), new Vector2(160, 40), new Color(0.2f, 0.5f, 0.8f, 1f));
            _captureBtn.onClick.AddListener(OnCapture);

            // ---- Avatar group ----
            _avatarGroup = new GameObject("AvatarGroup");
            _avatarGroup.transform.SetParent(_panel.transform, false);
            _avatarGroup.AddComponent<RectTransform>();

            // Style selector.
            MkText(_avatarGroup.transform, "StyleTitle", "Style:",
                new Vector2(-120, 100), new Vector2(60, 30), 16, TextAnchor.MiddleLeft, Color.white);

            var prevBtn = MkButton(_avatarGroup.transform, "PrevStyle", "<",
                new Vector2(-40, 100), new Vector2(32, 32), new Color(0.25f, 0.25f, 0.28f, 1f));
            prevBtn.onClick.AddListener(() => CycleStyle(-1));

            _styleLabel = MkText(_avatarGroup.transform, "StyleLabel", "pixel-art",
                new Vector2(40, 100), new Vector2(120, 30), 15, TextAnchor.MiddleCenter, Color.white).GetComponent<Text>();

            var nextBtn = MkButton(_avatarGroup.transform, "NextStyle", ">",
                new Vector2(120, 100), new Vector2(32, 32), new Color(0.25f, 0.25f, 0.28f, 1f));
            nextBtn.onClick.AddListener(() => CycleStyle(1));

            _generateBtn = MkButton(_avatarGroup.transform, "GenerateBtn", "Generate",
                new Vector2(-80, -80), new Vector2(160, 40), new Color(0.6f, 0.3f, 0.8f, 1f));
            _generateBtn.onClick.AddListener(OnGenerate);

            // ---- Shared: preview, name, confirm ----

            // Preview (right side).
            var previewBg = MkPanel(_panel.transform, "PreviewBg",
                new Vector2(160, 180), new Color(0.15f, 0.15f, 0.15f, 1f));
            previewBg.GetComponent<RectTransform>().anchoredPosition = new Vector2(170, 50);

            var pvGo = new GameObject("CapturedPreview");
            pvGo.transform.SetParent(previewBg.transform, false);
            _capturedPreview = pvGo.AddComponent<RawImage>();
            _capturedPreview.color = new Color(0.15f, 0.15f, 0.15f, 1f);
            pvGo.GetComponent<RectTransform>().sizeDelta = new Vector2(144, 144);

            MkText(previewBg.transform, "PrevLabel", "Preview",
                new Vector2(0, -98), new Vector2(150, 24), 14, TextAnchor.MiddleCenter, Color.gray);

            // Name input.
            MkText(_panel.transform, "NameLabel", "Name:",
                new Vector2(-190, -130), new Vector2(60, 30), 16, TextAnchor.MiddleLeft, Color.white);

            var inputGo = MkPanel(_panel.transform, "NameInput",
                new Vector2(340, 36), new Color(0.2f, 0.2f, 0.22f, 1f));
            inputGo.GetComponent<RectTransform>().anchoredPosition = new Vector2(30, -130);

            var itGo = new GameObject("InputText");
            itGo.transform.SetParent(inputGo.transform, false);
            var it = itGo.AddComponent<Text>();
            it.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            it.fontSize = 16; it.color = Color.white;
            it.alignment = TextAnchor.MiddleLeft; it.supportRichText = false;
            var itr = itGo.GetComponent<RectTransform>();
            itr.anchorMin = Vector2.zero; itr.anchorMax = Vector2.one;
            itr.offsetMin = new Vector2(8, 2); itr.offsetMax = new Vector2(-8, -2);

            var phGo = new GameObject("Placeholder");
            phGo.transform.SetParent(inputGo.transform, false);
            var ph = phGo.AddComponent<Text>();
            ph.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            ph.fontSize = 16; ph.color = new Color(0.5f, 0.5f, 0.5f, 0.6f);
            ph.fontStyle = FontStyle.Italic; ph.text = "Enter character name...";
            ph.alignment = TextAnchor.MiddleLeft;
            var phr = phGo.GetComponent<RectTransform>();
            phr.anchorMin = Vector2.zero; phr.anchorMax = Vector2.one;
            phr.offsetMin = new Vector2(8, 2); phr.offsetMax = new Vector2(-8, -2);

            _nameInput = inputGo.AddComponent<InputField>();
            _nameInput.textComponent = it;
            _nameInput.placeholder = ph;
            _nameInput.characterLimit = 20;

            // Confirm button.
            _confirmBtn = MkButton(_panel.transform, "ConfirmBtn", "Confirm",
                new Vector2(100, -180), new Vector2(160, 40), new Color(0.2f, 0.7f, 0.3f, 1f));
            _confirmBtn.onClick.AddListener(OnConfirm);
            _confirmBtn.interactable = false;

            // Status.
            _statusText = MkText(_panel.transform, "Status", "",
                new Vector2(0, -225), new Vector2(460, 30), 14, TextAnchor.MiddleCenter,
                new Color(0.8f, 0.8f, 0.5f, 1f)).GetComponent<Text>();

            MkText(_panel.transform, "Hint", "Press C to close",
                new Vector2(0, -250), new Vector2(460, 24), 12, TextAnchor.MiddleCenter, Color.gray);
        }

        // ---- UI Helpers ----

        private static GameObject MkPanel(Transform parent, string name, Vector2 size, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<Image>().color = color;
            go.GetComponent<RectTransform>().sizeDelta = size;
            return go;
        }

        private static GameObject MkText(Transform parent, string name, string text,
            Vector2 pos, Vector2 size, int fontSize, TextAnchor align, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>();
            t.text = text;
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = fontSize; t.alignment = align; t.color = color;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            var r = go.GetComponent<RectTransform>();
            r.sizeDelta = size; r.anchoredPosition = pos;
            return go;
        }

        private static Button MkButton(Transform parent, string name, string label,
            Vector2 pos, Vector2 size, Color bgColor)
        {
            var go = MkPanel(parent, name, size, bgColor);
            go.GetComponent<RectTransform>().anchoredPosition = pos;
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = go.GetComponent<Image>();
            MkText(go.transform, "Label", label, Vector2.zero, size, 16, TextAnchor.MiddleCenter, Color.white);
            return btn;
        }
    }
}
