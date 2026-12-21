// GillaMenu.cs - HUD mod menu for Gilla (Quest standalone)
// Builds to GillaMenu.dll -> /sdcard/Android/data/com.playgilla.gilla/files/Mods/
using System;
using System.Collections.Generic;
using System.Reflection;
using MelonLoader;
using UnityEngine;
using UnityEngine.XR;

[assembly: MelonInfo(typeof(GillaMenu.GillaMenuMod), "GillaMenu", "1.1.0", "Venice")]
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
            _open = false;
            if (_panel != null) _panel.SetActive(false);
            ClearTags();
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

        // ---------------- references ----------------

        void CacheRefs()
        {
            var cam = Camera.main;
            if (cam != null) _head = cam.transform;

            if (_rig == null || !_rig)
            {
                try
                {
                    foreach (var go in GameObject.FindGameObjectsWithTag("Player"))
                    {
                        if (IsLocal(go)) { _rig = go.transform; break; }
                    }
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
                {
                    if (n.Contains(k.Replace(" ", ""))) return t;
                }
            }
            return null;
        }

        static Component FindComponentWithMember(Transform root, string member)
        {
            foreach (var c in root.GetComponentsInChildren<Component>(true))
            {
                if (c == null) continue;
                Type t = c.GetType();
                if (t.GetField(member, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) != null ||
                    t.GetProperty(member, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) != null)
                {
                    return c;
                }
            }
            return null;
        }

        static object Get(object o, params string[] names)
        {
            if (o == null) return null;
            Type t = o.GetType();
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
            var f = o.GetType().Get
