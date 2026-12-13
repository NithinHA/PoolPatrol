#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using PTL.Framework;
using PTL.Framework.Services;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DebugTools
{
    /// <summary>
    /// In-game debug / cheat panel for quick testing. Editor and development builds only: the whole
    /// tool is compiled out of release builds.
    ///
    /// Spawns itself on startup (no scene setup) and lives across scenes. Open or close it with
    /// <b>Tab</b>, or by tapping the <b>top-left corner three times</b> quickly on a touch device.
    /// Each section is a <see cref="DebugTab"/>; only the open tab ticks, and the IMGUI view is a
    /// separate component that is disabled while the panel is closed, so a closed panel costs one
    /// key / tap check per frame.
    /// </summary>
    [DefaultExecutionOrder(-1000)] // updates the input gate before PlayerController reads it
    public class DebugPanel : MonoBehaviour
    {
        private const float TAP_WINDOW = 0.8f;
        private const int TAPS_TO_OPEN = 3;
        private const float CORNER_ZONE_FRACTION = 0.12f;
        private const float MAX_PANEL_WIDTH = 520f;

        private const string PREF_PAUSE = "Debug_PauseWhileOpen";
        private const string PREF_SCALE = "Debug_UIScale";
        private const string PREF_DOCK  = "Debug_DockRight";
        private const string PREF_TAB   = "Debug_Tab";

        private static DebugPanel _instance;

        private DebugTab[] _tabs;
        private string[] _tabTitles;
        private int _activeTab;
        private bool _open;
        private bool _pauseWhileOpen;
        private bool _holdingPause;
        private bool _dockRight;
        private float _userScale;

        private DebugPanelView _view;
        private RectTransform _blocker;

        private int _tapCount;
        private float _lastTapTime;

        private Vector2 _scroll;
        private string _status;
        private float _statusUntil;

        private string _armedConfirm;
        private float _armedUntil;

        // Layout, recomputed every frame while open (pixels, top-left origin).
        private Rect _pixelRect;
        private float _scale;

        private DebugStyles _styles;

        public bool IsOpen => _open;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateOnStartup()
        {
            if (_instance != null)
                return;

            var go = new GameObject("[DebugPanel]");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<DebugPanel>();
        }

#region Unity callbacks

        private void Awake()
        {
            _tabs = new DebugTab[]
            {
                new GameplayTab(),
                new PlayerTab(),
                new ArenaTab(),
                new EconomyTab(),
                new SaveTab(),
                new PerformanceTab(),
            };
            _tabTitles = new string[_tabs.Length];
            for (int i = 0; i < _tabs.Length; i++)
                _tabTitles[i] = _tabs[i].Title;

            _pauseWhileOpen = PlayerPrefs.GetInt(PREF_PAUSE, 1) == 1;
            _dockRight      = PlayerPrefs.GetInt(PREF_DOCK, 0) == 1;
            _userScale      = Mathf.Clamp(PlayerPrefs.GetFloat(PREF_SCALE, 1f), 0.5f, 2.5f);
            _activeTab      = Mathf.Clamp(PlayerPrefs.GetInt(PREF_TAB, 0), 0, _tabs.Length - 1);

            _view = gameObject.AddComponent<DebugPanelView>();
            _view.Owner = this;
            _view.enabled = false;

            BuildInputBlocker();
        }

        private void OnDestroy()
        {
            if (_open)
                SetOpen(false);
            if (_instance == this)
                _instance = null;
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame)
                SetOpen(!_open);

            DetectCornerTaps();

            if (!_open)
                return;

            UpdateLayout();
            UpdateInputGate();
            EnforcePause();
            _tabs[_activeTab].Tick();
        }

#endregion

#region Open / close

        public void SetOpen(bool open)
        {
            if (open == _open)
                return;

            _open = open;
            _view.enabled = open;
            _blocker.gameObject.SetActive(open);

            if (open)
            {
                UpdateLayout();
                _tabs[_activeTab].OnShow();
            }
            else
            {
                _tabs[_activeTab].OnHide();
                DebugInputGate.IsBlocking = false;
                ReleasePause();
                PlayerPrefs.Save();
            }
        }

        private void SelectTab(int index)
        {
            if (index == _activeTab)
                return;

            _tabs[_activeTab].OnHide();
            _activeTab = index;
            _scroll = Vector2.zero;
            PlayerPrefs.SetInt(PREF_TAB, index);
            _tabs[_activeTab].OnShow();
        }

        /// <summary>Three quick taps in the top-left corner toggle the panel (touch devices, or mouse).</summary>
        private void DetectCornerTaps()
        {
            Pointer pointer = Pointer.current;
            if (pointer == null || !pointer.press.wasPressedThisFrame)
                return;

            Vector2 pos = pointer.position.ReadValue(); // bottom-left origin
            float zone = Mathf.Max(80f, Mathf.Min(Screen.width, Screen.height) * CORNER_ZONE_FRACTION);
            bool inCorner = pos.x <= zone && pos.y >= Screen.height - zone;
            if (!inCorner)
            {
                _tapCount = 0;
                return;
            }

            float now = Time.unscaledTime;
            if (now - _lastTapTime > TAP_WINDOW)
                _tapCount = 0;
            _lastTapTime = now;

            if (++_tapCount >= TAPS_TO_OPEN)
            {
                _tapCount = 0;
                SetOpen(!_open);
            }
        }

#endregion

#region Pause & input blocking

        /// <summary>
        /// Holds a pause while open (if enabled). Re-applied every frame because a scene load or run
        /// end calls <see cref="IPauseService.ClearAll"/>, which would otherwise drop it.
        /// </summary>
        private void EnforcePause()
        {
            IPauseService pause = ServiceLocator.GetPauseService();
            if (pause == null)
                return;

            if (_pauseWhileOpen)
            {
                if (!_holdingPause || !pause.IsPaused)
                {
                    pause.Pause(this);
                    _holdingPause = true;
                }
            }
            else
            {
                ReleasePause();
            }
        }

        private void ReleasePause()
        {
            if (!_holdingPause)
                return;
            _holdingPause = false;
            ServiceLocator.GetPauseService()?.Resume(this);
        }

        private void UpdateInputGate()
        {
            Pointer pointer = Pointer.current;
            if (pointer == null)
            {
                DebugInputGate.IsBlocking = false;
                return;
            }

            Vector2 pos = pointer.position.ReadValue();
            DebugInputGate.IsBlocking = _pixelRect.Contains(new Vector2(pos.x, Screen.height - pos.y));
        }

        /// <summary>
        /// IMGUI doesn't stop uGUI from receiving the same click, so an invisible raycast target on a
        /// top-most overlay canvas covers the panel and swallows clicks meant for menus beneath it.
        /// </summary>
        private void BuildInputBlocker()
        {
            var canvasGo = new GameObject("InputBlockerCanvas", typeof(Canvas), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;

            var blockerGo = new GameObject("Blocker", typeof(RectTransform), typeof(Image));
            blockerGo.transform.SetParent(canvasGo.transform, false);
            var image = blockerGo.GetComponent<Image>();
            image.color = Color.clear;
            image.raycastTarget = true;

            _blocker = (RectTransform)blockerGo.transform;
            _blocker.anchorMin = Vector2.zero;
            _blocker.anchorMax = Vector2.zero;
            _blocker.pivot = Vector2.zero;
            blockerGo.SetActive(false);
        }

        private void UpdateLayout()
        {
            float dpiScale = Screen.dpi > 0f ? Screen.dpi / 160f : Screen.height / 800f;
            _scale = Mathf.Clamp(dpiScale, 1f, 4f) * _userScale;

            Rect safe = Screen.safeArea;
            float width = Mathf.Min(safe.width, MAX_PANEL_WIDTH * _scale);
            float height = safe.height;
            float x = _dockRight ? safe.xMax - width : safe.xMin;
            float yTop = Screen.height - safe.yMax;

            _pixelRect = new Rect(x, yTop, width, height);

            // uGUI overlay space is bottom-left origin, 1 unit = 1 pixel.
            _blocker.anchoredPosition = new Vector2(x, safe.yMin);
            _blocker.sizeDelta = new Vector2(width, height);
        }

#endregion

#region Drawing

        /// <summary>Called from <see cref="DebugPanelView.OnGUI"/> while open.</summary>
        internal void DrawGUI()
        {
            _styles ??= new DebugStyles();

            Matrix4x4 previousMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(new Vector3(_pixelRect.x, _pixelRect.y, 0f), Quaternion.identity,
                new Vector3(_scale, _scale, 1f));

            float w = _pixelRect.width / _scale;
            float h = _pixelRect.height / _scale;
            GUI.Box(new Rect(0f, 0f, w, h), GUIContent.none, _styles.Background);

            GUILayout.BeginArea(new Rect(8f, 8f, w - 16f, h - 16f));
            DrawHeader();

            int tab = GUILayout.SelectionGrid(_activeTab, _tabTitles, 3, _styles.Tab);
            if (tab != _activeTab)
                SelectTab(tab);

            GUILayout.Space(6f);
            _scroll = GUILayout.BeginScrollView(_scroll, false, false);
            _tabs[_activeTab].Draw(this);
            GUILayout.Space(12f);
            GUILayout.EndScrollView();

            if (_status != null && Time.unscaledTime < _statusUntil)
                GUILayout.Label(_status, _styles.Status);

            GUILayout.EndArea();
            GUI.matrix = previousMatrix;
        }

        private void DrawHeader()
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("DEBUG", _styles.Title, GUILayout.ExpandWidth(false));
            GUILayout.FlexibleSpace();

            bool pause = GUILayout.Toggle(_pauseWhileOpen, " Pause", _styles.Toggle, GUILayout.ExpandWidth(false));
            if (pause != _pauseWhileOpen)
            {
                _pauseWhileOpen = pause;
                PlayerPrefs.SetInt(PREF_PAUSE, pause ? 1 : 0);
            }

            if (GUILayout.Button("A-", _styles.SmallButton, GUILayout.Width(38f)))
                SetUserScale(_userScale - 0.1f);
            if (GUILayout.Button("A+", _styles.SmallButton, GUILayout.Width(38f)))
                SetUserScale(_userScale + 0.1f);
            if (GUILayout.Button(_dockRight ? "◀" : "▶", _styles.SmallButton, GUILayout.Width(38f)))
            {
                _dockRight = !_dockRight;
                PlayerPrefs.SetInt(PREF_DOCK, _dockRight ? 1 : 0);
            }
            if (GUILayout.Button("X", _styles.SmallButton, GUILayout.Width(38f)))
                SetOpen(false);
            GUILayout.EndHorizontal();
        }

        private void SetUserScale(float value)
        {
            _userScale = Mathf.Clamp(value, 0.5f, 2.5f);
            PlayerPrefs.SetFloat(PREF_SCALE, _userScale);
        }

#endregion

#region Widgets used by tabs

        /// <summary>Shows a short message at the bottom of the panel and logs it.</summary>
        public void Notify(string message)
        {
            _status = message;
            _statusUntil = Time.unscaledTime + 3f;
            Debug.Log($"[DebugPanel] {message}");
        }

        public void Header(string text)
        {
            GUILayout.Space(8f);
            GUILayout.Label(text, _styles.Header);
        }

        public void Label(string text) => GUILayout.Label(text, _styles.Label);

        public void Hint(string text) => GUILayout.Label(text, _styles.Hint);

        public void Space(float pixels) => GUILayout.Space(pixels);

        public void KeyValue(string key, string value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(key, _styles.Key, GUILayout.Width(150f));
            GUILayout.Label(value, _styles.Label);
            GUILayout.EndHorizontal();
        }

        public void BeginRow() => GUILayout.BeginHorizontal();
        public void EndRow() => GUILayout.EndHorizontal();

        public bool Button(string label, bool enabled = true, float width = 0f)
        {
            bool wasEnabled = GUI.enabled;
            GUI.enabled = wasEnabled && enabled;
            bool clicked = width > 0f
                ? GUILayout.Button(label, _styles.Button, GUILayout.Width(width))
                : GUILayout.Button(label, _styles.Button);
            GUI.enabled = wasEnabled;
            return clicked;
        }

        /// <summary>
        /// A destructive button that needs a second tap within a few seconds. <paramref name="id"/>
        /// must be unique per button.
        /// </summary>
        public bool ConfirmButton(string label, string id, bool enabled = true)
        {
            bool armed = _armedConfirm == id && Time.unscaledTime < _armedUntil;
            if (!Button(armed ? "Tap again: " + label : label, enabled))
                return false;

            if (armed)
            {
                _armedConfirm = null;
                return true;
            }

            _armedConfirm = id;
            _armedUntil = Time.unscaledTime + 3f;
            return false;
        }

        public bool Toggle(bool value, string label) => GUILayout.Toggle(value, " " + label, _styles.Toggle);

        /// <summary>Single-line text field (returns the edited text).</summary>
        public string TextField(string text, float width = 0f)
        {
            return width > 0f
                ? GUILayout.TextField(text ?? string.Empty, 12, _styles.TextField, GUILayout.Width(width))
                : GUILayout.TextField(text ?? string.Empty, 12, _styles.TextField);
        }

        public bool Foldout(bool expanded, string label)
        {
            return GUILayout.Toggle(expanded, (expanded ? "▼ " : "▶ ") + label, _styles.Foldout);
        }

        /// <summary>Raw rect for custom drawing (graphs), in panel units.</summary>
        public Rect ReserveRect(float height) => GUILayoutUtility.GetRect(10f, height, GUILayout.ExpandWidth(true));

#endregion
    }

    /// <summary>
    /// Holds the IMGUI callback so it only exists while the panel is open: a disabled behaviour's
    /// OnGUI isn't called at all.
    /// </summary>
    internal class DebugPanelView : MonoBehaviour
    {
        public DebugPanel Owner;

        private void OnGUI()
        {
            if (Owner != null)
                Owner.DrawGUI();
        }
    }

    /// <summary>Base class of one panel section.</summary>
    public abstract class DebugTab
    {
        public abstract string Title { get; }

        /// <summary>The tab became visible (panel opened on it, or switched to it).</summary>
        public virtual void OnShow() { }

        /// <summary>The tab stopped being visible. Release anything costly here.</summary>
        public virtual void OnHide() { }

        /// <summary>Per-frame update, only while this tab is visible.</summary>
        public virtual void Tick() { }

        public abstract void Draw(DebugPanel ui);
    }

    /// <summary>Lazily built GUI styles (must be created inside OnGUI).</summary>
    internal class DebugStyles
    {
        public readonly GUIStyle Background, Title, Header, Label, Key, Hint, Status;
        public readonly GUIStyle Button, SmallButton, Tab, Toggle, TextField, Foldout;

        private readonly List<Texture2D> _textures = new();

        public DebugStyles()
        {
            Background = new GUIStyle(GUI.skin.box) { normal = { background = Solid(new Color(0.08f, 0.09f, 0.12f, 0.94f)) } };

            Label = new GUIStyle(GUI.skin.label) { fontSize = 14, richText = true, wordWrap = true };
            Label.normal.textColor = new Color(0.92f, 0.92f, 0.92f);
            Key = new GUIStyle(Label) { wordWrap = false };
            Key.normal.textColor = new Color(0.65f, 0.7f, 0.78f);
            Hint = new GUIStyle(Label) { fontSize = 12, fontStyle = FontStyle.Italic };
            Hint.normal.textColor = new Color(0.6f, 0.65f, 0.7f);
            Title = new GUIStyle(Label) { fontSize = 18, fontStyle = FontStyle.Bold, wordWrap = false };
            Title.normal.textColor = new Color(1f, 0.8f, 0.3f);
            Header = new GUIStyle(Label) { fontSize = 15, fontStyle = FontStyle.Bold };
            Header.normal.textColor = new Color(0.45f, 0.8f, 1f);
            Status = new GUIStyle(Label) { fontSize = 13 };
            Status.normal.textColor = new Color(0.6f, 1f, 0.6f);

            Button = new GUIStyle(GUI.skin.button) { fontSize = 14, fixedHeight = 34f, richText = true };
            SmallButton = new GUIStyle(Button) { fontSize = 13, fixedHeight = 30f };
            Tab = new GUIStyle(Button) { fontSize = 14, fixedHeight = 32f };
            Tab.onNormal.background = Solid(new Color(0.2f, 0.45f, 0.75f, 1f));
            Tab.onNormal.textColor = Color.white;
            Tab.onHover.background = Tab.onNormal.background;
            Tab.onHover.textColor = Color.white;

            Toggle = new GUIStyle(GUI.skin.toggle) { fontSize = 14, fixedHeight = 30f, padding = { left = 26 } };
            Toggle.normal.textColor = Toggle.onNormal.textColor = new Color(0.92f, 0.92f, 0.92f);
            TextField = new GUIStyle(GUI.skin.textField) { fontSize = 15, fixedHeight = 32f, alignment = TextAnchor.MiddleLeft };
            Foldout = new GUIStyle(Button) { alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.Bold };
        }

        private Texture2D Solid(Color color)
        {
            var tex = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            tex.SetPixel(0, 0, color);
            tex.Apply();
            _textures.Add(tex);
            return tex;
        }
    }
}
#endif
