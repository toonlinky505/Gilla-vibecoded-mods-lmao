// GillaMenu.cs - HUD mod menu for Gilla (Quest standalone)
// Compiles to GillaMenu.dll -> /sdcard/Android/data/com.playgilla.gilla/files/Mods/
using System;
using System.Collections.Generic;
using System.Reflection;
using MelonLoader;
using UnityEngine;
using UnityEngine.XR;

[assembly: MelonInfo(typeof(GillaMenu.GillaMenuMod), "GillaMenu", "1.0.0", "Venice")]
[assembly: MelonGame(null, null)]

namespace GillaMenu
{
    public class Row
    {
        public string Label;
        public Func<string> Status;
        public Action Fire;
        public bool IsSlider;
        public float Min = 1f, Max = 10f, Step = 0.5f;
        public Func<float> Get;
        public Action<float> Set;
        public GameObject Bg;
        public TextMesh Text;
    }

    public class GillaMenuMod : MelonMod
    {
        const float PanelWidth = 0.46f;
        const float RowHeight = 0.038f;
        const float RowGap = 0.004f;

        static readonly Color ColBg  = new Color(0.06f, 0.05f, 0.11f, 0.94f);
        static readonly Color ColSel = new Color(0.44f, 0.17f, 0.78f, 0.98f);
        static readonly Color ColOn  = new Color(0.20f, 0.95f, 0.50f, 1f);
        static readonly Color ColOff = new Color(0.93f, 0.93f, 0.93f, 1f);

        bool _open;
        int _cursor;
        GameObject _panel;
        readonly List<Row> _rows = new List<Row>();
        readonly List<TextMesh> _tags = new List<TextMesh>();
        readonly List<GameObject> _spawned = new List<GameObject>();
        readonly Dictionary<Renderer, Color[]> _orig = new Dictionary<Renderer, Color[]>();

        Transform _rig, _head, _leftHand, _rightHand, _armL, _armR;
        Component _speedTarget;
        Vector3? _checkpoint;

        bool _fly, _noGrav, _esp, _tagsOn, _arms;
        Vector3 _armBaseL = Vector3.one, _armBaseR = Vector3.one;

        bool _prevY, _prevClick;
        float _navLock, _lastCache;
        static UnityEngine.Font _font;
        MelonPreferences_Category _cfg;
        MelonPreferences_Entry<float> _eFly, _eArm, _eJump;

        public override void OnInitializeMelon()
        {
            _cfg = MelonPreferences.CreateCategory("GillaMenu");
            _eFly  = _cfg.CreateEntry("FlySpeed", 6f, "Fly Speed");
            _eArm  = _cfg.CreateEntry("ArmLength", 2.5f, "Arm Length");
            _eJump = _cfg.CreateEntry("JumpPower", 9f, "Jump Power");
            LoggerInstance.Msg("GillaMenu loaded - left Y opens the panel.");
        }

        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            _rig = _head = _leftHand = _rightHand = _armL = _armR = null;
            _speedTarget = null;
            _tags.Clear();
            foreach (var g in _spawned) if (g != null) UnityEngine.Object.Destroy(g);
            _spawned.Clear();
            _orig.Clear();
        }

        public override void OnUpdate()
        {
            try
            {
                if (Time.unscaledTime - _lastCache > 0.5f) { _lastCache = Time.unscaledTime; CacheRefs(); }
                ReadInput();
                if (_open) UpdateVisuals();
                RunFeatures();
            }
            catch (Exception e) { LoggerInstance.Error(e.ToString()); }
        }

        void CacheRefs()
        {
            var cam = Camera.main;
            if (cam != null) _head = cam.transform;

            if (_rig == null || !_rig)
            {
                try
                {
                    foreach (var go in GameObject.FindGameObjectsWithTag("Player"))
                        if (IsLocal(go)) { _rig = go.transform; break; }
                }
                catch { }
                if (_rig == null && cam != null) _rig = cam.transform.root;

                if (_rig != null)
                {
                    _leftHand  = FindChild(_rig, "lefthand", "left hand", "l_hand");
                    _rightHand = FindChild(_rig, "righthand", "right hand", "r_hand");
                    _armL = FindChild(_rig, "leftarm", "left arm", "l_arm");
                    _armR = FindChild(_rig, "rightarm", "right arm", "r_arm");
                    if (_armL != null) _armBaseL = _armL.localScale;
                    if (_armR != null) _armBaseR = _armR.localScale;
                    _speedTarget = FindComponentWithMember(_rig, "maxJumpSpeed");
                }
            }
        }

        static Transform FindChild(Transform root, params string[] keys)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLower().Replace("_", "").Replace(" ", "");
                foreach (var k in keys)
                    if (n.Contains(k.Replace(" ", ""))) return t;
            }
            return null;
        }

        static Component FindComponentWithMember(Transform root, string member)
        {
            foreach (var c in root.GetComponentsInChildren<Component>(true))
            {
                if (c == null) continue;
                var t = c.GetType();
                if (t.GetField(member, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) != null ||
                    t.GetProperty(member, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) != null)
                    return c;
            }
            return null;
        }

        static object Get(object o, params string[] names)
        {
            if (o == null) return null;
            var t = o.GetType();
            foreach (var n in names)
            {
                var f = t.GetField(n, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (f != null) { try { return f.GetValue(o); } catch { } }
                var p = t.GetProperty(n, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (p != null) { try { return p.GetValue(o); } catch { } }
            }
            return null;
        }

        static void Set(object o, string name, object v)
        {
            if (o == null) return;
            var f = o.GetType().GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            try { f?.SetValue(o, v); } catch { }
        }

        static bool IsLocal(GameObject go)
        {
            foreach (var c in go.GetComponents(typeof(Component)))
            {
                var v = Get(c, "IsLocal", "isLocal", "IsMine", "isMine", "IsOwner");
                if (v is bool b) return b;
            }
            return false;
        }

        static string PlayerName(GameObject go)
        {
            foreach (var c in go.GetComponents(typeof(Component)))
            {
                var v = Get(c, "playerName", "PlayerName", "userName", "UserName", "Name");
                if (v is string s && s.Length > 0) return s;
            }
            return "player";
        }

        static InputDevice Dev(XRNode n) => InputDevices.GetDeviceAtXRNode(n);

        static bool Btn(XRNode n, InputFeatureUsage<bool> u)
        {
            try { return Dev(n).TryGetFeatureValue(u, out bool v) && v; } catch { return false; }
        }

        static Vector2 Stick(XRNode n)
        {
            try { return Dev(n).TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 v) ? v : Vector2.zero; }
            catch { return Vector2.zero; }
        }

        void ReadInput()
        {
            bool y = Btn(XRNode.LeftHand, CommonUsages.primaryButton);
            if (y && !_prevY) ToggleMenu();
            _prevY = y;

            if (!_open) return;

            bool click = Btn(XRNode.LeftHand, CommonUsages.primary2DAxisClick);
            if (click && !_prevClick && _cursor >= 0 && _cursor < _rows.Count)
                _rows[_cursor].Fire?.Invoke();
            _prevClick = click;

            Vector2 s = Stick(XRNode.LeftHand);
            if (Time.unscaledTime < _navLock) return;

            if (Mathf.Abs(s.y) > 0.6f)
            {
                _cursor = (_cursor + (s.y > 0 ? -1 : 1) + _rows.Count) % _rows.Count;
                _navLock = Time.unscaledTime + 0.18f;
            }
            else if (Mathf.Abs(s.x) > 0.55f && _rows[_cursor].IsSlider)
            {
                var r = _rows[_cursor];
                r.Set(Mathf.Clamp(r.Get() + Mathf.Sign(s.x) * r.Step, r.Min, r.Max));
                _navLock = Time.unscaledTime + 0.12f;
            }
        }

        void ToggleMenu()
        {
            if (_panel == null) BuildMenu();
            _open = !_open;
            _panel.SetActive(_open);
            _cursor = 0;
        }

        static Font Font()
        {
            if (_font != null) return _font;
            try { _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
            if (_font == null) { try { _font = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { } }
            if (_font == null) _font = Font.CreateDynamicFontFromOSFont("Arial", 48);
            return _font;
        }

        static Material Mat(Color c)
        {
            Shader sh = Shader.Find("Unlit/Color") ?? Shader.Find("Sprites/Default");
            var m = new Material(sh);
            m.color = c;
            return m;
        }

        GameObject Cube(Transform parent, Vector3 scale, Vector3 pos, Color c)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.transform.SetParent(parent, false);
            go.transform.localScale = scale;
            go.transform.localPosition = pos;
            var col = go.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.Destroy(col);
            go.GetComponent<MeshRenderer>().material = Mat(c);
            return go;
        }

        TextMesh Text(Transform parent, string s, float size, Vector3 pos)
        {
            var go = new GameObject("label");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var tm = go.AddComponent<TextMesh>();
            tm.text = s;
            tm.font = Font();
            tm.fontSize = 48;
            tm.characterSize = size;
            tm.anchor = TextAnchor.MiddleLeft;
            tm.alignment = TextAlignment.Left;
            tm.color = ColOff;
            return tm;
        }

        void AddRow(string label, Action fire, Func<string> status = null)
            => _rows.Add(new Row { Label = label, Fire = fire, Status = status });

        void AddSlider(string label, float min, float max, float step, Func<float> get, Action<float> set)
            => _rows.Add(new Row
            {
                Label = label, IsSlider = true, Min = min, Max = max, Step = step,
                Get = get, Set = set, Fire = () => set(Mathf.Min(get() + step, max))
            });

        void BuildMenu()
        {
            _panel = new GameObject("GillaMenuPanel");
            UnityEngine.Object.DontDestroyOnLoad(_panel);

            AddRow("Fly (hold right grip)", () => _fly = !_fly, () => _fly ? "ON" : "off");
            AddSlider("Fly speed", 1f, 25f, 1f, () => _eFly.Value, v => _eFly.Value = v);
            AddSlider("Jump power", 1f, 25f, 1f, () => _eJump.Value, v => ApplyJump(v));
            AddRow("Long arms", () => { _arms = !_arms; ApplyArms(); }, () => _arms ? "ON" : "off");
            AddSlider("Arm length", 1f, 6f, 0.5f, () => _eArm.Value, v => { _eArm.Value = v; ApplyArms(); });
            AddRow("No gravity", () => { _noGrav = !_noGrav; Physics.gravity = _noGrav ? Vector3.zero : new Vector3(0f, -9.81f, 0f); },
                   () => _noGrav ? "ON" : "off");
            AddRow("ESP (tint players)", () => { _esp = !_esp; if (!_esp) RestoreEsp(); }, () => _esp ? "ON" : "off");
            AddRow("Nametags", () => { _tagsOn = !_tagsOn; if (!_tagsOn) ClearTags(); }, () => _tagsOn ? "ON" : "off");
            AddRow("Spawn platform", SpawnPlatform);
            AddRow("Set checkpoint", () => _checkpoint = _rig != null ? _rig.position : (Vector3?)null,
                   () => _checkpoint.HasValue ? "set" : "none");
            AddRow("Teleport to checkpoint", () => { if (_rig != null && _checkpoint.HasValue) _rig.position = _checkpoint.Value; });
            AddRow("Close", () => _open = false);

            float height = 0.06f + _rows.Count * (RowHeight + RowGap) + 0.02f;
            Cube(_panel.transform, new Vector3(PanelWidth, height, 0.003f),
                 new Vector3(0f, -height * 0.5f + 0.03f, 0f), ColBg);
            Text(_panel.transform, "GILLA // MENU", 0.035f,
                 new Vector3(-PanelWidth * 0.5f + 0.012f, 0.012f, -0.004f)).color = ColOn;

            for (int i = 0; i < _rows.Count; i++)
            {
                float y = -(0.05f + i * (RowHeight + RowGap));
                _rows[i].Bg = Cube(_panel.transform, new Vector3(PanelWidth - 0.02f, RowHeight, 0.002f),
                                   new Vector3(0f, y, 0f), ColBg);
                _rows[i].Text = Text(_panel.transform, _rows[i].Label, 0.022f,
                                     new Vector3(-PanelWidth * 0.5f + 0.012f, y, -0.004f));
            }

            _panel.SetActive(false);
        }

        void UpdateVisuals()
        {
            if (_head == null) return;
            _panel.transform.position = _head.position + _head.forward * 0.5f - _head.right * 0.16f - _head.up * 0.10f;
            _panel.transform.rotation = Quaternion.LookRotation(_panel.transform.position - _head.position, Vector3.up);

            for (int i = 0; i < _rows.Count; i++)
            {
                var r = _rows[i];
                bool sel = i == _cursor;
                r.Bg.GetComponent<MeshRenderer>().material.color = sel ? ColSel : ColBg;
                string s = r.Status != null ? r.Status() : null;
                r.Text.text = (sel ? "> " : "  ") + r.Label + (s != null ? "  [" + s + "]" : "");
                r.Text.color = sel ? Color.white : (s == "ON" ? ColOn : ColOff);
            }
        }

        void ApplyJump(float v) { if (_speedTarget != null) Set(_speedTarget, "maxJumpSpeed", v); }

        void ApplyArms()
        {
            if (_armL != null) _armL.localScale = _armBaseL * (_arms ? _eArm.Value : 1f);
            if (_armR != null) _armR.localScale = _armBaseR * (_arms ? _eArm.Value : 1f);
        }

        void SpawnPlatform()
        {
            var p = new GameObject("GillaMenuPlatform");
            p.transform.localScale = new Vector3(0.5f, 0.04f, 0.5f);
            p.transform.position = _rightHand != null ? _rightHand.position + Vector3.down * 0.25f
                                : (_head != null ? _head.position + _head.forward * 0.8f : Vector3.zero);
            p.AddComponent<BoxCollider>();
            p.AddComponent<MeshRenderer>().material = Mat(new Color(0.55f, 0.25f, 0.9f, 1f));
            _spawned.Add(p);
        }

        void ClearTags()
        {
            foreach (var t in _tags) if (t != null) UnityEngine.Object.Destroy(t.gameObject);
            _tags.Clear();
        }

        void RestoreEsp()
        {
            foreach (var kv in _orig)
            {
                if (kv.Key == null) continue;
                var mats = kv.Key.materials;
                for (int i = 0; i < mats.Length && i < kv.Value.Length; i++)
                    if (mats[i] != null) mats[i].color = kv.Value[i];
            }
            _orig.Clear();
        }

        void RunFeatures()
        {
            if (_rig == null || _head == null) return;

            if (_fly && Btn(XRNode.RightHand, CommonUsages.gripButton))
            {
                Vector2 rs = Stick(XRNode.RightHand);
                Vector2 ls = Stick(XRNode.LeftHand);
                var fwd = _head.forward; fwd.y = 0f; fwd.Normalize();
                var right = _head.right; right.y = 0f; right.Normalize();
                Vector3 mv = (fwd * rs.y + right * rs.x) * _eFly.Value * Time.deltaTime;
                mv += Vector3.up * ls.y * _eFly.Value * 0.7f * Time.deltaTime;
                _rig.position += mv;
            }

            if (_speedTarget != null && Time.frameCount % 60 == 0) ApplyJump(_eJump.Value);

            if (_esp && Time.frameCount % 15 == 0)
            {
                try
                {
                    foreach (var go in GameObject.FindGameObjectsWithTag("Player"))
                    {
                        if (IsLocal(go)) continue;
                        foreach (var r in go.GetComponentsInChildren<Renderer>())
                        {
                            if (_orig.ContainsKey(r)) continue;
                            var mats = r.materials;
                            var saved = new Color[mats.Length];
                            for (int i = 0; i < mats.Length; i++)
                            {
                                saved[i] = mats[i] != null ? mats[i].color : Color.white;
                                if (mats[i] != null) mats[i].color = Color.magenta;
                            }
                            _orig[r] = saved;
                        }
                    }
                }
                catch { }
            }

            if (_tagsOn && Time.frameCount % 10 == 0)
            {
                try
                {
                    var players = GameObject.FindGameObjectsWithTag("Player");
                    while (_tags.Count < players.Length) _tags.Add(Text(null, "", 0.03f, Vector3.zero));
                    int k = 0;
                    foreach (var go in players)
                    {
                        if (IsLocal(go) || k >= _tags.Count) continue;
                        var tag = _tags[k++];
                        tag.text = PlayerName(go);
                        tag.transform.position = go.transform.position + Vector3.up * 1.9f;
                        tag.transform.rotation = Quaternion.LookRotation(tag.transform.position - _head.position);
                    }
                }
                catch { }
            }
        }
    }
}
